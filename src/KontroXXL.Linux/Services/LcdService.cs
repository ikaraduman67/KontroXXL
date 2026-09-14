using System.Threading.Channels;
using KontroXXL.Core.Lcd;
using KontroXXL.Core.Logging;
using KontroXXL.Linux.Platform;
using KontroXXL.Shared.Configuration;
using KontroXXL.Shared.Serial;
using Microsoft.Extensions.Hosting;

namespace KontroXXL.Linux.Services;

/// <summary>
/// LCD'nin ve seri baglantinin tek sahibi: cizim, encoder olaylari ve menu durumu.
/// </summary>
/// <remarks>
/// <b>Tek sahip kurali (A7'nin Linux karsiligi):</b> Windows'ta LCD durumuna yalnizca
/// UI thread'i dokunurdu, seri thread'i olaylari <c>BeginInvoke</c> ile oraya sirayaa
/// alirdi. Burada UI thread'i yok; yerine bu servisin dongusu var. Seri okuma yine
/// kendi adanmis thread'inde calisir (SerialLink) ve satirlari bir <see cref="Channel"/>
/// uzerinden buraya birakir. Menu durumu, painter ve animator BASKA HICBIR yerden
/// okunmaz/yazilmaz, dolayisiyla kilit gerekmez.
///
/// Dongu 20 ms'de bir uyanir ama ekrani yalnizca <c>LcdIntervalMs</c> dolunca cizer;
/// bir encoder olayi geldiyse hemen ve ZORLAMALI cizer. Boylece tepki suresi
/// cizim periyoduna baglanmaz.
/// </remarks>
public sealed class LcdService : BackgroundService
{
    /// <summary>Girdi yoklama araligi — encoder'in hissedilen gecikmesi.</summary>
    const int PollMs = 20;

    /// <summary>Bu kadar sessizlikten sonra ekran zorlamali tazelenir (Arduino'nun watchdog'u 20 sn).</summary>
    static readonly TimeSpan Heartbeat = TimeSpan.FromSeconds(4);

    static readonly TimeSpan VolumeOverlay = TimeSpan.FromSeconds(2);
    static readonly TimeSpan TickerLifetime = TimeSpan.FromSeconds(10);

    readonly AppConfig _config;
    readonly AppState _state;
    readonly NasCoordinator _nas;
    readonly LinuxTelemetry _telemetry;
    readonly ShellShortcutRunner _shortcuts;
    readonly ILog _log;

    readonly Channel<string> _input = Channel.CreateBounded<string>(
        new BoundedChannelOptions(256) { FullMode = BoundedChannelFullMode.DropOldest });

    readonly LcdPainter _painter = new();
    readonly LcdAnimator _animator = new();

    /// <summary>
    /// KONTROXXL_TRACE_SERIAL=1 iken hatta giden HER komut loga Info seviyesinde
    /// yazilir. Donanim dogrulamasi icin var: LCD'de gorulen seyin gercekten bu
    /// surecten cikip cikmadigini kanit duzeyinde gosterir. Normalde kapali,
    /// cunku 200 ms'de bir iki satir log'u hizla doldurur.
    /// </summary>
    static readonly bool TraceSerial =
        Environment.GetEnvironmentVariable("KONTROXXL_TRACE_SERIAL") == "1";

    /// <summary>
    /// TESHIS: <c>KONTROXXL_INJECT_EVENTS="BACK:5,BACK:5,CLICK:3"</c> verildiginde,
    /// listelenen encoder olaylari belirtilen saniye araliklariyla SANKI Arduino'dan
    /// gelmis gibi ayni girdi kanalina birakilir.
    /// </summary>
    /// <remarks>
    /// Neden var: bu makine bassiz bir sunucu gibi calisiyor ve encoder'a fiziksel
    /// olarak basilmadan LCD'nin GPU/NAS sayfalarinin GERCEK donanimda ciziligini
    /// kanitlamanin baska yolu yok. Uretim davranisini degistirmez: ortam degiskeni
    /// yoksa tek satir bile calismaz. Uretilen olaylar SENTETIKTIR — encoder
    /// donanimimin kendisi bununla DOGRULANMIS OLMAZ.
    /// </remarks>
    static readonly string? InjectEvents = Environment.GetEnvironmentVariable("KONTROXXL_INJECT_EVENTS");

    LcdMenuState _menu = LcdMenuState.Initial;
    SerialLink? _serial;
    DateTime _lastRender = DateTime.MinValue;
    DateTime _lastHeartbeat = DateTime.Now;
    int _volumePercent;

    // --- Disari acilan anlik durum (Faz L2, IPC icin) -------------------------
    // TEK YAZICI bu servisin dongusudur; IPC sunucusu yalnizca OKUR. volatile
    // yeterli, kilit gerekmez: A7'nin tek sahip kurali bozulmuyor, cunku disaridan
    // yazan yok. Okuyan tutarsiz bir cift satir gorebilir (L0 yeni, L1 eski) — bu
    // 200 ms'lik bir ekranda onemsiz, kilit maliyetine degmez.
    volatile string _lastLine0 = "";
    volatile string _lastLine1 = "";
    volatile bool _backlight = true;

    /// <summary>LCD'nin o an gosterdigi ust satir.</summary>
    public string CurrentLine0 => _lastLine0;

    /// <summary>LCD'nin o an gosterdigi alt satir.</summary>
    public string CurrentLine1 => _lastLine1;

    /// <summary>Arka isik bizim bildigimiz kadariyla acik mi.</summary>
    public bool BacklightOn => _backlight;

    /// <summary>Seri baglanti su anda ayakta mi.</summary>
    public bool IsSerialConnected => _serial?.IsConnected == true;

    /// <summary>Acik olan seri port yolu; bagli degilse bos.</summary>
    public string CurrentPort => _serial?.CurrentPort ?? "";

    /// <summary>
    /// Arka isigi acar/kapatir (arayuzdeki "LCD ac/kapa"). Kapaliyken cizim devam
    /// eder — firmware yalnizca arka isigi sonduruyor, durum kaybolmuyor; yeniden
    /// acildiginda ekran zaten guncel olur.
    /// </summary>
    public void SetBacklight(bool on)
    {
        var s = _serial;
        if (s is null || !s.IsConnected) return;

        Send(on ? "ON" : "OFF");
        _backlight = on;
        if (on) { _painter.Reset(); _lastRender = DateTime.MinValue; }
    }

    public LcdService(AppConfig config, AppState state, NasCoordinator nas,
                      LinuxTelemetry telemetry, ShellShortcutRunner shortcuts, ILog log)
    {
        _config = config;
        _state = state;
        _nas = nas;
        _telemetry = telemetry;
        _shortcuts = shortcuts;
        _log = log;
        _nas.AlertTicker = text => _animator.ShowTicker(text, DateTime.Now, TickerLifetime);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_config.EnableArduinoModule)
        {
            _log.Info("Arduino modulu config'te kapali; LCD servisi bosta.");
            return;
        }

        StartSerial();

        if (!string.IsNullOrWhiteSpace(InjectEvents)) _ = InjectAsync(InjectEvents!, stoppingToken);

        var interval = TimeSpan.FromMilliseconds(Math.Max(50, _config.LcdIntervalMs));

        while (!stoppingToken.IsCancellationRequested)
        {
            bool handled = false;
            while (_input.Reader.TryRead(out string? line))
            {
                HandleLine(line);
                handled = true;
            }

            var now = DateTime.Now;
            bool heartbeat = now - _lastHeartbeat >= Heartbeat;

            if (handled || heartbeat || now - _lastRender >= interval)
            {
                Render(forced: handled || heartbeat, now);
                _lastRender = now;
                if (heartbeat) _lastHeartbeat = now;
            }

            try { await Task.Delay(PollMs, stoppingToken); }
            catch (OperationCanceledException) { break; }
        }
    }

    /// <summary>Teshis olaylarini gercek seri satirlariyla AYNI kanaldan besler.</summary>
    async Task InjectAsync(string script, CancellationToken ct)
    {
        _log.Info("TESHIS: sentetik encoder olaylari enjekte edilecek -> " + script);

        foreach (string item in script.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = item.Split(':', 2);
            string ev = parts[0].Trim().ToUpperInvariant();
            double delay = parts.Length > 1 && double.TryParse(parts[1].Trim(),
                System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out double d) ? d : 2.0;

            try { await Task.Delay(TimeSpan.FromSeconds(delay), ct); }
            catch (OperationCanceledException) { return; }

            _log.Info("TESHIS: sentetik olay EV:" + ev);
            Enqueue("EV:" + ev);
        }
    }

    void StartSerial()
    {
        _serial = new SerialLink(_log,
            resolvePort: () => LinuxPortDiscovery.Resolve(_config.ArduinoPort),
            baud: () => _config.ArduinoBaud);

        _serial.Connected += () =>
        {
            // Kesfedilen portu config'e geri yaz ki bir sonraki acilis aramasin.
            lock (_config.SyncRoot)
            {
                if (_config.ArduinoPort != _serial!.CurrentPort)
                {
                    _config.ArduinoPort = _serial.CurrentPort;
                    _config.MarkDirty();
                }
            }

            Send("ON");
            _painter.Reset();          // ekran yeni acildi, ne yazdigini bilmiyoruz
            Enqueue("CMD:READY");
        };

        _serial.LineReceived += line => Enqueue(line);
        _serial.Start();
    }

    void Enqueue(string line)
    {
        // Kanal dolu kalirsa en eskisi dusuruluyor (BoundedChannelFullMode.DropOldest):
        // encoder olaylari birikmis bir kuyrukta gecikmeli oynamaktansa kaybolsun.
        _input.Writer.TryWrite(line);
    }

    void HandleLine(string line)
    {
        if (TraceSerial) _log.Info("SERI< " + line);
        else _log.Debug("Arduino'dan gelen: " + line);

        if (line.StartsWith("EV:", StringComparison.Ordinal)) { ApplyInput(line.Substring(3)); return; }

        if (line is "CMD:READY" or "CMD:UPDATE")
        {
            _painter.Reset();
            _ = _nas.RefreshCatalogAsync();
            return;
        }

        if (line is "CMD:APPS" or "CMD:POOLS" or "CMD:SHORTCUTS") _ = _nas.RefreshCatalogAsync();
    }

    void ApplyInput(string ev)
    {
        LcdInput input;
        switch (ev)
        {
            case "UP": input = LcdInput.Up; break;
            case "DN": input = LcdInput.Down; break;
            case "CLICK": input = LcdInput.Click; break;
            case "BACK": input = LcdInput.Back; break;
            default: return;
        }

        var data = _state.BuildViewData(_config);
        var layout = LcdMenuLayout.For(data.Counts);
        var previous = _menu;
        var transition = LcdMenuModel.Apply(previous, input, data.Counts, layout);
        _menu = transition.State;

        // Mod ya da sayfa degistiyse ekrani temizle ve tam yeniden cizime zorla.
        if (_menu.Mode != previous.Mode || _menu.Page != previous.Page)
        {
            Send("CLR");
            _painter.Reset();
            _animator.ResetScroll();
        }

        RunEffect(transition.Effect, transition.EffectIndex);
    }

    void RunEffect(LcdEffect effect, int index)
    {
        switch (effect)
        {
            case LcdEffect.VolumeUp: NudgeVolume(+2); break;
            case LcdEffect.VolumeDown: NudgeVolume(-2); break;
            case LcdEffect.RequestSync: _ = _nas.RefreshCatalogAsync(); break;
            case LcdEffect.ToggleApp: _ = _nas.ToggleAppAsync(index); break;
            case LcdEffect.RunShortcut: RunShortcut(index); break;
            case LcdEffect.NasReboot: _ = _nas.PowerAsync("REBOOT"); break;
            case LcdEffect.NasShutdown: _ = _nas.PowerAsync("SHUTDOWN"); break;
        }
    }

    void NudgeVolume(int delta)
    {
        int? current = _telemetry.ReadVolumePercent();
        if (current is null) { _log.Debug("Ses seviyesi okunamadi; encoder yok sayildi."); return; }

        int target = Math.Clamp(current.Value + delta, 0, 100);
        _telemetry.SetVolumePercent(target);
        _volumePercent = target;
        _animator.ShowVolume(DateTime.Now, VolumeOverlay);
    }

    void RunShortcut(int index)
    {
        var list = _config.Shortcuts;
        if (index < 0 || index >= list.Count) return;
        _shortcuts.Run(list[index]);
    }

    void Render(bool forced, DateTime now)
    {
        if (_serial is null || !_serial.IsConnected) return;

        _animator.Advance(now);

        var data = _state.BuildViewData(_config);
        var layout = LcdMenuLayout.For(data.Counts);

        var ctx = new LcdRenderContext(
            Now: now,
            ScrollOffset: _animator.ScrollOffset,
            VolumeActive: _animator.IsVolumeActive(now),
            VolumePercent: _volumePercent,
            TickerText: _animator.TickerText,
            TickerOffset: _animator.TickerOffset);

        var frame = LcdFormatter.Render(_menu, data, ctx, layout);

        // IPC'nin okudugu "ekranda su an ne yaziyor" — cizimin YAN URUNU, ayri bir
        // hesap degil; yani arayuzde gorulen satirlar LCD'dekiyle ayni koddan gelir.
        _lastLine0 = frame.Line0;
        _lastLine1 = frame.Line1;

        foreach (string command in _painter.Paint(frame, forced))
            Send(command);
    }

    /// <summary>Hatta yazar; izleme aciksa komutu loga da dusurur.</summary>
    void Send(string command)
    {
        _serial?.Send(command);
        if (TraceSerial) _log.Info("SERI> " + command);
    }

    /// <summary>
    /// SIGTERM/SIGINT yolu. Ekranda "BYE BYE" birakip portu birakiriz; aksi halde
    /// LCD son kareyi 20 saniye (firmware watchdog'u) boyunca donuk gosterir ve
    /// servis yeniden baslarken port hala tutulu olabilir.
    /// </summary>
    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken);

        try
        {
            if (_serial is not null && _serial.IsConnected)
            {
                _log.Info("Kapanis: LCD'ye veda gonderiliyor.");
                SendGoodbye();
            }
        }
        catch (Exception ex) { _log.Error("Veda gonderilemedi", ex); }
        finally
        {
            _serial?.Dispose();
            _serial = null;
        }
    }

    /// <summary>Uyku oncesi de kullanilir (SleepWatchService).</summary>
    public void SendGoodbye()
    {
        var s = _serial;
        if (s is null || !s.IsConnected) return;

        Send("CLR");
        Send("L0=    BYE BYE!    ");
        Send("L1=  SYSTEM OFF?   ");
        Send("OFF");
        _backlight = false;
        Thread.Sleep(500);   // baytlar hattan cikana kadar
        _painter.Reset();
    }

    /// <summary>Uyanis sonrasi: ekrani bastan cizdir.</summary>
    public void WakeUp()
    {
        var s = _serial;
        if (s is null || !s.IsConnected) return;
        Send("ON");
        _backlight = true;
        _painter.Reset();
        _lastRender = DateTime.MinValue;
    }
}
