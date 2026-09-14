using KontroXXL.Core.Ipc;

namespace KontroXXL.Desktop.Services;

/// <summary>
/// ViewModel'lerin komut gondermek icin gordugu tek yuz.
/// </summary>
/// <remarks>
/// <see cref="IpcClient"/> bunu uygular. Ayri bir arayuz olmasinin sebebi testler:
/// ViewModel'ler gercek bir soket, calisan bir servis ya da bir ekran olmadan
/// dogrulanabilmeli. Dogrudan <c>IpcClient</c>'a baglanmak bunlarin ucunu de zorunlu kilardi.
/// </remarks>
public interface ICommandSink
{
    /// <summary>Servisle baglanti su anda ayakta mi.</summary>
    bool IsConnected { get; }

    /// <summary>Komut gonderir. Firlatmaz; basarisizlik <c>Ok=false</c> olarak doner.</summary>
    Task<AckMessage> SendAsync(string name, IDictionary<string, string>? args = null,
                               CancellationToken ct = default);
}
