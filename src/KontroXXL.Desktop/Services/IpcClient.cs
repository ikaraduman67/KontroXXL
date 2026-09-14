using System.Net.Sockets;
using System.Text;
using KontroXXL.Core.Ipc;

namespace KontroXXL.Desktop.Services;

/// <summary>Servise baglanan soket istemcisi. Arayuzun dunyayla TEK temas noktasi.</summary>
/// <remarks>
/// <para>
/// Arayuz seri porta da <c>config.json</c>'a da dokunmaz; her sey buradan gecer.
/// Servis kapaliysa istemci sessizce yeniden dener ve <see cref="Connected"/> false
/// kalir — uygulama acilmaya, son bilinen durumu gostermeye devam eder.
/// </para>
/// <para>
/// Olaylar SOKET gorevinde tetiklenir. Arayuze baglama isi cagiran tarafin isidir
/// (<c>Dispatcher.UIThread.Post</c>); bu sinifin Avalonia'ya hicbir bagimliligi yok,
/// boylece ekransiz test edilebilir.
/// </para>
/// </remarks>
public sealed class IpcClient : ICommandSink, IAsyncDisposable
{
    static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(2);

    readonly string _path;
    readonly SemaphoreSlim _writeGate = new(1, 1);
    readonly CancellationTokenSource _cts = new();

    readonly Dictionary<long, TaskCompletionSource<AckMessage>> _pending = new();
    readonly object _pendingGate = new();

    StreamWriter? _writer;
    long _nextId;
    Task? _loop;

    public IpcClient(string? socketPath = null)
    {
        _path = socketPath ?? DefaultPath();
    }

    /// <summary>Servisin dinledigi soket yolu; <c>XDG_RUNTIME_DIR</c> yoksa bos.</summary>
    public static string DefaultPath()
    {
        string? dir = Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR");
        return string.IsNullOrEmpty(dir) ? "" : Path.Combine(dir, IpcProtocol.SocketName);
    }

    /// <summary>Su an baglimi.</summary>
    public bool IsConnected { get; private set; }

    /// <summary>Yeni bir durum karesi geldi.</summary>
    public event Action<StateMessage>? StateReceived;

    /// <summary>Baglanti durumu degisti (true = bagli).</summary>
    public event Action<bool>? ConnectionChanged;

    /// <summary>Sunucunun kendini tanittigi ilk satir.</summary>
    public event Action<HelloMessage>? HelloReceived;

    public void Start() => _loop ??= Task.Run(() => RunAsync(_cts.Token));

    async Task RunAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try { await ConnectOnceAsync(ct); }
            catch (OperationCanceledException) { break; }
            catch { /* servis kapali ya da soket yok: sessizce yeniden dene */ }

            SetConnected(false);
            FailPending("baglanti koptu.");

            try { await Task.Delay(RetryDelay, ct); }
            catch (OperationCanceledException) { break; }
        }
    }

    async Task ConnectOnceAsync(CancellationToken ct)
    {
        if (_path.Length == 0 || !File.Exists(_path)) throw new IOException("soket yok");

        using var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        await socket.ConnectAsync(new UnixDomainSocketEndPoint(_path), ct);

        using var stream = new NetworkStream(socket, ownsSocket: false);
        using var reader = new StreamReader(stream, new UTF8Encoding(false));
        using var writer = new StreamWriter(stream, new UTF8Encoding(false)) { AutoFlush = false };

        _writer = writer;
        SetConnected(true);

        try
        {
            while (!ct.IsCancellationRequested)
            {
                string? line = await reader.ReadLineAsync(ct);
                if (line is null) break;

                switch (IpcCodec.Decode(line))
                {
                    case StateMessage state: StateReceived?.Invoke(state); break;
                    case HelloMessage hello: HelloReceived?.Invoke(hello); break;
                    case AckMessage ack: CompletePending(ack); break;
                    // Bilinmeyen satir: atla. Yeni bir servis eski bir arayuzu dusurmesin.
                    default: break;
                }
            }
        }
        finally { _writer = null; }
    }

    /// <summary>
    /// Bir komut gonderir ve cevabini bekler. Bagli degilken ya da zaman asiminda
    /// <c>Ok=false</c> bir cevap DONER — istisna firlatmaz, cunku cagiran taraf bir
    /// dugme tiklamasi ve kullaniciya gosterilecek bir metne ihtiyaci var.
    /// </summary>
    public async Task<AckMessage> SendAsync(string name, IDictionary<string, string>? args = null,
                                            CancellationToken ct = default)
    {
        var writer = _writer;
        if (writer is null || !IsConnected)
            return new AckMessage { Ok = false, Message = "Servis çalışmıyor." };

        var cmd = new CommandMessage { Id = Interlocked.Increment(ref _nextId), Name = name };
        if (args is not null) foreach (var (k, v) in args) cmd.Args[k] = v;

        var tcs = new TaskCompletionSource<AckMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_pendingGate) _pending[cmd.Id] = tcs;

        try
        {
            await _writeGate.WaitAsync(ct);
            try
            {
                await writer.WriteAsync(IpcCodec.Encode(cmd).AsMemory(), ct);
                await writer.WriteAsync('\n');
                await writer.FlushAsync(ct);
            }
            finally { _writeGate.Release(); }

            // Servis yanit vermezse dugme sonsuza kadar donuk kalmasin.
            var done = await Task.WhenAny(tcs.Task, Task.Delay(TimeSpan.FromSeconds(15), ct));
            if (done != tcs.Task) return new AckMessage { Ok = false, Message = "Servis yanıt vermedi." };

            return await tcs.Task;
        }
        catch (Exception ex)
        {
            return new AckMessage { Ok = false, Message = "Gönderilemedi: " + ex.Message };
        }
        finally { lock (_pendingGate) _pending.Remove(cmd.Id); }
    }

    void CompletePending(AckMessage ack)
    {
        TaskCompletionSource<AckMessage>? tcs;
        lock (_pendingGate) _pending.TryGetValue(ack.Id, out tcs);
        tcs?.TrySetResult(ack);
    }

    void FailPending(string message)
    {
        List<TaskCompletionSource<AckMessage>> waiting;
        lock (_pendingGate) { waiting = _pending.Values.ToList(); _pending.Clear(); }

        foreach (var tcs in waiting)
            tcs.TrySetResult(new AckMessage { Ok = false, Message = message });
    }

    void SetConnected(bool value)
    {
        if (IsConnected == value) return;
        IsConnected = value;
        ConnectionChanged?.Invoke(value);
    }

    public async ValueTask DisposeAsync()
    {
        try { _cts.Cancel(); } catch { }
        if (_loop is not null) { try { await _loop; } catch { } }
        _cts.Dispose();
    }
}
