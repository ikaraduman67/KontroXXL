using KontroXXL.Core.Logging;
using KontroXXL.Linux.Platform;
using KontroXXL.Shared.Configuration;
using Xunit;

namespace KontroXXL.Linux.Tests;

public class LinuxSecretProtectorTests : IDisposable
{
    readonly string _dir = Path.Combine(Path.GetTempPath(), "kx-secret-" + Guid.NewGuid().ToString("N"));

    public LinuxSecretProtectorTests() => Directory.CreateDirectory(_dir);
    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    string SecretFile => Path.Combine(_dir, "apikey");

    LinuxSecretProtector Create() => new(SecretFile, NullLog.Instance);

    [Fact]
    public void Config_never_receives_the_key_itself_only_a_pointer()
    {
        // Bu testin asil derdi: config.json paylasilabilir kalmali. Isaret degil de
        // anahtarin kendisi (ya da geri cevrilebilir bir kodlamasi) yazilirsa,
        // dosyayi biriyle paylasan kullanici NAS'ini da paylasmis olur.
        var p = Create();
        string pointer = p.Protect("7-gizli-anahtar");

        Assert.DoesNotContain("gizli", pointer, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(pointer, new[] { LinuxSecretProtector.KeyringToken, LinuxSecretProtector.FileToken });
    }

    [Fact]
    public void Round_trips_through_the_store()
    {
        var p = Create();
        string pointer = p.Protect("7-gizli-anahtar");
        Assert.Equal("7-gizli-anahtar", p.Unprotect(pointer));
    }

    [Fact]
    public void An_unknown_blob_is_reported_unreadable_rather_than_guessed()
    {
        // Windows'tan gelen DPAPI base64'u burada COZULEMEZ. Kritik olan, cozememenin
        // istisna degil null ile bildirilmesi: cagiran taraf bunu "SecretUnreadable"
        // olarak isaretleyip degeri KORUYACAK.
        var p = Create();
        Assert.Null(p.Unprotect("AQAAANCMnd8BFdERjHoAwE/Cl+sBAAAA=="));
    }

    [Fact]
    public void Empty_input_is_not_stored_and_empty_cipher_reads_as_null()
    {
        var p = Create();
        Assert.Equal("", p.Protect(""));
        Assert.Equal("", p.Protect(null));
        Assert.Null(p.Unprotect(""));
        Assert.Null(p.Unprotect(null));
    }

    [Fact]
    public void The_file_store_is_readable_only_by_its_owner()
    {
        // secret-tool kurulu degilse (bu makinede oyle) anahtar dosyaya iner.
        // 0600 olmazsa ev dizinini paylasan baska bir kullanici anahtari okur.
        var p = Create();
        if (p.UsesKeyring) return;              // anahtar zinciri varsa dosya hic olusmaz
        if (OperatingSystem.IsWindows()) return; // Unix izinleri yok; orada DPAPI kullanilir

        p.Protect("7-gizli-anahtar");

        Assert.True(File.Exists(SecretFile));
        var mode = File.GetUnixFileMode(SecretFile);
        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, mode);
    }

    [Fact]
    public void A_windows_blob_survives_a_save_on_linux()
    {
        // FAZ 2 DERSININ TESTI. Windows'ta sifrelenmis bir anahtarla gelen config.json
        // Linux'ta acildiginda: cozulemez -> SecretUnreadable. Kullanici yeni bir
        // anahtar GIRMEDIGI surece kaydetme, eski blob'un uzerine BOS deger yazmamali;
        // aksi halde kullanici Windows'a donduginde anahtari yok olurdu.
        const string windowsBlob = "AQAAANCMnd8BFdERjHoAwE/Cl+sBAAAA==";

        var config = new AppConfig { TruenasApiKeyProtected = windowsBlob };
        var p = Create();

        config.UnprotectSecrets(p);
        Assert.True(config.SecretUnreadable);
        Assert.Equal("", config.TruenasApiKey);

        Assert.Equal(SecretApplyResult.Unchanged, config.ApplyProtection(p));
        Assert.Equal(windowsBlob, config.TruenasApiKeyProtected);
    }

    [Fact]
    public void A_newly_entered_key_does_replace_the_unreadable_blob()
    {
        // Ters yon: kullanici GERCEKTEN yeni bir anahtar girdiyse eski blob'a
        // yapismak da bir hata olurdu.
        var config = new AppConfig { TruenasApiKeyProtected = "AQAAANCMnd8BFdERjHoAwE/Cl+sBAAAA==" };
        var p = Create();
        config.UnprotectSecrets(p);

        config.TruenasApiKey = "1-yeni-anahtar";
        Assert.Equal(SecretApplyResult.Applied, config.ApplyProtection(p));
        Assert.NotEqual("AQAAANCMnd8BFdERjHoAwE/Cl+sBAAAA==", config.TruenasApiKeyProtected);
        Assert.False(config.SecretUnreadable);
        Assert.Equal("1-yeni-anahtar", p.Unprotect(config.TruenasApiKeyProtected));
    }
}

public class LinuxPortDiscoveryTests
{
    [Fact]
    public void Finds_the_arduino_attached_to_this_machine()
    {
        // Bu test ORTAMA baglidir ve bilerek oyle: Arduino takili degilse atlanir,
        // takiliysa kesfin gercek /dev icerigiyle calistigini kanitlar.
        var byId = LinuxPortDiscovery.ByIdPaths();
        var ttys = LinuxPortDiscovery.TtyDevices();
        if (byId.Count == 0 && ttys.Count == 0) return;   // donanim yok, atla

        string? resolved = LinuxPortDiscovery.Resolve(null);
        Assert.NotNull(resolved);
        Assert.True(File.Exists(resolved) || Directory.Exists(resolved) ||
                    resolved!.StartsWith("/dev/", StringComparison.Ordinal));
    }

    [Fact]
    public void Listing_a_missing_directory_is_not_an_error()
    {
        // /dev/serial/by-id yalnizca bir USB-seri cihaz takiliyken var olur.
        Assert.NotNull(LinuxPortDiscovery.ByIdPaths());
        Assert.NotNull(LinuxPortDiscovery.TtyDevices());
    }
}
