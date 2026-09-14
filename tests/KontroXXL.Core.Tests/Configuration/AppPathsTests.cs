using KontroXXL.Core.Configuration;
using Xunit;

namespace KontroXXL.Core.Tests.Configuration;

public class AppPathsTests
{
    // Faz L1: testler artik Windows ayiricisi varsaymiyor. Dosya ADLARI hala birebir
    // dogrulaniyor (asil invaryant o); yalnizca birlestirme platforma birakildi.
    static string Under(string root, params string[] parts) => Path.Combine(new[] { root }.Concat(parts).ToArray());

    [Fact]
    public void All_paths_live_under_the_given_root()
    {
        string root = Path.Combine("X:", "kok");
        var p = new AppPaths(root);
        Assert.Equal(root, p.Root);
        Assert.StartsWith(root, p.ConfigFile);
        Assert.StartsWith(root, p.LogFile);
        Assert.StartsWith(root, p.CrashLog);
    }

    [Fact]
    public void Config_and_logs_have_the_expected_names()
    {
        string root = Path.Combine("X:", "kok");
        var p = new AppPaths(root);
        Assert.Equal(Under(root, "config.json"), p.ConfigFile);
        Assert.Equal(Under(root, "logs"), p.LogDir);
        Assert.Equal(Under(root, "logs", "app.log"), p.LogFile);
        Assert.Equal(Under(root, "crash.log"), p.CrashLog);
    }

    [Fact]
    public void Single_argument_constructor_keeps_state_in_the_same_root()
    {
        // Windows davranisinin korunmasi: tek argumanli kurucu Faz 2'deki anlamini
        // birebir surdurur — durum ve config ayni kokte, log alt klasorde.
        string root = Path.Combine("X:", "kok");
        var p = new AppPaths(root);
        Assert.Equal(root, p.StateRoot);
        Assert.Equal(Under(root, "logs"), p.LogDir);
    }

    [Fact]
    public void ForCurrentUser_points_at_roaming_appdata_not_the_install_dir()
    {
        var p = AppPaths.ForCurrentUser();
        string roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);

        Assert.StartsWith(roaming, p.Root);
        Assert.EndsWith("KontroXXL", p.Root);

        // Velopack kurulum kokunu %LOCALAPPDATA%\KontroXXL yapiyor; carpismamali.
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        Assert.False(p.Root.StartsWith(local, StringComparison.OrdinalIgnoreCase),
            $"config koku Velopack kurulum koku ile ayni dalda: {p.Root}");
    }

    // --- Faz L1: XDG kurallari ---------------------------------------------------

    [Fact]
    public void Unix_uses_xdg_config_home_when_it_is_set()
    {
        var p = AppPaths.ForUnix("/tmp/cfg", "/tmp/state", "/home/kullanici");
        Assert.Equal("/tmp/cfg/KontroXXL", p.Root);
        Assert.Equal("/tmp/cfg/KontroXXL/config.json", p.ConfigFile);
    }

    [Fact]
    public void Unix_falls_back_to_dot_config_when_xdg_config_home_is_empty()
    {
        // Bos dize de "ayarlanmamis" sayilmali; XDG spec'i mutlak olmayan degeri de
        // yok sayar — aksi halde "KontroXXL" goreli bir yola yazilmaya calisilirdi.
        foreach (string? bos in new[] { null, "", "   ", "goreli/yol" })
        {
            var p = AppPaths.ForUnix(bos, null, "/home/kullanici");
            Assert.Equal("/home/kullanici/.config/KontroXXL", p.Root);
        }
    }

    [Fact]
    public void Unix_falls_back_to_local_state_when_xdg_state_home_is_empty()
    {
        var p = AppPaths.ForUnix(null, null, "/home/kullanici");
        Assert.Equal("/home/kullanici/.local/state/KontroXXL", p.StateRoot);
        Assert.Equal("/home/kullanici/.local/state/KontroXXL/app.log", p.LogFile);
        Assert.Equal("/home/kullanici/.local/state/KontroXXL/crash.log", p.CrashLog);
    }

    [Fact]
    public void Unix_keeps_logs_out_of_the_config_directory()
    {
        // Kritik: config dizini kullanicinin elle duzenledigi yer, log dizini makinenin
        // yazdigi yer. Ayni olurlarsa bir yedekleme/senkron aracina log gurultusu girer.
        var p = AppPaths.ForUnix(null, null, "/home/kullanici");
        Assert.NotEqual(p.Root, p.StateRoot);
        Assert.False(p.LogFile.StartsWith(p.Root, StringComparison.Ordinal),
            $"log config kokunun altinda: {p.LogFile}");
    }

    [Fact]
    public void Unix_uses_xdg_state_home_when_it_is_set()
    {
        var p = AppPaths.ForUnix("/tmp/cfg", "/tmp/state", "/home/kullanici");
        Assert.Equal("/tmp/state/KontroXXL", p.StateRoot);
        Assert.Equal("/tmp/state/KontroXXL/app.log", p.LogFile);
    }
}
