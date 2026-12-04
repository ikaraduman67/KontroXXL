using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace KontroXXL.Shared.Tests;

/// <summary>
/// Sahte TrueNAS: gercek bir yerel websocket sunucusu, JSON-RPC 2.0 konusur.
/// Bildirim bicimi middleware'in rpc.py'sindeki ile aynidir (collection_update).
/// </summary>
sealed class FakeTrueNas : IDisposable
{
    public sealed record Call(string Method, JArray Params);

    readonly HttpListener _listener = new();
    readonly ConcurrentBag<WebSocket> _sockets = new();
    readonly SemaphoreSlim _sendLock = new(1, 1);

    public ConcurrentQueue<Call> Calls { get; } = new();
    public int Connections;
    public string ValidKey = "1-testkey";
    public bool PushRealtimeOnSubscribe = true;
    public HashSet<string> MissingMethods { get; } = new();
    public int Port { get; }

    public JArray Alerts = new(
        new JObject { ["id"] = "a1", ["uuid"] = "u1", ["level"] = "CRITICAL", ["formatted"] = "disk", ["dismissed"] = false },
        new JObject { ["id"] = "a2", ["uuid"] = "u2", ["level"] = "INFO", ["formatted"] = "old", ["dismissed"] = true });

    public FakeTrueNas()
    {
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        Port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        _listener.Prefixes.Add($"http://127.0.0.1:{Port}/");
        _listener.Start();
        _ = Task.Run(AcceptLoop);
    }

    public Uri Uri => new($"ws://127.0.0.1:{Port}/api/current");

    public int Count(string method) => Calls.Count(c => c.Method == method);
    public Call Last(string method) => Calls.Last(c => c.Method == method);

    async Task AcceptLoop()
    {
        try
        {
            while (_listener.IsListening)
            {
                var ctx = await _listener.GetContextAsync();
                var ws = (await ctx.AcceptWebSocketAsync(null)).WebSocket;
                Interlocked.Increment(ref Connections);
                _sockets.Add(ws);
                _ = Task.Run(() => Serve(ws));
            }
        }
        catch { /* dinleyici kapandi */ }
    }

    async Task Serve(WebSocket ws)
    {
        var buffer = new byte[64 * 1024];
        try
        {
            while (ws.State == WebSocketState.Open)
            {
                var message = new MemoryStream();
                WebSocketReceiveResult r;
                do
                {
                    r = await ws.ReceiveAsync(new ArraySegment<byte>(buffer), CancellationToken.None);
                    if (r.MessageType == WebSocketMessageType.Close) return;
                    message.Write(buffer, 0, r.Count);
                } while (!r.EndOfMessage);

                var req = JObject.Parse(Encoding.UTF8.GetString(message.ToArray()));
                string method = (string)req["method"];
                var args = (JArray)req["params"] ?? new JArray();
                Calls.Enqueue(new Call(method, args));

                if (MissingMethods.Contains(method))
                {
                    await Send(ws, new JObject
                    {
                        ["jsonrpc"] = "2.0", ["id"] = req["id"],
                        ["error"] = new JObject { ["code"] = -32601, ["message"] = "Method does not exist" },
                    });
                    continue;
                }

                await Send(ws, new JObject { ["jsonrpc"] = "2.0", ["id"] = req["id"], ["result"] = Result(method, args) });

                if (method == "core.subscribe" && PushRealtimeOnSubscribe && ((string)args[0]).StartsWith("reporting.realtime"))
                    await Send(ws, Realtime((string)args[0]));
            }
        }
        catch { /* istemci koptu */ }
    }

    JToken Result(string method, JArray args) => method switch
    {
        "auth.login_with_api_key" => (string)args[0] == ValidKey,
        "core.subscribe" => Guid.NewGuid().ToString(),
        "system.info" => JObject.Parse("{\"loadavg\":[1.5,1,1],\"uptime_seconds\":90061,\"physmem\":34359738368}"),
        "pool.query" => JArray.Parse("[{\"name\":\"tank\",\"size\":1000,\"allocated\":250}]"),
        "alert.list" => Alerts.DeepClone(),
        "service.query" => JArray.Parse("[{\"id\":4,\"service\":\"cifs\",\"state\":\"RUNNING\"}]"),
        "app.query" => JArray.Parse("[{\"name\":\"zeta\",\"state\":\"STOPPED\"},{\"name\":\"alpha\",\"state\":\"RUNNING\"}]"),
        _ => JValue.CreateNull(),
    };

    static JObject Realtime(string collection) => Notification(collection, "added", JObject.Parse(@"{
        ""cpu"": { ""cpu"": { ""usage"": 41.6, ""temp"": 55.2 }, ""cpu0"": { ""usage"": 90, ""temp"": 61.9 }, ""cpu1"": { ""usage"": 1, ""temp"": null } },
        ""memory"": { ""physical_memory_total"": 34359738368, ""physical_memory_available"": 8589934592 },
        ""interfaces"": {
            ""eno1"": { ""link_state"": ""LINK_STATE_UP"", ""received_bytes_rate"": 12500000, ""sent_bytes_rate"": 2500000 },
            ""enp9s0"": { ""link_state"": ""LINK_STATE_DOWN"", ""received_bytes_rate"": 0, ""sent_bytes_rate"": 0 } } }"));

    static JObject Notification(string collection, string msg, JObject fields) => new()
    {
        ["jsonrpc"] = "2.0",
        ["method"] = "collection_update",
        ["params"] = new JObject { ["msg"] = msg, ["collection"] = collection, ["fields"] = fields },
    };

    async Task Send(WebSocket ws, JObject payload)
    {
        var bytes = Encoding.UTF8.GetBytes(payload.ToString(Formatting.None));
        await _sendLock.WaitAsync();
        try { await ws.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, CancellationToken.None); }
        finally { _sendLock.Release(); }
    }

    public async Task PushEvent(string collection)
    {
        foreach (var ws in _sockets.Where(s => s.State == WebSocketState.Open))
            await Send(ws, Notification(collection, "changed", new JObject()));
    }

    public void DropConnections()
    {
        foreach (var ws in _sockets.Where(s => s.State == WebSocketState.Open))
            try { ws.CloseOutputAsync(WebSocketCloseStatus.EndpointUnavailable, "drop", CancellationToken.None).Wait(1000); }
            catch { }
    }

    public void Dispose()
    {
        DropConnections();
        try { _listener.Stop(); _listener.Close(); } catch { }
    }
}
