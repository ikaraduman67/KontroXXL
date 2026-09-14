using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using KontroXXL.Core.Ipc;
using KontroXXL.Desktop.Services;

namespace KontroXXL.Desktop.ViewModels;

/// <summary>
/// Ayarlar sekmesi. Yalnizca KULLANICININ DEGISTIRDIGI alanlari servise gonderir.
/// </summary>
/// <remarks>
/// <para>
/// Faz 2 dersinin bu fazdaki hali: elimizdeki kopya bayat olabilir, o yuzden tum
/// ayarlari toptan geri yollamayiz. <see cref="SaveAsync"/> yalnizca dokunulan
/// alanlari tasir; dokunulmayan bir ayari bu ekran EZEMEZ.
/// </para>
/// <para>
/// Ayni kural ters yonde de gecerli: servisten yeni bir durum karesi geldiginde
/// kullanicinin o an duzenledigi alan UZERINE YAZILMAZ; yalnizca dokunulmamis alanlar
/// tazelenir. Aksi halde bir metin kutusuna yazarken saniyede bir yazdiginiz silinirdi.
/// </para>
/// <para>
/// <b>API anahtari hic okunmaz.</b> Servis yalnizca "anahtar var mi" bilgisini yollar;
/// bu ekran yalnizca YENI bir anahtar yazabilir ve o da <c>--set-api-key</c> ile ayni
/// yoldan, ayni depoya gider.
/// </para>
/// </remarks>
public sealed partial class SettingsViewModel : ObservableObject
{
    readonly ICommandSink _sink;
    readonly Action<string> _report;
    readonly HashSet<string> _touched = new(StringComparer.Ordinal);

    ConfigState _baseline = new();

    public SettingsViewModel(ICommandSink sink, Action<string> report)
    {
        _sink = sink;
        _report = report;
    }

    [ObservableProperty] string _truenasIp = "";
    [ObservableProperty] string _arduinoPort = "";
    [ObservableProperty] bool _autoDetectPort;
    [ObservableProperty] string _baud = "";
    [ObservableProperty] string _lcdIntervalMs = "";
    [ObservableProperty] string _pcIntervalMs = "";
    [ObservableProperty] string _nasIntervalMs = "";
    [ObservableProperty] string _flushIntervalMs = "";
    [ObservableProperty] bool _notifyOnNasAlerts;
    [ObservableProperty] bool _enableNasModule;
    [ObservableProperty] bool _enableArduinoModule;
    [ObservableProperty] bool _enableShortcutsModule;

    /// <summary>Yalnizca yazilir; servisten hicbir zaman okunmaz.</summary>
    [ObservableProperty] string _apiKeyInput = "";

    [ObservableProperty] bool _hasKey;
    [ObservableProperty] bool _keyUnreadable;

    /// <summary>Kayitli anahtar cozulemedigi icin NAS susuyor — kullaniciya soylenmeli.</summary>
    public string KeyStatusText =>
        KeyUnreadable ? "⚠ Kayıtlı anahtar bu makinede çözülemedi. Değer korundu; yeni anahtar girin."
        : HasKey ? "Anahtar kayıtlı."
        : "Anahtar yok — NAS modülü susuyor.";

    public bool IsDirty => _touched.Count > 0 || ApiKeyInput.Length > 0;

    /// <summary>
    /// Servisten gelen anlik durumu uygular. Kullanicinin dokundugu alanlara DOKUNMAZ.
    /// </summary>
    public void Apply(ConfigState cfg)
    {
        _baseline = cfg;

        Set(nameof(TruenasIp), () => TruenasIp = cfg.TruenasIp);
        Set(nameof(ArduinoPort), () => ArduinoPort = cfg.ArduinoPort);
        Set(nameof(AutoDetectPort), () => AutoDetectPort = cfg.AutoDetectPort);
        Set(nameof(Baud), () => Baud = Num(cfg.Baud));
        Set(nameof(LcdIntervalMs), () => LcdIntervalMs = Num(cfg.LcdIntervalMs));
        Set(nameof(PcIntervalMs), () => PcIntervalMs = Num(cfg.PcIntervalMs));
        Set(nameof(NasIntervalMs), () => NasIntervalMs = Num(cfg.NasIntervalMs));
        Set(nameof(FlushIntervalMs), () => FlushIntervalMs = Num(cfg.ConfigFlushIntervalMs));
        Set(nameof(NotifyOnNasAlerts), () => NotifyOnNasAlerts = cfg.NotifyOnNasAlerts);
        Set(nameof(EnableNasModule), () => EnableNasModule = cfg.EnableNasModule);
        Set(nameof(EnableArduinoModule), () => EnableArduinoModule = cfg.EnableArduinoModule);
        Set(nameof(EnableShortcutsModule), () => EnableShortcutsModule = cfg.EnableShortcutsModule);

        HasKey = cfg.HasKey;
        KeyUnreadable = cfg.KeyUnreadable;
        OnPropertyChanged(nameof(KeyStatusText));
    }

    /// <summary>Kullanicinin degistirdigi alanlari toplar. Testler bunu dogrudan kullanir.</summary>
    public Dictionary<string, string> BuildChanges()
    {
        var changes = new Dictionary<string, string>(StringComparer.Ordinal);

        Diff(changes, "ip", nameof(TruenasIp), TruenasIp, _baseline.TruenasIp);
        Diff(changes, "arduinoPort", nameof(ArduinoPort), ArduinoPort, _baseline.ArduinoPort);
        Diff(changes, "autoDetect", nameof(AutoDetectPort), B(AutoDetectPort), B(_baseline.AutoDetectPort));
        Diff(changes, "baud", nameof(Baud), Baud, Num(_baseline.Baud));
        Diff(changes, "lcdMs", nameof(LcdIntervalMs), LcdIntervalMs, Num(_baseline.LcdIntervalMs));
        Diff(changes, "pcMs", nameof(PcIntervalMs), PcIntervalMs, Num(_baseline.PcIntervalMs));
        Diff(changes, "nasMs", nameof(NasIntervalMs), NasIntervalMs, Num(_baseline.NasIntervalMs));
        Diff(changes, "flushMs", nameof(FlushIntervalMs), FlushIntervalMs, Num(_baseline.ConfigFlushIntervalMs));
        Diff(changes, "notify", nameof(NotifyOnNasAlerts), B(NotifyOnNasAlerts), B(_baseline.NotifyOnNasAlerts));
        Diff(changes, "nasModule", nameof(EnableNasModule), B(EnableNasModule), B(_baseline.EnableNasModule));
        Diff(changes, "arduinoModule", nameof(EnableArduinoModule), B(EnableArduinoModule), B(_baseline.EnableArduinoModule));
        Diff(changes, "shortcutModule", nameof(EnableShortcutsModule), B(EnableShortcutsModule), B(_baseline.EnableShortcutsModule));

        return changes;
    }

    [RelayCommand]
    public async Task SaveAsync()
    {
        if (!_sink.IsConnected) { _report("Servis çalışmıyor; ayarlar kaydedilemedi."); return; }

        // Anahtar once: adres degistiyse NAS'in yeni anahtarla konusmaya baslamasi icin
        // once anahtarin yerinde olmasi gerekir.
        if (ApiKeyInput.Trim().Length > 0)
        {
            var keyAck = await _sink.SendAsync(IpcProtocol.CmdConfigSetApiKey,
                new Dictionary<string, string> { [IpcProtocol.ArgKey] = ApiKeyInput.Trim() });

            _report(keyAck.Message);
            if (!keyAck.Ok) return;          // anahtar reddedildi: geri kalanina dokunma
            ApiKeyInput = "";
        }

        var changes = BuildChanges();
        if (changes.Count == 0) { _touched.Clear(); _report("Değişiklik yok."); return; }

        var ack = await _sink.SendAsync(IpcProtocol.CmdConfigSet, changes);
        _report(ack.Message);
        if (ack.Ok) _touched.Clear();
    }

    [RelayCommand]
    async Task ReloadAsync()
    {
        _touched.Clear();
        ApiKeyInput = "";
        _report((await _sink.SendAsync(IpcProtocol.CmdConfigReload)).Message);
    }

    protected override void OnPropertyChanged(System.ComponentModel.PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);

        // Kullanici bir alani degistirdi: artik servisten gelen kare onu ezmesin.
        if (_applying || e.PropertyName is null) return;
        if (Editable.Contains(e.PropertyName)) _touched.Add(e.PropertyName);
    }

    static readonly HashSet<string> Editable = new(StringComparer.Ordinal)
    {
        nameof(TruenasIp), nameof(ArduinoPort), nameof(AutoDetectPort), nameof(Baud),
        nameof(LcdIntervalMs), nameof(PcIntervalMs), nameof(NasIntervalMs),
        nameof(FlushIntervalMs), nameof(NotifyOnNasAlerts), nameof(EnableNasModule),
        nameof(EnableArduinoModule), nameof(EnableShortcutsModule),
    };

    bool _applying;

    void Set(string property, Action assign)
    {
        if (_touched.Contains(property)) return;   // kullanici burayi duzenliyor

        _applying = true;
        try { assign(); }
        finally { _applying = false; }
    }

    void Diff(Dictionary<string, string> into, string wireKey, string property,
              string current, string baseline)
    {
        if (!_touched.Contains(property)) return;
        if (string.Equals(current, baseline, StringComparison.Ordinal)) return;
        into[wireKey] = current;
    }

    static string Num(int value) => value.ToString(CultureInfo.InvariantCulture);
    static string B(bool value) => value ? "true" : "false";
}
