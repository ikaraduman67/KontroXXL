using System.Net.Sockets;
using System.Text;
using KontroXXL.Core.Ipc;
using KontroXXL.Core.Logging;
using KontroXXL.Linux.Ipc;
using Microsoft.Extensions.Hosting;

namespace KontroXXL.Linux.Services;

/// <summary>
/// Masaustu arayuzunun baglandigi yerel soket sunucusu.
/// </summary>
/// <remarks>
/// <para>
/// <b>Neden soket, ortak dosya degil:</b> iki surec ayni seri portu acamaz ve ayni
/// <c>config.json</c>'a yazamaz. Arayuz porta hic dokunmaz, dunyayi buradan ogrenir.
/// Ag soketi degil AF_UNIX: veri makineyi terk etmez ve <c>$XDG_RUNTIME_DIR</c> zaten
/// yalnizca kullaniciya acik (0700). Yine de soket dosyasi ayrica 0600 yapiliyor.
/// </para>
/// <para>
/// <b>Yalitim:</b> her istemci kendi gorevinde. Bir istemcinin bozuk satiri, yavasligi
/// ya da aniden kopmasi ne digerlerini ne de servisi etkiler — LCD dongusu bu servisten
/// tamamen bagimsiz calisir. Arayuz hic acilmasa da servis L1'deki gibi calisir.
/// </para>
/// </remarks>
public sealed class IpcServerService : BackgroundService
{
    /// <summary>Durum yayin araligi. Ekran icin 1 sn yeterli; seri dongu 200 ms'de kalir.</summary>
    static readonly TimeSpan Broadcast = TimeSpan.FromSeconds(1);

    readonly StateProjector _projector;
    readonly CommandHandler _commands;
    readonly ILog _log;

    string _path = "";

    public IpcServerService(StateProjector projector, CommandHandler commands, ILog log)
    {
        _projector = projector;
        _commands = commands;
        _log = log;
    }

    /// <summary>Soketin tam yolu; <c>XDG_RUNTIME_DIR</c> yoksa bos.</summary>
    public static string ResolvePath()
    {
        string? dir = Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR");
        return string.IsNullOrEmpty(dir) || !Path.IsPathRooted(dir)
            ? ""
            : Path.Combine(dir, IpcProtocol.SocketName);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _path = ResolvePath();
        if (_path.Length == 0)
        {
            _log.Info("XDG_RUNTIME_DIR yok; IPC soketi ACILMADI (masaustu arayuzu baglanamaz).");
            return;
        }

        Socket listener;
        try
        {
            // Bayat soket dosyasi: onceki surec cokmusse dosya durur ve Bind "adres
            // kullanimda" ile duser. Silmek guvenli, cunku dinleyen kimse yok —
            // ayni anda iki servis calismasi zaten systemd tarafindan engelleniyor.
            if (File.Exists(_path)) File.Delete(_path);

            listener = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            listener.Bind(new UnixDomainSocketEndPoint(_path));
            listener.Listen(8);

            // 0600: XDG_RUNTIME_DIR zaten 0700 ama savunmayi tek katmana birakmayalim.
            if (OperatingSystem.IsLinux())
                File.SetUnixFileMode(_path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            _log.Info("IPC soketi dinleniyor: " + _path);
        }
        catch (Exception ex)
        {
            _log.Error("IPC soketi acilamadi: " + _path, ex);
            return;
        }

        using (listener)
        {
            try
            {
                while (!stoppingToken.IsCancellationRequested)
                {
                    Socket client = await listener.AcceptAsync(stoppingToken);
                    _ = ServeAsync(client, stoppingToken);
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) { _log.Error("IPC kabul dongusu durdu", ex); }
        }

        try { if (File.Exists(_path)) File.Delete(_path); } catch { }
        _log.Info("IPC soketi kapatildi.");
    }

    async Task ServeAsync(Socket client, CancellationToken stoppingToken)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
        var ct = cts.Token;

        _log.Info("IPC: arayuz baglandi.");

        try
        {
            using var stream = new NetworkStream(client, ownsSocket: true);
            using var writer = new StreamWriter(stream, new UTF8Encoding(false)) { AutoFlush = false };
            using var reader = new StreamReader(stream, new UTF8Encoding(false));

            var gate = new SemaphoreSlim(1, 1);

            await SendAsync(writer, gate,
                new HelloMessage { Service = StateProjector.ServiceVersion }, ct);
            await SendAsync(writer, gate, _projector.Build(), ct);

            // Iki yon es zamanli: okuma komutlari bekler, yayin durumu iter. Yazma
            // ucu tek bir semaforla korunuyor, yoksa iki satir birbirine karisirdi.
            var pump = BroadcastAsync(writer, gate, ct);

            while (!ct.IsCancellationRequested)
            {
                string? line = await reader.ReadLineAsync(ct);
                if (line is null) break;                       // istemci kapatti

                if (!IpcCodec.FitsLineLimit(line))
                {
                    _log.Error("IPC: satir siniri asildi, baglanti kapatiliyor.");
                    break;
                }

                if (IpcCodec.Decode(line) is not CommandMessage cmd)
                {
                    _log.Debug("IPC: cozulemeyen satir atlandi.");
                    continue;                                   // cokme yok, kapatma yok
                }

                var ack = await _commands.HandleAsync(cmd);
                await SendAsync(writer, gate, ack, ct);

                // Komut sonrasi durum degismis olabilir; beklemeden yeni bir kare it.
                await SendAsync(writer, gate, _projector.Build(), ct);
            }

            cts.Cancel();
            try { await pump; } catch { }
        }
        catch (OperationCanceledException) { }
        catch (IOException) { }                                 // istemci aniden gitti
        catch (SocketException) { }
        catch (Exception ex) { _log.Error("IPC istemci hatasi", ex); }
        finally
        {
            try { client.Dispose(); } catch { }
            _log.Info("IPC: arayuz ayrildi.");
        }
    }

    async Task BroadcastAsync(StreamWriter writer, SemaphoreSlim gate, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try { await Task.Delay(Broadcast, ct); }
            catch (OperationCanceledException) { return; }

            await SendAsync(writer, gate, _projector.Build(), ct);
        }
    }

    static async Task SendAsync(StreamWriter writer, SemaphoreSlim gate,
                                IpcMessage message, CancellationToken ct)
    {
        string line = IpcCodec.Encode(message);
        if (line.Length == 0) return;

        await gate.WaitAsync(ct);
        try
        {
            await writer.WriteAsync(line.AsMemory(), ct);
            await writer.WriteAsync('\n');
            await writer.FlushAsync(ct);
        }
        finally { gate.Release(); }
    }
}
