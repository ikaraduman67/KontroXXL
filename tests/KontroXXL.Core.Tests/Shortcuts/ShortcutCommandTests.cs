using KontroXXL.Core.Shortcuts;
using Xunit;

namespace KontroXXL.Core.Tests.Shortcuts;

public class ShortcutCommandTests
{
    [Fact]
    public void A_bare_command_is_passed_through()
    {
        Assert.Equal("obsidian", ShortcutCommand.Build("obsidian", null));
    }

    [Fact]
    public void Arguments_are_appended_with_a_single_space()
    {
        // Yakaladigi hata: ayirici koymamak ("flatpakrun md.obsidian") ya da
        // iki bosluk birakmak (kabuk icin zararsiz ama log'da kirli gorunur).
        Assert.Equal("flatpak run md.obsidian.Obsidian",
            ShortcutCommand.Build(" flatpak run ", " md.obsidian.Obsidian "));
    }

    [Fact]
    public void An_empty_argument_field_does_not_leave_a_trailing_space()
    {
        Assert.Equal("htop", ShortcutCommand.Build("htop", "   "));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void An_empty_path_yields_no_command(string? path)
    {
        // Bos kayit calistirilmamali: "/bin/sh -c ''" sessizce hicbir sey yapar ve
        // kullanici kisayolunun neden calismadigini anlamaz.
        Assert.Null(ShortcutCommand.Build(path, "-x"));
    }

    [Fact]
    public void Windows_style_paths_survive_untouched()
    {
        // Windows config'i Linux'a tasinirsa komut anlamsizdir AMA bozulmadan
        // gecmeli: kullanici loga bakip yolu tanisin, biz onu "onarmaya" calismayalim.
        Assert.Equal(@"C:\Program Files\App\app.exe --fast",
            ShortcutCommand.Build(@"C:\Program Files\App\app.exe", "--fast"));
    }
}
