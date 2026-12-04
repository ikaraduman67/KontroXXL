using System;
using System.Collections.Concurrent;
using System.IO;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace KontroXXL.Shared.Nas
{
    sealed class JsonRpcException : Exception
    {
        public const int MethodNotFound = -32601;
        public int Code { get; }
        public JsonRpcException(int code, string message) : base(message) { Code = code; }
    }

    /// <summary>
    /// Tek bir websocket uzerinde JSON-RPC 2.0: istek/yanit eslestirme ve sunucu bildirimleri.
    /// Yeniden baglanmayi BILMEZ; koptugunda <see cref="IsAlive"/> false olur, sahibi yenisini kurar.
    /// Gonderilen parametreler hicbir yere yazilmaz (kimlik dogrulama anahtari tasiyabilir).
    /// </summary>
    sealed class JsonRpcSocket : IDisposable
    {
        const int MaxMessageBytes = 32 * 1024 * 1024;

        readonly ClientWebSocket _ws = new ClientWebSocket();
        readonly CancellationTokenSource _closed = new CancellationTokenSource();
        readonly SemaphoreSlim _sendLock = new SemaphoreSlim(1, 1);
        readonly ConcurrentDictionary<long, TaskCompletionSource<JToken>> _pending =
            new ConcurrentDictionary<long, TaskCompletionSource<JToken>>();
        readonly Action<string, JObject> _onNotification;

        long _nextId;
        long _received;
        volatile bool _dead;

        JsonRpcSocket(Action<string, JObject> onNotification) { _onNotification = onNotification; }

        public bool IsAlive => !_dead && _ws.State == WebSocketState.Open;

        public static async Task<JsonRpcSocket> ConnectAsync(Uri uri, Action<string, JObject> onNotification, TimeSpan timeout)
        {
            var socket = new JsonRpcSocket(onNotification);
            try
            {
                // F19'un websocket karsiligi: NAS sertifikasi oz imzali. Gevsetme yalnizca bu
                // sokete aittir ve soket yalnizca yapilandirilmis NAS adresine acilir.
                socket._ws.Options.RemoteCertificateValidationCallback = (s, cert, chain, errors) => true;
                socket._ws.Options.KeepAliveInterval = TimeSpan.FromSeconds(30);
                using (var cts = new CancellationTokenSource(timeout))
                    await socket._ws.ConnectAsync(uri, cts.Token).ConfigureAwait(false);
            }
            catch { socket.Dispose(); throw; }

            _ = Task.Run(socket.ReceiveLoop);
            return socket;
        }

        public async Task<JToken> CallAsync(string method, TimeSpan timeout, params object[] args)
        {
            if (!IsAlive) throw new IOException("websocket kapali");

            long id = Interlocked.Increment(ref _nextId);
            var tcs = new TaskCompletionSource<JToken>(TaskCreationOptions.RunContinuationsAsynchronously);
            _pending[id] = tcs;
            long receivedBefore = Interlocked.Read(ref _received);
            try
            {
                var request = new JObject
                {
                    ["jsonrpc"] = "2.0",
                    ["id"] = id,
                    ["method"] = method,
                    ["params"] = JArray.FromObject(args),
                };
                var bytes = Encoding.UTF8.GetBytes(request.ToString(Formatting.None));

                await _sendLock.WaitAsync().ConfigureAwait(false);
                try
                {
                    using (var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5)))
                        await _ws.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, cts.Token)
                            .ConfigureAwait(false);
                }
                finally { _sendLock.Release(); }

                if (!_pending.ContainsKey(id) && !tcs.Task.IsCompleted) throw new IOException("websocket kapandi");

                if (await Task.WhenAny(tcs.Task, Task.Delay(timeout, _closed.Token)).ConfigureAwait(false) != tcs.Task)
                {
                    // Bu sure icinde HIC mesaj gelmediyse hat olu demektir (yari acik TCP).
                    if (Interlocked.Read(ref _received) == receivedBefore) Abort();
                    throw new TimeoutException(method + " zaman asimi");
                }
                return await tcs.Task.ConfigureAwait(false);
            }
            finally { _pending.TryRemove(id, out _); }
        }

        async Task ReceiveLoop()
        {
            var buffer = new byte[16 * 1024];
            try
            {
                while (!_closed.IsCancellationRequested)
                {
                    var message = new MemoryStream();
                    WebSocketReceiveResult result;
                    do
                    {
                        result = await _ws.ReceiveAsync(new ArraySegment<byte>(buffer), _closed.Token).ConfigureAwait(false);
                        if (result.MessageType == WebSocketMessageType.Close) return;
                        message.Write(buffer, 0, result.Count);
                        if (message.Length > MaxMessageBytes) return;
                    } while (!result.EndOfMessage);

                    Interlocked.Increment(ref _received);
                    try { Dispatch(Encoding.UTF8.GetString(message.GetBuffer(), 0, (int)message.Length)); }
                    catch { /* tek bozuk mesaj baglantiyi dusurmesin */ }
                }
            }
            catch { /* kopus: asagida isaretlenir */ }
            finally { Abort(); }
        }

        void Dispatch(string text)
        {
            JObject msg;
            using (var reader = new JsonTextReader(new StringReader(text)) { DateParseHandling = DateParseHandling.None })
                msg = JObject.Load(reader);

            if (msg["method"] != null)
            {
                if (msg["params"] is JObject p) _onNotification((string)msg["method"], p);
                return;
            }

            if (msg["id"]?.Type != JTokenType.Integer) return;
            if (!_pending.TryGetValue((long)msg["id"], out var tcs)) return;

            if (msg["error"] is JObject error)
            {
                string reason = (string)(error["data"] as JObject)?["reason"] ?? (string)error["message"];
                tcs.TrySetException(new JsonRpcException((int?)error["code"] ?? 0, reason));
            }
            else tcs.TrySetResult(msg["result"]);
        }

        void Abort()
        {
            _dead = true;
            try { _closed.Cancel(); } catch { }
            try { _ws.Abort(); } catch { }
            foreach (var pending in _pending.Values) pending.TrySetException(new IOException("websocket kapandi"));
        }

        public void Dispose()
        {
            Abort();
            try { _ws.Dispose(); } catch { }
        }
    }
}
