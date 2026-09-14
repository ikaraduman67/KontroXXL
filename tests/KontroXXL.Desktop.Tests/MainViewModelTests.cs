using KontroXXL.Core.Ipc;
using KontroXXL.Desktop.ViewModels;

namespace KontroXXL.Desktop.Tests;

public class MainViewModelTests
{
    static StateMessage Frame() => new()
    {
        Timestamp = 1_700_000_000,
        Pc = new PcState { Cpu = 31, Ram = 62, Ghz = 4.2, NetMbps = 18.5, Gpu = 9, GpuTemp = 41, GpuFan = 55 },
        Nas = new NasState
        {
            Online = true, KeyUsable = true, Enabled = true,
            Cpu = 7, Temp = 49, Load = 1.25, Rx = 2.5, Tx = 0.5,
            AlertCount = 1, Uptime = "4d 20h 52m", Memory = "24,3/31,2GB",
            Pools = { new PoolState { Name = "NasServer", UsedPercent = 75 } },
            Apps = { new AppItemState { Name = "plex", State = "RUNNING", Running = true },
                     new AppItemState { Name = "jellyfin", State = "STOPPED", Running = false } },
            Alerts = { new AlertItemState { Id = "a1", Level = "CRITICAL", Text = "Havuz doldu" } },
            Services = { new ServiceItemState { Name = "smb", Running = true } },
        },
        Lcd = new LcdState { Connected = true, Backlight = true, Port = "/dev/ttyUSB0",
                             Line0 = "CPU:31%    4.20G", Line1 = "RAM:62%    12:05" },
        Config = new ConfigState { TruenasIp = "192.168.50.163", HasKey = true, Baud = 115200 },
    };

    [Fact]
    public void A_state_frame_lands_in_every_sub_view_model()
    {
        var vm = new MainViewModel(new FakeSink());
        vm.Apply(Frame());

        Assert.True(vm.HasState);
        Assert.Equal(1_700_000_000, vm.LastStateAt);

        Assert.Equal(31, vm.Pc.Cpu);
        Assert.Equal(62, vm.Pc.Ram);
        Assert.Equal("4,20 GHz".Replace(',', '.'), vm.Pc.GhzText.Replace(',', '.'));

        Assert.True(vm.Nas.Online);
        Assert.Equal(49, vm.Nas.Temp);
        Assert.Equal("4d 20h 52m", vm.Nas.Uptime);
        Assert.Single(vm.Nas.Pools);
        Assert.Equal("NasServer", vm.Nas.Pools[0].Name);
        Assert.Single(vm.Nas.Alerts);
        Assert.True(vm.Nas.HasAlerts);
        Assert.Single(vm.Nas.Services);

        Assert.Equal(2, vm.Apps.Apps.Count);
        Assert.Equal("plex", vm.Apps.Apps[0].Name);
        Assert.False(vm.Apps.Apps[1].Running);

        Assert.Equal("CPU:31%    4.20G", vm.Quick.LcdLine0);
        Assert.True(vm.Quick.LcdConnected);

        Assert.Equal("192.168.50.163", vm.Settings.TruenasIp);
        Assert.True(vm.Settings.HasKey);
    }

    [Fact]
    public void Lists_shrink_as_well_as_grow()
    {
        var vm = new MainViewModel(new FakeSink());
        vm.Apply(Frame());
        Assert.Equal(2, vm.Apps.Apps.Count);

        var fewer = Frame();
        fewer.Nas.Apps.RemoveAt(1);
        fewer.Nas.Pools.Clear();
        fewer.Nas.Alerts.Clear();
        vm.Apply(fewer);

        Assert.Single(vm.Apps.Apps);
        Assert.Empty(vm.Nas.Pools);
        Assert.False(vm.Nas.HasAlerts);
    }

    /// <summary>Bos bir kare arayuzu dusurmemeli: servis daha hicbir sey okumamis olabilir.</summary>
    [Fact]
    public void An_empty_frame_is_harmless()
    {
        var vm = new MainViewModel(new FakeSink());
        vm.Apply(new StateMessage());

        Assert.True(vm.HasState);
        Assert.Equal(0, vm.Pc.Cpu);
        Assert.Empty(vm.Nas.Pools);
        Assert.Equal("", vm.Quick.LcdLine0);
    }

    [Fact]
    public void A_null_frame_is_ignored()
    {
        var vm = new MainViewModel(new FakeSink());
        vm.Apply(null);
        Assert.False(vm.HasState);
    }

    [Fact]
    public void Connection_state_drives_the_banner_and_the_buttons()
    {
        var vm = new MainViewModel(new FakeSink());

        vm.SetConnected(true);
        Assert.True(vm.CanCommand);
        Assert.Contains("bağlı", vm.ConnectionText);

        vm.SetConnected(false);
        Assert.False(vm.CanCommand);
        Assert.Contains("çalışmıyor", vm.ConnectionText);
        Assert.Contains("bağlantı yok", vm.LastMessage, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Navigation_exposes_exactly_one_visible_page()
    {
        var vm = new MainViewModel(new FakeSink());
        Assert.True(vm.IsPcPage);

        vm.ShowSettingsCommand.Execute(null);

        Assert.True(vm.IsSettingsPage);
        Assert.False(vm.IsPcPage);
        Assert.False(vm.IsNasPage);
        Assert.False(vm.IsAppsPage);
        Assert.False(vm.IsQuickPage);
    }

    [Fact]
    public void The_service_version_comes_from_hello()
    {
        var vm = new MainViewModel(new FakeSink());
        vm.SetHello(new HelloMessage { Service = "2.2.2" });
        Assert.Equal("2.2.2", vm.ServiceVersion);
    }

    /// <summary>
    /// NAS ag metni WinForms surumunun kuralini korur: cok dusuk hizda KB/s, yoksa Mbps.
    /// </summary>
    [Fact]
    public void Nas_network_text_switches_unit_below_a_tenth_of_a_megabit()
    {
        var vm = new MainViewModel(new FakeSink());

        var quiet = Frame();
        quiet.Nas.Rx = 0.01; quiet.Nas.Tx = 0.02;
        vm.Apply(quiet);
        Assert.Contains("KB/s", vm.Nas.NetText);

        vm.Apply(Frame());
        Assert.Contains("Mbps", vm.Nas.NetText);
    }

    [Theory]
    [InlineData(false, true, true, "kapalı")]
    [InlineData(true, false, true, "anahtar")]
    [InlineData(true, true, false, "yok")]
    public void Nas_status_text_names_the_actual_reason(
        bool moduleEnabled, bool keyUsable, bool online, string expected)
    {
        var vm = new MainViewModel(new FakeSink());

        var frame = Frame();
        frame.Nas.Enabled = moduleEnabled;
        frame.Nas.KeyUsable = keyUsable;
        frame.Nas.Online = online;
        vm.Apply(frame);

        Assert.Contains(expected, vm.Nas.StatusText, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Gecmis grafikleri her karede bir ornek biriktirir.</summary>
    [Fact]
    public void History_collects_one_sample_per_frame()
    {
        var vm = new MainViewModel(new FakeSink());
        vm.Apply(Frame());
        vm.Apply(Frame());
        vm.Apply(Frame());

        Assert.Equal(3, vm.Pc.CpuHistory.Values.Count);
        Assert.Equal(31, vm.Pc.CpuHistory.Latest);
    }

    [Fact]
    public void History_never_grows_past_its_capacity()
    {
        var series = new HistorySeries(4);
        for (int i = 1; i <= 10; i++) series.Add(i);

        Assert.Equal(4, series.Values.Count);
        Assert.Equal(new double[] { 7, 8, 9, 10 }, series.Values);
        Assert.Equal(10, series.Latest);
    }
}
