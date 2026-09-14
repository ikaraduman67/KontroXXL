using KontroXXL.Core.Ipc;
using KontroXXL.Desktop.ViewModels;

namespace KontroXXL.Desktop.Tests;

public class CommandTests
{
    static MainViewModel Build(FakeSink sink, bool confirm = true) =>
        new(sink, _ => Task.FromResult(confirm));

    static StateMessage WithApps() => new()
    {
        Nas = new NasState
        {
            Apps = { new AppItemState { Name = "plex", State = "RUNNING", Running = true } },
        },
    };

    [Fact]
    public async Task Starting_an_app_sends_its_name()
    {
        var sink = new FakeSink();
        var vm = Build(sink);
        vm.Apply(WithApps());

        await vm.Apps.StartCommand.ExecuteAsync(vm.Apps.Apps[0]);

        var (name, args) = Assert.Single(sink.Sent);
        Assert.Equal(IpcProtocol.CmdAppStart, name);
        Assert.Equal("plex", args[IpcProtocol.ArgName]);
    }

    [Fact]
    public async Task Stopping_and_restarting_use_their_own_commands()
    {
        var sink = new FakeSink();
        var vm = Build(sink);
        vm.Apply(WithApps());

        await vm.Apps.StopCommand.ExecuteAsync(vm.Apps.Apps[0]);
        await vm.Apps.RestartCommand.ExecuteAsync(vm.Apps.Apps[0]);

        Assert.Equal(IpcProtocol.CmdAppStop, sink.Sent[0].Name);
        Assert.Equal(IpcProtocol.CmdAppRestart, sink.Sent[1].Name);
    }

    [Fact]
    public async Task An_app_row_without_a_name_sends_nothing()
    {
        var sink = new FakeSink();
        var vm = Build(sink);

        await vm.Apps.StartCommand.ExecuteAsync(null);
        await vm.Apps.StartCommand.ExecuteAsync(new AppRow { Name = "" });

        Assert.Empty(sink.Sent);
    }

    [Fact]
    public async Task The_acknowledgement_text_reaches_the_status_line()
    {
        var sink = new FakeSink { Reply = new AckMessage { Ok = true, Message = "plex: START gonderildi." } };
        var vm = Build(sink);
        vm.Apply(WithApps());

        await vm.Apps.StartCommand.ExecuteAsync(vm.Apps.Apps[0]);

        Assert.Equal("plex: START gonderildi.", vm.LastMessage);
    }

    [Fact]
    public async Task Lcd_on_and_off_are_distinct_commands()
    {
        var sink = new FakeSink();
        var vm = Build(sink);

        await vm.Quick.LcdOnCommand.ExecuteAsync(null);
        await vm.Quick.LcdOffCommand.ExecuteAsync(null);

        Assert.Equal(IpcProtocol.CmdLcdOn, sink.Sent[0].Name);
        Assert.Equal(IpcProtocol.CmdLcdOff, sink.Sent[1].Name);
    }

    [Fact]
    public async Task Nas_power_carries_the_action_and_needs_confirmation()
    {
        var sink = new FakeSink();
        var vm = Build(sink);

        await vm.Quick.NasRebootCommand.ExecuteAsync(null);
        await vm.Quick.NasShutdownCommand.ExecuteAsync(null);

        Assert.Equal(2, sink.Sent.Count);
        Assert.Equal(IpcProtocol.CmdNasPower, sink.Sent[0].Name);
        Assert.Equal("REBOOT", sink.Sent[0].Args[IpcProtocol.ArgAction]);
        Assert.Equal("SHUTDOWN", sink.Sent[1].Args[IpcProtocol.ArgAction]);
    }

    /// <summary>Onay verilmezse yikici komut GONDERILMEZ.</summary>
    [Fact]
    public async Task A_refused_confirmation_sends_nothing()
    {
        var sink = new FakeSink();
        var vm = Build(sink, confirm: false);

        await vm.Quick.NasRebootCommand.ExecuteAsync(null);
        await vm.Quick.NasShutdownCommand.ExecuteAsync(null);

        Assert.Empty(sink.Sent);
    }

    /// <summary>
    /// Onay fonksiyonu hic verilmediyse varsayilan HAYIR'dir: bir yapilandirma
    /// hatasi, NAS'i sessizce kapatan bir dugmeye donusmemeli.
    /// </summary>
    [Fact]
    public async Task Without_a_confirmation_hook_destructive_commands_are_refused()
    {
        var sink = new FakeSink();
        var vm = new MainViewModel(sink);

        await vm.Quick.NasShutdownCommand.ExecuteAsync(null);

        Assert.Empty(sink.Sent);
    }
}
