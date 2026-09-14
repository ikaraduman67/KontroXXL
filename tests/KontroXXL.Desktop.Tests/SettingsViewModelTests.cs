using KontroXXL.Core.Ipc;
using KontroXXL.Desktop.ViewModels;

namespace KontroXXL.Desktop.Tests;

/// <summary>
/// Ayarlarin tek kurali: kullanicinin DOKUNMADIGI hicbir sey hatta cikmaz, hicbir sey
/// ekranda ezilmez. Faz 2'nin "kurtarilabilir veriyi kosulsuz ezme" dersi.
/// </summary>
public class SettingsViewModelTests
{
    static ConfigState Baseline() => new()
    {
        TruenasIp = "192.168.50.163",
        HasKey = true,
        ArduinoPort = "/dev/ttyUSB0",
        AutoDetectPort = true,
        Baud = 115200,
        LcdIntervalMs = 200,
        PcIntervalMs = 1000,
        NasIntervalMs = 5000,
        ConfigFlushIntervalMs = 30000,
        NotifyOnNasAlerts = true,
        EnableNasModule = true,
        EnableArduinoModule = true,
        EnableShortcutsModule = false,
    };

    static SettingsViewModel Fresh(FakeSink sink)
    {
        var vm = new SettingsViewModel(sink, _ => { });
        vm.Apply(Baseline());
        return vm;
    }

    [Fact]
    public void The_current_config_is_shown_but_the_key_never_is()
    {
        var vm = Fresh(new FakeSink());

        Assert.Equal("192.168.50.163", vm.TruenasIp);
        Assert.Equal("115200", vm.Baud);
        Assert.True(vm.NotifyOnNasAlerts);
        Assert.False(vm.EnableShortcutsModule);

        Assert.Equal("", vm.ApiKeyInput);       // anahtar OKUNMAZ
        Assert.True(vm.HasKey);
    }

    [Fact]
    public async Task Only_the_edited_field_travels()
    {
        var sink = new FakeSink();
        var vm = Fresh(sink);

        vm.TruenasIp = "10.0.0.9";
        await vm.SaveAsync();

        var (name, args) = Assert.Single(sink.Sent);
        Assert.Equal(IpcProtocol.CmdConfigSet, name);
        Assert.Equal(new[] { "ip" }, args.Keys.ToArray());
        Assert.Equal("10.0.0.9", args["ip"]);
    }

    [Fact]
    public async Task Several_edits_travel_together()
    {
        var sink = new FakeSink();
        var vm = Fresh(sink);

        vm.NotifyOnNasAlerts = false;
        vm.NasIntervalMs = "8000";
        await vm.SaveAsync();

        var args = Assert.Single(sink.Sent).Args;
        Assert.Equal(2, args.Count);
        Assert.Equal("false", args["notify"]);
        Assert.Equal("8000", args["nasMs"]);
    }

    /// <summary>Dokunup eski degere geri donmek bir degisiklik DEGILDIR.</summary>
    [Fact]
    public async Task Editing_back_to_the_original_value_sends_nothing()
    {
        var sink = new FakeSink();
        var vm = Fresh(sink);

        vm.TruenasIp = "10.0.0.9";
        vm.TruenasIp = "192.168.50.163";
        await vm.SaveAsync();

        Assert.Empty(sink.Sent);
    }

    [Fact]
    public async Task Saving_without_edits_sends_nothing()
    {
        var sink = new FakeSink();
        var vm = Fresh(sink);

        await vm.SaveAsync();

        Assert.Empty(sink.Sent);
    }

    /// <summary>
    /// Saniyede bir gelen durum karesi, kullanicinin O AN yazdigi alani silmemeli —
    /// ama dokunmadigi alanlari tazelemeli.
    /// </summary>
    [Fact]
    public void An_incoming_frame_refreshes_untouched_fields_only()
    {
        var vm = Fresh(new FakeSink());
        vm.TruenasIp = "10.0.0.";                 // kullanici yaziyor

        var moved = Baseline();
        moved.TruenasIp = "192.168.1.1";          // baska bir yerden degisti
        moved.NasIntervalMs = 9000;
        vm.Apply(moved);

        Assert.Equal("10.0.0.", vm.TruenasIp);    // yazdigi silinmedi
        Assert.Equal("9000", vm.NasIntervalMs);   // dokunmadigi tazelendi
    }

    /// <summary>
    /// Kullanicinin duzenledigi alan, servis o sirada baska bir degere gitse bile
    /// KULLANICININ yazdigi degerle gonderilir — ekranda gordugu sey neyse o kaydedilir.
    /// </summary>
    [Fact]
    public async Task The_users_own_value_wins_over_a_frame_that_arrives_meanwhile()
    {
        var sink = new FakeSink();
        var vm = Fresh(sink);

        vm.NasIntervalMs = "6000";                // kullanici duzenledi

        var moved = Baseline();
        moved.NasIntervalMs = 9000;               // servis baska bir degere gitti
        vm.Apply(moved);

        await vm.SaveAsync();

        Assert.Equal("6000", vm.NasIntervalMs);
        Assert.Equal("6000", Assert.Single(sink.Sent).Args["nasMs"]);
    }

    /// <summary>
    /// Bir alana dokunup AYNI degeri yazmak duzenleme sayilmaz: hicbir sey gonderilmez.
    /// </summary>
    [Fact]
    public async Task Assigning_the_same_value_is_not_an_edit()
    {
        var sink = new FakeSink();
        var vm = Fresh(sink);

        vm.NasIntervalMs = "5000";                // zaten 5000'di

        await vm.SaveAsync();

        Assert.Empty(sink.Sent);
    }

    [Fact]
    public async Task A_new_api_key_goes_through_its_own_command_and_is_then_cleared()
    {
        var sink = new FakeSink();
        var vm = Fresh(sink);

        vm.ApiKeyInput = "  1-abcdef  ";
        vm.TruenasIp = "10.0.0.9";
        await vm.SaveAsync();

        Assert.Equal(IpcProtocol.CmdConfigSetApiKey, sink.Sent[0].Name);
        Assert.Equal("1-abcdef", sink.Sent[0].Args[IpcProtocol.ArgKey]);   // kirpildi
        Assert.Equal(IpcProtocol.CmdConfigSet, sink.Sent[1].Name);
        Assert.Equal("", vm.ApiKeyInput);                                   // ekranda kalmaz
    }

    /// <summary>
    /// Anahtar reddedilirse geri kalan ayarlar da yazilmaz: kullanici tek bir
    /// "Kaydet"e basti, yarim bir sonuc almamali.
    /// </summary>
    [Fact]
    public async Task A_rejected_key_stops_the_whole_save()
    {
        var sink = new FakeSink { Reply = new AckMessage { Ok = false, Message = "anahtar gecersiz" } };
        var vm = Fresh(sink);

        vm.ApiKeyInput = "bozuk";
        vm.TruenasIp = "10.0.0.9";
        await vm.SaveAsync();

        Assert.Single(sink.Sent);
        Assert.Equal(IpcProtocol.CmdConfigSetApiKey, sink.Sent[0].Name);
    }

    /// <summary>Basarisiz kayittan sonra degisiklikler KAYBOLMAZ, tekrar denenebilir.</summary>
    [Fact]
    public async Task A_failed_save_keeps_the_pending_changes()
    {
        var sink = new FakeSink { Reply = new AckMessage { Ok = false, Message = "yazilamadi" } };
        var vm = Fresh(sink);

        vm.TruenasIp = "10.0.0.9";
        await vm.SaveAsync();
        await vm.SaveAsync();

        Assert.Equal(2, sink.Sent.Count);
        Assert.Equal("10.0.0.9", sink.Sent[1].Args["ip"]);
    }

    [Fact]
    public void An_unreadable_key_is_spelled_out_not_hidden()
    {
        var vm = new SettingsViewModel(new FakeSink(), _ => { });

        var cfg = Baseline();
        cfg.KeyUnreadable = true;
        vm.Apply(cfg);

        Assert.Contains("çözülemedi", vm.KeyStatusText);
    }

    [Fact]
    public void Booleans_are_sent_in_the_invariant_lowercase_form_the_service_parses()
    {
        var vm = Fresh(new FakeSink());
        vm.EnableArduinoModule = false;

        Assert.Equal("false", vm.BuildChanges()["arduinoModule"]);
    }
}
