using KontroXXL.Core.Ipc;
using KontroXXL.Desktop.Services;
using KontroXXL.Desktop.ViewModels;

namespace KontroXXL.Desktop.Tests;

/// <summary>
/// Servis kapaliyken arayuz cokmemeli, yalanci bir "tamam" da gostermemeli.
/// </summary>
public class OfflineTests
{
    /// <summary>Gercek <see cref="IpcClient"/> gibi davranir: bagli degilken reddeder.</summary>
    sealed class DisconnectedSink : ICommandSink
    {
        public bool IsConnected => false;
        public int Calls;

        public Task<AckMessage> SendAsync(string name, IDictionary<string, string>? args = null,
                                          CancellationToken ct = default)
        {
            Calls++;
            return Task.FromResult(new AckMessage { Ok = false, Message = "Servis çalışmıyor." });
        }
    }

    [Fact]
    public void The_banner_says_how_to_start_the_service()
    {
        var vm = new MainViewModel(new DisconnectedSink());
        vm.SetConnected(false);

        Assert.False(vm.CanCommand);
        Assert.Contains("systemctl --user start kontroxxl", vm.ConnectionText);
    }

    [Fact]
    public async Task A_command_sent_while_offline_reports_the_failure()
    {
        var sink = new DisconnectedSink();
        var vm = new MainViewModel(sink, _ => Task.FromResult(true));

        await vm.Quick.LcdOnCommand.ExecuteAsync(null);

        Assert.Equal("Servis çalışmıyor.", vm.LastMessage);
    }

    /// <summary>Ayarlar bagli degilken hic gondermez: yaziciysi olmayan bir yazma.</summary>
    [Fact]
    public async Task Saving_settings_while_offline_sends_nothing()
    {
        var sink = new DisconnectedSink();
        var vm = new MainViewModel(sink);
        vm.Settings.TruenasIp = "10.0.0.1";

        await vm.Settings.SaveAsync();

        Assert.Equal(0, sink.Calls);
        Assert.Contains("Servis çalışmıyor", vm.LastMessage);
    }

    /// <summary>Bagli degilken de son bilinen durum ekranda kalir.</summary>
    [Fact]
    public void The_last_known_state_survives_a_disconnect()
    {
        var vm = new MainViewModel(new DisconnectedSink());
        vm.Apply(new StateMessage { Pc = new PcState { Cpu = 44 } });
        vm.SetConnected(false);

        Assert.True(vm.HasState);
        Assert.Equal(44, vm.Pc.Cpu);
    }
}
