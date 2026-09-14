namespace KontroXXL.Core.Configuration;

/// <summary>
/// Yazilabilir her seyin yolu buradan gecer.
/// A6: v2 bunlari exe'nin yanina yaziyordu. Velopack kurulum klasorunu (`current/`)
/// her guncellemede DEGISTIRDIGI icin oraya yazilan her sey guncellemede kaybolur;
/// Program Files'a kurulunca da yazma izni yoktur.
/// </summary>
/// <remarks>
/// Faz L1: ana bilgisayar Linux oldu. Windows'ta config ve durum ayni kokte durur
/// (%APPDATA%\KontroXXL) — bu davranis DEGISMEDI. Unix'te XDG ayrimi gecerlidir:
/// kullanicinin elle duzenledigi config `$XDG_CONFIG_HOME`, makinenin urettigi log
/// ve crash dosyalari `$XDG_STATE_HOME` altina gider. Ikisini ayirmak, config
/// dizinini senkronlayan araclara log gurultusu tasimamak icindir.
/// </remarks>
public sealed class AppPaths
{
    public const string AppFolderName = "KontroXXL";

    /// <summary>Kullanicinin duzenledigi yapilandirmanin koku.</summary>
    public string Root { get; }

    /// <summary>Makinenin urettigi durumun koku (log, crash, sir dosyasi).</summary>
    public string StateRoot { get; }

    /// <summary>Log dosyalarinin dizini.</summary>
    public string LogDir { get; }

    /// <summary>
    /// Faz 2 anlami: her sey tek kokte, loglar `logs/` altinda. Windows yolu bunu kullanir
    /// ve mevcut kurulumlardaki dosyalar yerinde kalir.
    /// </summary>
    public AppPaths(string root) : this(root, root, Path.Combine(root, "logs")) { }

    public AppPaths(string root, string stateRoot, string logDir)
    {
        Root = root;
        StateRoot = stateRoot;
        LogDir = logDir;
    }

    public string ConfigFile => Path.Combine(Root, "config.json");
    public string LogFile => Path.Combine(LogDir, "app.log");
    public string CrashLog => Path.Combine(StateRoot, "crash.log");

    /// <summary>
    /// Sir dosyasi (Linux'ta `secret-tool` yoksa kullanilir). Durum kokunde tutulur:
    /// config dosyasinin yaninda degil, cunku config elle duzenlenip paylasilabiliyor.
    /// </summary>
    public string SecretFile => Path.Combine(StateRoot, "apikey");

    /// <summary>
    /// Windows: Roaming AppData altinda. Velopack kurulumu %LOCALAPPDATA%\KontroXXL
    /// kullaniyor — kasten farkli dal, kaldirma sirasinda kullanici verisi silinmesin diye.
    /// Unix: XDG kurallari (bkz. <see cref="ForUnix"/>).
    /// </summary>
    public static AppPaths ForCurrentUser()
    {
        if (OperatingSystem.IsWindows())
            return new AppPaths(Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), AppFolderName));

        return ForUnix(
            Environment.GetEnvironmentVariable("XDG_CONFIG_HOME"),
            Environment.GetEnvironmentVariable("XDG_STATE_HOME"),
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
    }

    /// <summary>
    /// XDG yollarini kurar. Ortam degiskenleri PARAMETRE olarak alinir ki test, surecin
    /// gercek ortamini kirletmeden her kombinasyonu deneyebilsin.
    /// </summary>
    /// <remarks>
    /// XDG Base Directory spec'i mutlak olmayan bir degeri "ayarlanmamis" sayar. Bu
    /// onemli: goreli bir deger kabul edilseydi yapilandirma, servisin o anki calisma
    /// dizinine yazilirdi — systemd birimi icin ongorulemez bir yer.
    /// </remarks>
    public static AppPaths ForUnix(string? xdgConfigHome, string? xdgStateHome, string home)
    {
        string configBase = Usable(xdgConfigHome) ?? Path.Combine(home, ".config");
        string stateBase = Usable(xdgStateHome) ?? Path.Combine(home, ".local", "state");

        string state = Path.Combine(stateBase, AppFolderName);
        return new AppPaths(Path.Combine(configBase, AppFolderName), state, state);
    }

    static string? Usable(string? value) =>
        !string.IsNullOrWhiteSpace(value) && Path.IsPathRooted(value) ? value : null;
}
