using KontroXXL.Core.Ipc;
using KontroXXL.Desktop.Services;

namespace KontroXXL.Desktop.Tests;

/// <summary>Gonderilen komutlari kaydeden sahte servis ucu.</summary>
public sealed class FakeSink : ICommandSink
{
    public bool IsConnected { get; set; } = true;

    /// <summary>Sunucunun verecegi cevap. Testler hata yolunu da surer.</summary>
    public AckMessage Reply { get; set; } = new() { Ok = true, Message = "tamam" };

    public List<(string Name, Dictionary<string, string> Args)> Sent { get; } = new();

    public Task<AckMessage> SendAsync(string name, IDictionary<string, string>? args = null,
                                      CancellationToken ct = default)
    {
        Sent.Add((name, args is null
            ? new Dictionary<string, string>()
            : new Dictionary<string, string>(args)));

        return Task.FromResult(Reply);
    }
}
