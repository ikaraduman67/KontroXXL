using System.Diagnostics;
using System.Text;
using KontroXXL.Core.Logging;
using KontroXXL.Core.Security;

namespace KontroXXL.Linux.Platform;

/// <summary>
/// Linux'ta TrueNAS API anahtarini saklar. DPAPI yoktur; iki depo desteklenir:
/// <c>secret-tool</c> (libsecret / GNOME Keyring) varsa o, yoksa 0600 izinli bir dosya.
/// </summary>
/// <remarks>
/// <para>
/// config.json'a anahtarin KENDISI degil bir ISARET yazilir
/// (<c>linux-keyring:v1</c> ya da <c>linux-file:v1</c>). Boylece config dosyasi
/// paylasilabilir kalir ve sir tek bir yerde durur.
/// </para>
/// <para>
/// <b>Faz 2 dersi — ihlal edilemez:</b> Windows'tan gelen bir <c>TruenasApiKeyProtected</c>
/// bir DPAPI blob'udur ve burada COZULEMEZ. Bu durumda <see cref="Unprotect"/> null
/// dondurur; <c>AppConfig</c> bunu "SecretUnreadable" olarak isaretler ve
/// <c>ApplyProtection</c> blob'un UZERINE YAZMAZ. Yani kullanici Windows'a donerse
/// anahtari hala oradadir. Kurtarilabilir veri otomatik yazimla yok edilmez.
/// </para>
/// <para>
/// OLCUM (2026-09-14, bu makine): <c>secret-tool</c> KURULU DEGIL, dolayisiyla
/// dosya yolu kullaniliyor.
/// </para>
/// </remarks>
public sealed class LinuxSecretProtector : ISecretProtector
{
    public const string KeyringToken = "linux-keyring:v1";
    public const string FileToken = "linux-file:v1";

    const string SchemaAttribute = "kontroxxl";
    const string SchemaValue = "truenas-api-key";

    readonly string _secretFile;
    readonly ILog _log;
    readonly bool _hasSecretTool;

    public LinuxSecretProtector(string secretFile, ILog log)
    {
        _secretFile = secretFile;
        _log = log;
        _hasSecretTool = ProcessRunner.Exists("secret-tool");
    }

    /// <summary>Anahtar zinciri kullanilabiliyor mu (teshis icin).</summary>
    public bool UsesKeyring => _hasSecretTool;

    public string Protect(string? plain)
    {
        if (string.IsNullOrEmpty(plain)) return "";

        if (_hasSecretTool && StoreInKeyring(plain!)) return KeyringToken;

        return StoreInFile(plain!) ? FileToken : "";
    }

    public string? Unprotect(string? cipher)
    {
        if (string.IsNullOrEmpty(cipher)) return null;

        if (cipher == KeyringToken)
        {
            string? v = ReadFromKeyring();
            if (v is null) _log.Info("Anahtar zincirindeki TrueNAS anahtari okunamadi.");
            return v;
        }

        if (cipher == FileToken) return ReadFromFile();

        // Taninmayan bicim: neredeyse kesinlikle Windows'tan gelen bir DPAPI blob'u.
        // Sessizce basarisiz OLMA, ama UZERINE DE YAZMA — cagiran taraf uyaracak.
        _log.Info("config.json'daki API anahtari bu makinede cozulemiyor " +
                  "(Windows DPAPI blob'u olabilir). Deger KORUNUYOR; " +
                  "yeni anahtar icin: KontroXXL.Linux --set-api-key");
        return null;
    }

    bool StoreInKeyring(string plain)
    {
        try
        {
            var psi = new ProcessStartInfo("secret-tool",
                $"store --label=KontroXXL {SchemaAttribute} {SchemaValue}")
            {
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
            };

            using var p = Process.Start(psi);
            if (p is null) return false;

            p.StandardInput.Write(plain);
            p.StandardInput.Close();

            if (!p.WaitForExit(5000)) { try { p.Kill(true); } catch { } return false; }
            if (p.ExitCode != 0) return false;

            _log.Info("TrueNAS anahtari anahtar zincirine yazildi.");
            return true;
        }
        catch (Exception ex) { _log.Debug("secret-tool store basarisiz: " + ex.Message); return false; }
    }

    string? ReadFromKeyring()
    {
        string? v = ProcessRunner.Run("secret-tool", $"lookup {SchemaAttribute} {SchemaValue}", 5000);
        return string.IsNullOrWhiteSpace(v) ? null : v.Trim();
    }

    bool StoreInFile(string plain)
    {
        try
        {
            string dir = Path.GetDirectoryName(Path.GetFullPath(_secretFile)) ?? ".";
            Directory.CreateDirectory(dir);

            // Once 0600 ile OLUSTUR, sonra yaz: once yazip sonra izin duzeltmek,
            // dosyanin varsayilan umask ile dunyaya acik oldugu bir pencere birakir.
            string tmp = _secretFile + ".tmp";
            using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                RestrictToOwner(tmp);
                byte[] bytes = Encoding.UTF8.GetBytes(plain);
                fs.Write(bytes, 0, bytes.Length);
            }
            File.Move(tmp, _secretFile, overwrite: true);
            RestrictToOwner(_secretFile);

            _log.Info($"TrueNAS anahtari 0600 izinli dosyaya yazildi: {_secretFile}");
            return true;
        }
        catch (Exception ex) { _log.Error("Anahtar dosyasi yazilamadi", ex); return false; }
    }

    /// <summary>0600. Windows'ta anlamsizdir ve cagrilmaz (orada DPAPI kullanilir).</summary>
    static void RestrictToOwner(string path)
    {
        if (OperatingSystem.IsWindows()) return;
        File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
    }

    string? ReadFromFile()
    {
        try
        {
            if (!File.Exists(_secretFile)) return null;
            string v = File.ReadAllText(_secretFile).Trim();
            return v.Length == 0 ? null : v;
        }
        catch (Exception ex) { _log.Error("Anahtar dosyasi okunamadi", ex); return null; }
    }
}
