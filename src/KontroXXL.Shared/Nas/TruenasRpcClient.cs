using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using KontroXXL.Core.Logging;
using Newtonsoft.Json.Linq;

namespace KontroXXL.Shared.Nas
{
    public sealed class TruenasRpcOptions
    {
        /// <summary>Yalnizca TLS: TrueNAS, sifresiz hatta kullanilan API anahtarini IPTAL eder.</summary>
        public Func<string, Uri> Endpoint { get; set; } = host => new Uri($"wss://{host}/api/current");
        public Func<DateTime> Clock { get; set; } = () => DateTime.UtcNow;
        public TimeSpan CallTimeout { get; set; } = TimeSpan.FromSeconds(5);
        public TimeSpan FirstSampleTimeout { get; set; } = TimeSpan.FromSeconds(7);
        public int RealtimeIntervalSeconds { get; set; } = 5;
    }

    /// <summary>
    /// TrueNAS JSON-RPC 2.0 istemcisi (<c>/api/current</c>): tek kalici baglanti, ustel
    /// beklemeyle yeniden baglanma.
    /// </summary>
    /// <remarks>
    /// <see cref="PollAsync"/> cagiran tarafin eski periyoduyla cagrilmaya devam eder ama
    /// cogunlukla HIC istek atmaz: CPU/sicaklik/bellek/ag <c>reporting.realtime</c>
    /// aboneliginden gelir; alarm, servis ve havuz listeleri onbellektedir ve yalnizca
    /// degisiklik olayi gelince ya da suresi dolunca yeniden sorulur.
    /// Sozlesme REST istemcisiyle ayni: hicbir metot firlatmaz.
    /// </remarks>
    public sealed class TruenasRpcClient : ITruenasClient
    {
        static readonly TimeSpan InfoTtl = TimeSpan.FromSeconds(60);
        static readonly TimeSpan PoolTtl = TimeSpan.FromSeconds(60);
        static readonly TimeSpan SubscribedTtl = TimeSpan.FromSeconds(300);
        static readonly TimeSpan UnsubscribedTtl = TimeSpan.FromSeconds(30);
        static readonly TimeSpan RejectedKeyDelay = TimeSpan.FromMinutes(5);
        static readonly TimeSpan JobTimeout = TimeSpan.FromMinutes(3);
        static readonly TimeSpan ActionWait = TimeSpan.FromSeconds(2);
        static readonly string[] PreferredInterfaces = { "enp3s0", "en7x", "eno1", "eth0" };
        static readonly string[] VirtualPrefixes = { "lo", "br-", "veth", "docker", "vnet", "virbr", "kube", "tun", "tap" };

        /// <summary>Onbellekteki tek bir liste/nesne.</summary>
        sealed class Cached
        {
            public JToken Value;
            public DateTime FetchedAt;
            public int Changes;          // olay sayaci (Interlocked)
            public int SeenChanges;
            public volatile bool Subscribed;
        }

        /// <summary>Bir baglantiya ait her sey; yeniden baglaninca topluca sifirlanir.</summary>
        sealed class Session : IDisposable
        {
            public JsonRpcSocket Socket;
            public string Host;
            public int KeyGeneration;
            public bool BlockingJobs;
            public readonly Cached Info = new Cached();
            public readonly Cached Pools = new Cached();
            public readonly Cached Alerts = new Cached();
            public readonly Cached Services = new Cached();
            public volatile JObject Sample;
            public long LastSampleTicks;
            public bool WaitedForSample;
            public readonly TaskCompletionSource<bool> FirstSample =
                new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            public void Dispose() => Socket?.Dispose();
        }

        readonly Func<string> _ip;
        readonly ILog _log;
        readonly TruenasRpcOptions _options;
        readonly SemaphoreSlim _connectLock = new SemaphoreSlim(1, 1);

        volatile string _key;
        volatile Session _session;
        int _keyGeneration;
        int _failures;
        bool _keyRejected;
        DateTime _retryAt;
        string _cachedInterface;
        volatile bool _disposed;

        public TruenasRpcClient(Func<string> ip, ILog log, TruenasRpcOptions options = null)
        {
            _ip = ip ?? (() => "");
            _log = log ?? NullLog.Instance;
            _options = options ?? new TruenasRpcOptions();
        }

        public bool HasKey => _key != null;

        public void SetApiKey(string usableKey)
        {
            string key = string.IsNullOrEmpty(usableKey) ? null : usableKey;
            if (key == _key) return;

            _key = key;
            Interlocked.Increment(ref _keyGeneration);
            _failures = 0;
            _keyRejected = false;
            _retryAt = default;
            _session?.Dispose();
        }

        /// <summary>1, 2, 4 ... saniye; en cok 60.</summary>
        public static TimeSpan BackoffDelay(int failures) =>
            TimeSpan.FromSeconds(Math.Min(60, 1 << Math.Max(0, Math.Min(failures - 1, 6))));

        TimeSpan SampleStaleAfter => TimeSpan.FromSeconds(Math.Max(20, _options.RealtimeIntervalSeconds * 4));

        // --- Baglanti ------------------------------------------------------

        /// <param name="userCommand">Kullanici bir dugmeye basti: ag hatasi beklemesi atlanir.</param>
        async Task<Session> GetSessionAsync(bool userCommand)
        {
            if (_disposed || _key == null) return null;

            await _connectLock.WaitAsync().ConfigureAwait(false);
            try
            {
                string key = _key, host = _ip();
                int generation = _keyGeneration;
                if (_disposed || key == null || string.IsNullOrEmpty(host)) return null;

                var current = _session;
                if (current != null)
                {
                    if (current.Socket.IsAlive && current.Host == host && current.KeyGeneration == generation)
                        return current;
                    current.Dispose();
                    _session = null;
                }

                var now = _options.Clock();
                if (now < _retryAt && (_keyRejected || !userCommand)) return null;

                var session = new Session { Host = host, KeyGeneration = generation };
                try
                {
                    session.Socket = await JsonRpcSocket.ConnectAsync(
                        _options.Endpoint(host), (m, p) => OnNotification(session, m, p), _options.CallTimeout)
                        .ConfigureAwait(false);

                    if (!await LoginAsync(session, key).ConfigureAwait(false))
                    {
                        session.Dispose();
                        _keyRejected = true;
                        _retryAt = now + RejectedKeyDelay;
                        _log.Info("TrueNAS API anahtari reddedildi; 5 dakika yeniden denenmeyecek.");
                        return null;
                    }

                    await SetUpAsync(session).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    session.Dispose();
                    _retryAt = now + BackoffDelay(++_failures);
                    _log.Info($"TrueNAS websocket baglantisi kurulamadi ({_failures}. deneme): {ex.Message}");
                    return null;
                }

                _failures = 0;
                _keyRejected = false;
                _retryAt = default;
                _session = session;
                _log.Info("TrueNAS websocket baglantisi kuruldu.");
                return session;
            }
            finally { _connectLock.Release(); }
        }

        async Task<bool> LoginAsync(Session session, string key)
        {
            try
            {
                var result = await session.Socket.CallAsync("auth.login_with_api_key", _options.CallTimeout, key)
                    .ConfigureAwait(false);
                return result != null && result.Type == JTokenType.Boolean && (bool)result;
            }
            catch (JsonRpcException ex)
            {
                // Sunucunun hata metni LOGLANMAZ: dogrulama hatalari gonderilen degeri yansitabilir.
                throw new InvalidOperationException($"kimlik dogrulama hatasi (kod {ex.Code})");
            }
        }

        async Task SetUpAsync(Session session)
        {
            // Job metotlari (app.stop vb.) varsayilanda hemen job numarasi doner; sirali
            // yeniden baslatma icin bitisini bekleyebilmemiz gerekiyor.
            try
            {
                await session.Socket.CallAsync("core.set_options", _options.CallTimeout, new JObject { ["legacy_jobs"] = false })
                    .ConfigureAwait(false);
                session.BlockingJobs = true;
            }
            catch (JsonRpcException ex) { _log.Debug("core.set_options kullanilamadi: " + ex.Message); }

            await SubscribeAsync(session, $"reporting.realtime:{{\"interval\":{Math.Max(2, _options.RealtimeIntervalSeconds)}}}")
                .ConfigureAwait(false);
            Interlocked.Exchange(ref session.LastSampleTicks, _options.Clock().Ticks);

            session.Alerts.Subscribed = await SubscribeAsync(session, "alert.list").ConfigureAwait(false);
            session.Services.Subscribed = await SubscribeAsync(session, "service.query").ConfigureAwait(false);
            session.Pools.Subscribed = await SubscribeAsync(session, "pool.query").ConfigureAwait(false);
        }

        async Task<bool> SubscribeAsync(Session session, string name)
        {
            try
            {
                await session.Socket.CallAsync("core.subscribe", _options.CallTimeout, name).ConfigureAwait(false);
                return true;
            }
            catch (JsonRpcException ex)
            {
                _log.Info($"TrueNAS aboneligi reddedildi ({name}): {ex.Message}");
                return false;
            }
        }

        void OnNotification(Session session, string method, JObject args)
        {
            string collection = (string)args["collection"] ?? "";

            if (method == "notify_unsubscribed")
            {
                _log.Info("TrueNAS aboneligi sonlandirdi: " + collection);
                if (collection == "alert.list") session.Alerts.Subscribed = false;
                else if (collection == "service.query") session.Services.Subscribed = false;
                else if (collection == "pool.query") session.Pools.Subscribed = false;
                return;
            }
            if (method != "collection_update") return;

            if (collection.StartsWith("reporting.realtime", StringComparison.Ordinal))
            {
                Interlocked.Exchange(ref session.LastSampleTicks, _options.Clock().Ticks);
                if (args["fields"] is JObject fields && fields["cpu"] != null)
                {
                    session.Sample = fields;
                    session.FirstSample.TrySetResult(true);
                }
            }
            else if (collection == "alert.list") Interlocked.Increment(ref session.Alerts.Changes);
            else if (collection == "service.query") Interlocked.Increment(ref session.Services.Changes);
            else if (collection == "pool.query") Interlocked.Increment(ref session.Pools.Changes);
        }

        // --- Okuma ---------------------------------------------------------

        public async Task<TruenasSnapshot> PollAsync()
        {
            try
            {
                var session = await GetSessionAsync(false).ConfigureAwait(false);
                if (session == null) return null;

                // Ornek akisi sustuysa baglanti (ya da abonelik) olmustur: yeniden kur.
                var silence = _options.Clock().Ticks - Interlocked.Read(ref session.LastSampleTicks);
                if (session.Sample != null && silence > SampleStaleAfter.Ticks)
                {
                    _log.Info("reporting.realtime sustu; yeniden baglaniliyor.");
                    session.Dispose();
                    session = await GetSessionAsync(false).ConfigureAwait(false);
                    if (session == null) return null;
                }

                if (session.Sample == null && !session.WaitedForSample)
                {
                    session.WaitedForSample = true;
                    await Task.WhenAny(session.FirstSample.Task, Task.Delay(_options.FirstSampleTimeout)).ConfigureAwait(false);
                }

                var info = await ReadAsync(session, session.Info, InfoTtl, "system.info").ConfigureAwait(false) as JObject;
                if (info == null) return null;

                var pools = await ReadAsync(session, session.Pools, PoolTtl, "pool.query").ConfigureAwait(false) as JArray;
                var alerts = await ReadAsync(session, session.Alerts,
                    session.Alerts.Subscribed ? SubscribedTtl : UnsubscribedTtl, "alert.list").ConfigureAwait(false) as JArray;
                var services = await ReadAsync(session, session.Services,
                    session.Services.Subscribed ? SubscribedTtl : UnsubscribedTtl, "service.query").ConfigureAwait(false) as JArray;

                if (!session.Socket.IsAlive) return null;
                return BuildSnapshot(session, info, pools, alerts, services);
            }
            catch (Exception ex)
            {
                _log.Info("GetTruenasData error: " + ex.Message);
                return null;
            }
        }

        /// <summary>Taze degilse sorar; basarisizlikta eldeki deger (yoksa null) kalir.</summary>
        async Task<JToken> ReadAsync(Session session, Cached cache, TimeSpan ttl, string method)
        {
            int changes = Volatile.Read(ref cache.Changes);
            var now = _options.Clock();
            if (cache.Value != null && changes == cache.SeenChanges && now - cache.FetchedAt < ttl) return cache.Value;

            try
            {
                cache.Value = await session.Socket.CallAsync(method, _options.CallTimeout).ConfigureAwait(false);
                cache.FetchedAt = now;
                cache.SeenChanges = changes;
            }
            catch (Exception ex) { _log.Debug($"{method} okunamadi: {ex.Message}"); }
            return cache.Value;
        }

        TruenasSnapshot BuildSnapshot(Session session, JObject info, JArray pools, JArray alerts, JArray services)
        {
            var snap = new TruenasSnapshot { Load = (double?)info["loadavg"]?[0] ?? 0.0 };

            if (info["uptime_seconds"] != null)
            {
                // Onbellekteki deger, okundugundan beri gecen sureyle ilerletilir.
                var t = TimeSpan.FromSeconds((long)(double)info["uptime_seconds"]) + (_options.Clock() - session.Info.FetchedAt);
                snap.Uptime = t.Days > 0 ? $"{t.Days}d {t.Hours}h {t.Minutes}m" : $"{t.Hours}h {t.Minutes}m {t.Seconds}s";
            }

            var sample = session.Sample;

            var cpu = sample?["cpu"] as JObject;
            if (cpu != null)
            {
                snap.Cpu = (int)Math.Round((double?)(cpu["cpu"] as JObject)?["usage"] ?? 0);
                var temps = cpu.Properties()
                    .Select(p => (p.Value as JObject)?["temp"])
                    .Where(x => x != null && x.Type != JTokenType.Null)
                    .Select(x => (double)x).ToList();
                if (temps.Count > 0) snap.Temp = (int)temps.Max();
            }

            var memory = sample?["memory"] as JObject;
            double total = (double?)memory?["physical_memory_total"] ?? (double?)info["physmem"] ?? 0;
            if (memory != null && total > 0)
            {
                const double gb = 1024.0 * 1024 * 1024;
                double free = (double?)memory?["physical_memory_available"] ?? 0;
                snap.Memory = $"{(total - free) / gb:0.0}/{total / gb:0.0}GB";
            }

            var net = PickInterface(sample?["interfaces"] as JObject);
            if (net != null)
            {
                // Bayt/sn -> Mbps (REST yolundaki kbit/s / 1000 ile ayni birim).
                snap.Rx = ((double?)net["received_bytes_rate"] ?? 0) * 8 / 1e6;
                snap.Tx = ((double?)net["sent_bytes_rate"] ?? 0) * 8 / 1e6;
            }

            if (pools != null) snap.Pools = WithUsage(pools);
            if (alerts != null)
            {
                snap.Alerts = new JArray(alerts.Where(a => !((bool?)a["dismissed"] ?? true)));
                snap.AlertCount = snap.Alerts.Count;
            }
            if (services != null) snap.Services = (JArray)services.DeepClone();
            return snap;
        }

        /// <summary>REST yolundaki oncelik sirasi; hicbiri yoksa en yogun fiziksel arayuz.</summary>
        JObject PickInterface(JObject interfaces)
        {
            if (interfaces == null) return null;
            if (_cachedInterface != null && interfaces[_cachedInterface] is JObject known) return known;

            double Rate(JToken i) => ((double?)i["received_bytes_rate"] ?? 0) + ((double?)i["sent_bytes_rate"] ?? 0);

            var candidates = interfaces.Properties()
                .Where(p => p.Value is JObject && !VirtualPrefixes.Any(v => p.Name.StartsWith(v, StringComparison.Ordinal)))
                .ToList();
            var best = PreferredInterfaces
                .Select(n => candidates.FirstOrDefault(c => c.Name == n))
                .FirstOrDefault(c => c != null && Rate(c.Value) > 0)
                ?? candidates.Where(c => Rate(c.Value) > 0).OrderByDescending(c => Rate(c.Value)).FirstOrDefault();

            if (best == null) return null;
            _cachedInterface = best.Name;
            return (JObject)best.Value;
        }

        static JArray WithUsage(JArray pools)
        {
            var copy = (JArray)pools.DeepClone();
            foreach (var p in copy)
            {
                long size = (long?)p["size"] ?? 0L, used = (long?)p["allocated"] ?? 0L;
                p["used"] = size > 0 ? (int)(used * 100.0 / size) : 0;
            }
            return copy;
        }

        public async Task<TruenasCatalog> FetchCatalogAsync()
        {
            try
            {
                var session = await GetSessionAsync(false).ConfigureAwait(false);
                if (session == null) return null;

                var apps = (JArray)await session.Socket.CallAsync("app.query", _options.CallTimeout).ConfigureAwait(false);
                var pools = (JArray)await session.Socket.CallAsync("pool.query", _options.CallTimeout).ConfigureAwait(false);

                return new TruenasCatalog
                {
                    Apps = new JArray(apps.OrderBy(x => x["name"]?.ToString())),
                    Pools = new JArray(WithUsage(pools).Select(p => new JObject { ["name"] = p["name"], ["used"] = p["used"] })),
                };
            }
            catch (Exception ex)
            {
                _log.Debug("Katalog okunamadi: " + ex.Message);
                return null;
            }
        }

        // --- Komutlar ------------------------------------------------------

        /// <summary>
        /// Komutu baslatir, kisa bir sure bekler. Uzun suren job'lar arkada surer ve
        /// sonuclari loglanir; arayuz dakikalarca kilitlenmez.
        /// </summary>
        async Task RunAsync(string label, Func<Session, Task> work)
        {
            async Task Guarded()
            {
                try
                {
                    var session = await GetSessionAsync(true).ConfigureAwait(false);
                    if (session == null) { _log.Info(label + ": NAS baglantisi yok, komut gonderilemedi."); return; }
                    await work(session).ConfigureAwait(false);
                }
                catch (Exception ex) { _log.Info(label + " hatasi: " + ex.Message); }
            }

            await Task.WhenAny(Guarded(), Task.Delay(ActionWait)).ConfigureAwait(false);
        }

        static Task<JToken> Job(Session s, string method, params object[] args) =>
            s.Socket.CallAsync(method, JobTimeout, args);

        public Task AppActionAsync(string name, string action) => RunAsync("AppAction", async s =>
        {
            switch ((action ?? "").ToUpperInvariant())
            {
                case "START": await Job(s, "app.start", name).ConfigureAwait(false); break;
                case "STOP": await Job(s, "app.stop", name).ConfigureAwait(false); break;
                case "RESTART":
                    // app.restart diye bir metot yok.
                    if (s.BlockingJobs)
                    {
                        await Job(s, "app.stop", name).ConfigureAwait(false);
                        await Job(s, "app.start", name).ConfigureAwait(false);
                    }
                    else await Job(s, "app.redeploy", name).ConfigureAwait(false);
                    break;
                default: _log.Info("Bilinmeyen uygulama eylemi: " + action); break;
            }
        });

        public Task PowerAsync(string action) => RunAsync("NAS " + action, async s =>
        {
            _log.Info($"NAS {action} komutu tetiklendi.");
            string method = action == "REBOOT" ? "system.reboot" : "system.shutdown";
            await Job(s, method, "KontroXXL", new JObject()).ConfigureAwait(false);
        });

        public Task ServiceActionAsync(JArray cachedServices, string service, string action) => RunAsync("ServiceAction", async s =>
        {
            string verb = action == "START" ? "START" : "STOP";
            try { await Job(s, "service.control", verb, service, new JObject()).ConfigureAwait(false); }
            catch (JsonRpcException ex) when (ex.Code == JsonRpcException.MethodNotFound)
            {
                // 25.04: service.control henuz yok.
                await Job(s, verb == "START" ? "service.start" : "service.stop", service).ConfigureAwait(false);
            }
            Interlocked.Increment(ref s.Services.Changes);
            _log.Info($"NAS Service {service} {(verb == "START" ? "started" : "stopped")}.");
        });

        public Task DismissAlertsAsync() => RunAsync("Alert temizleme", async s =>
        {
            _log.Info("NAS Alertlar temizleniyor...");
            var alerts = (JArray)await s.Socket.CallAsync("alert.list", _options.CallTimeout).ConfigureAwait(false);
            foreach (var alert in alerts.Where(a => !((bool?)a["dismissed"] ?? true)))
            {
                string id = (string)(alert["uuid"] ?? alert["id"]);
                if (!string.IsNullOrEmpty(id))
                    await s.Socket.CallAsync("alert.dismiss", _options.CallTimeout, id).ConfigureAwait(false);
            }
            Interlocked.Increment(ref s.Alerts.Changes);
            _log.Info("NAS Alertlar temizlendi.");
        });

        public void Dispose()
        {
            _disposed = true;
            _session?.Dispose();
        }
    }

    public static class TruenasClientFactory
    {
        public static ITruenasClient Create(bool useLegacyRest, Func<string> ip, ILog log) =>
            useLegacyRest ? new TruenasClient(ip, log) : new TruenasRpcClient(ip, log);
    }
}
