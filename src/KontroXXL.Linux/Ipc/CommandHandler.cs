using System.Globalization;
using KontroXXL.Core.Ipc;
using KontroXXL.Core.Logging;
using KontroXXL.Core.Security;
using KontroXXL.Linux.Services;
using KontroXXL.Shared.Configuration;

namespace KontroXXL.Linux.Ipc;

/// <summary>
/// Arayuzden gelen komutlari uygular. Her komut bir <see cref="AckMessage"/> ile biter.
/// </summary>
/// <remarks>
/// <para>
/// <b>Yeni REST ya da seri kodu YOKTUR.</b> NAS komutlari <see cref="NasCoordinator"/>'in
/// mevcut yollarindan, LCD komutlari <see cref="LcdService"/>'in mevcut metodlarindan
/// gecer — yani arayuzden tetiklenen bir "uygulamayi durdur", encoder'dan tetiklenenle
/// ayni koddur.
/// </para>
/// <para>
/// <b>config.set sozlesmesi:</b> yalnizca GONDERILEN anahtarlar uygulanir. Arayuz
/// elindeki tum ayarlari geri yollamaz; boylece bayat bir kopya, kullanicinin baska bir
/// yerden degistirdigi bir ayari EZEMEZ. Faz 2'nin "kurtarilabilir veriyi kosulsuz
/// ezme" dersinin bu fazdaki karsiligi budur.
/// </para>
/// </remarks>
public sealed class CommandHandler
{
    readonly AppConfig _config;
    readonly NasCoordinator _nas;
    readonly LcdService _lcd;
    readonly ISecretProtector _secrets;
    readonly ILog _log;

    public CommandHandler(AppConfig config, NasCoordinator nas, LcdService lcd,
                          ISecretProtector secrets, ILog log)
    {
        _config = config;
        _nas = nas;
        _lcd = lcd;
        _secrets = secrets;
        _log = log;
    }

    public async Task<AckMessage> HandleAsync(CommandMessage cmd)
    {
        try
        {
            return cmd.Name switch
            {
                IpcProtocol.CmdCatalogRefresh => await CatalogAsync(cmd),
                IpcProtocol.CmdAppStart or IpcProtocol.CmdAppStop or IpcProtocol.CmdAppRestart
                    => await AppAsync(cmd),
                IpcProtocol.CmdNasPower => await PowerAsync(cmd),
                IpcProtocol.CmdLcdOn => Backlight(cmd, true),
                IpcProtocol.CmdLcdOff => Backlight(cmd, false),
                IpcProtocol.CmdConfigReload => Reload(cmd),
                IpcProtocol.CmdConfigSet => ConfigSet(cmd),
                IpcProtocol.CmdConfigSetApiKey => SetApiKey(cmd),

                // Bilinmeyen komut BAGLANTIYI KAPATMAZ: yeni bir arayuz eski bir
                // servise baglandiginda calisan kisim calismaya devam etsin.
                _ => Fail(cmd, "bilinmeyen komut: " + cmd.Name),
            };
        }
        catch (Exception ex)
        {
            _log.Error("IPC komutu basarisiz: " + cmd.Name, ex);
            return Fail(cmd, ex.Message);
        }
    }

    // --- NAS ---------------------------------------------------------------

    async Task<AckMessage> CatalogAsync(CommandMessage cmd)
    {
        if (!_nas.Enabled) return Fail(cmd, "NAS modulu kapali ya da anahtar yok.");
        await _nas.RefreshCatalogAsync();
        return Ok(cmd, "Listeler tazelendi.");
    }

    async Task<AckMessage> AppAsync(CommandMessage cmd)
    {
        if (!_nas.Enabled) return Fail(cmd, "NAS modulu kapali ya da anahtar yok.");

        string name = Arg(cmd, IpcProtocol.ArgName);
        if (name.Length == 0) return Fail(cmd, "uygulama adi bos.");

        string action = cmd.Name switch
        {
            IpcProtocol.CmdAppStart => "START",
            IpcProtocol.CmdAppStop => "STOP",
            _ => "RESTART",
        };

        _log.Info($"IPC: uygulama {name} -> {action}");
        await _nas.AppActionAsync(name, action);
        return Ok(cmd, $"{name}: {action} gonderildi.");
    }

    async Task<AckMessage> PowerAsync(CommandMessage cmd)
    {
        if (!_nas.Enabled) return Fail(cmd, "NAS modulu kapali ya da anahtar yok.");

        string action = Arg(cmd, IpcProtocol.ArgAction).ToUpperInvariant();
        if (action is not ("REBOOT" or "SHUTDOWN"))
            return Fail(cmd, "gecersiz guc komutu: " + action);

        _log.Info("IPC: NAS " + action);
        await _nas.PowerAsync(action);
        return Ok(cmd, "NAS " + action + " gonderildi.");
    }

    // --- LCD ---------------------------------------------------------------

    AckMessage Backlight(CommandMessage cmd, bool on)
    {
        if (!_lcd.IsSerialConnected) return Fail(cmd, "seri baglanti yok.");
        _lcd.SetBacklight(on);
        _log.Info("IPC: LCD arka isik " + (on ? "acildi" : "kapatildi"));
        return Ok(cmd, on ? "LCD acildi." : "LCD kapatildi.");
    }

    // --- Yapilandirma ------------------------------------------------------

    /// <summary>
    /// Diskteki dosyayi yeniden okur ve KULLANICI AYARLARINI canli nesneye tasir.
    /// Telemetri onbellegi (<c>Last*</c>) dokunulmaz: o, diskteki kopyadan daha yenidir.
    /// </summary>
    AckMessage Reload(CommandMessage cmd)
    {
        var fresh = AppConfig.Load(_config.SourcePath);
        if (fresh.LoadFailed)
            return Fail(cmd, "config.json okunamadi; MEVCUT ayarlar korundu.");

        fresh.UnprotectSecrets(_secrets);

        lock (_config.SyncRoot)
        {
            _config.TruenasIp = fresh.TruenasIp;
            _config.TruenasApiKey = fresh.TruenasApiKey;
            _config.TruenasApiKeyProtected = fresh.TruenasApiKeyProtected;
            _config.ArduinoPort = fresh.ArduinoPort;
            _config.AutoDetectPort = fresh.AutoDetectPort;
            _config.ArduinoBaud = fresh.ArduinoBaud;
            _config.NotifyOnNasAlerts = fresh.NotifyOnNasAlerts;
            _config.EnableNasModule = fresh.EnableNasModule;
            _config.EnableArduinoModule = fresh.EnableArduinoModule;
            _config.EnableShortcutsModule = fresh.EnableShortcutsModule;
            _config.Shortcuts = fresh.Shortcuts;
        }

        _nas.ApplyApiKey();
        _log.Info("IPC: yapilandirma diskten yeniden okundu.");

        // Araliklar (LcdIntervalMs vb.) dongulerin BASINDA bir kez okunuyor; yeniden
        // baslatmadan degismezler. Bunu kullaniciya soylemek, sessizce yok saymaktan iyi.
        return Ok(cmd, "Yapilandirma yeniden okundu. Aralik degisiklikleri icin " +
                       "servisi yeniden baslatin.");
    }

    AckMessage ConfigSet(CommandMessage cmd)
    {
        if (cmd.Args.Count == 0) return Fail(cmd, "degisiklik yok.");

        // IKI GECIS. Once hepsi cozulur, sonra hepsi uygulanir: bir alan bozuksa
        // yarisi uygulanmis bir yapilandirma birakmayalim. Bir dugmeye basan
        // kullanicinin gorecegi tek sey "kaydedildi" ya da "kaydedilmedi" olmali.
        var pending = new List<Action>();
        var applied = new List<string>();
        bool nasTouched = false;

        foreach (var (key, raw) in cmd.Args)
        {
            switch (key)
            {
                case "ip":
                    string ip = raw.Trim();
                    pending.Add(() => _config.TruenasIp = ip);
                    nasTouched = true;
                    break;

                case "arduinoPort":
                    string port = raw.Trim();
                    pending.Add(() => _config.ArduinoPort = port);
                    break;

                case "autoDetect":
                    if (!Bool(raw, out bool ad)) return Bad(cmd, key);
                    pending.Add(() => _config.AutoDetectPort = ad);
                    break;

                case "baud":
                    if (!Positive(raw, out int baud)) return Bad(cmd, key);
                    pending.Add(() => _config.ArduinoBaud = baud);
                    break;

                case "lcdMs":
                    if (!Positive(raw, out int lcdMs)) return Bad(cmd, key);
                    pending.Add(() => _config.LcdIntervalMs = lcdMs);
                    break;

                case "pcMs":
                    if (!Positive(raw, out int pcMs)) return Bad(cmd, key);
                    pending.Add(() => _config.PcIntervalMs = pcMs);
                    break;

                case "nasMs":
                    if (!Positive(raw, out int nasMs)) return Bad(cmd, key);
                    pending.Add(() => _config.NasIntervalMs = nasMs);
                    break;

                case "flushMs":
                    if (!Positive(raw, out int flushMs)) return Bad(cmd, key);
                    pending.Add(() => _config.ConfigFlushIntervalMs = flushMs);
                    break;

                case "notify":
                    if (!Bool(raw, out bool notify)) return Bad(cmd, key);
                    pending.Add(() => _config.NotifyOnNasAlerts = notify);
                    break;

                case "nasModule":
                    if (!Bool(raw, out bool nasModule)) return Bad(cmd, key);
                    pending.Add(() => _config.EnableNasModule = nasModule);
                    nasTouched = true;
                    break;

                case "arduinoModule":
                    if (!Bool(raw, out bool arduinoModule)) return Bad(cmd, key);
                    pending.Add(() => _config.EnableArduinoModule = arduinoModule);
                    break;

                case "shortcutModule":
                    if (!Bool(raw, out bool shortcutModule)) return Bad(cmd, key);
                    pending.Add(() => _config.EnableShortcutsModule = shortcutModule);
                    break;

                // Bilinmeyen alan sessizce yok sayilir: yeni bir arayuz eski bir
                // servise bagli oldugunda kalan alanlar yine kaydedilsin.
                default: continue;
            }
            applied.Add(key);
        }

        if (pending.Count == 0) return Fail(cmd, "taninan alan yok.");

        lock (_config.SyncRoot) { foreach (var apply in pending) apply(); }

        _config.MarkDirty();
        try { _config.Save(); }
        catch (Exception ex) { return Fail(cmd, "config.json yazilamadi: " + ex.Message); }

        if (nasTouched) _nas.ApplyApiKey();
        _log.Info("IPC: ayarlar guncellendi -> " + string.Join(", ", applied));
        return Ok(cmd, "Kaydedildi: " + string.Join(", ", applied));
    }

    /// <summary>
    /// Anahtari <c>--set-api-key</c> ile AYNI yoldan yazar: ayni politika, ayni
    /// koruyucu, ayni "sifreleme basarisizsa eskisini koru" kurali.
    /// </summary>
    AckMessage SetApiKey(CommandMessage cmd)
    {
        var evaluation = ApiKeyPolicy.Evaluate(Arg(cmd, IpcProtocol.ArgKey));
        if (!evaluation.IsUsable) return Fail(cmd, evaluation.Message);

        string previous;
        lock (_config.SyncRoot)
        {
            previous = _config.TruenasApiKey;
            _config.TruenasApiKey = evaluation.Key;
        }

        if (_config.ApplyProtection(_secrets) == SecretApplyResult.Failed)
        {
            lock (_config.SyncRoot) { _config.TruenasApiKey = previous; }
            return Fail(cmd, "Anahtar guvenli depoya yazilamadi; ONCEKI deger korundu.");
        }

        _config.MarkDirty();
        try { _config.Save(); }
        catch (Exception ex) { return Fail(cmd, "config.json yazilamadi: " + ex.Message); }

        _nas.ApplyApiKey();
        _log.Info("IPC: TrueNAS API anahtari guncellendi.");

        return Ok(cmd, evaluation.Status == ApiKeyStatus.Repaired
            ? ApiKeyPolicy.RepairedMessage
            : "Anahtar kaydedildi.");
    }

    // --- Yardimcilar -------------------------------------------------------

    static string Arg(CommandMessage cmd, string key) =>
        cmd.Args.TryGetValue(key, out string? v) ? v ?? "" : "";

    static bool Bool(string raw, out bool value) =>
        bool.TryParse(raw, out value);

    /// <summary>Sifirdan buyuk tam sayi. Aralik ve baud icin 0 ya da eksi anlamsizdir.</summary>
    static bool Positive(string raw, out int value) =>
        int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out value) && value > 0;

    static AckMessage Ok(CommandMessage cmd, string msg) =>
        new() { Id = cmd.Id, Ok = true, Message = msg };

    static AckMessage Fail(CommandMessage cmd, string msg) =>
        new() { Id = cmd.Id, Ok = false, Message = msg };

    /// <summary>Bicimi bozuk bir alan: HICBIR alan uygulanmaz, cunku yazim tek islemdir.</summary>
    static AckMessage Bad(CommandMessage cmd, string field) =>
        Fail(cmd, "gecersiz deger: " + field);
}
