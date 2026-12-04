using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading.Tasks;
using KontroXXL.Core.Diagnostics;
using KontroXXL.Core.Logging;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace KontroXXL.Shared.Nas
{
    /// <summary>Bir NAS anketinin sonucu. <c>null</c> donen bir anket = baglanti yok.</summary>
    public sealed class TruenasSnapshot
    {
        public int Cpu { get; set; }
        public double Rx { get; set; }
        public double Tx { get; set; }
        public double Load { get; set; }
        public int Temp { get; set; }
        public int AlertCount { get; set; }
        public string Uptime { get; set; } = "";
        public string Memory { get; set; } = "";
        public JArray Services { get; set; } = new JArray();
        public JArray Pools { get; set; } = new JArray();
        public JArray Alerts { get; set; } = new JArray();
    }

    /// <summary>Menü listeleri: uygulamalar ve havuzlar (yalnizca ad + kullanim yuzdesi).</summary>
    public sealed class TruenasCatalog
    {
        public JArray Apps { get; set; } = new JArray();
        public JArray Pools { get; set; } = new JArray();
    }

    /// <summary>
    /// TrueNAS REST istemcisi. Faz L1'de <c>TrayApplicationContext</c> icinden TASINDI:
    /// govdesi platformdan tamamen bagimsizdi ama WinForms sinifinin icinde hapisti,
    /// dolayisiyla Linux tarafi onu kullanamiyordu. Artik tek kopya burada.
    /// </summary>
    /// <remarks>
    /// Davranis sozlesmesi (Windows'tan birebir korunur):
    /// - Hicbir metot FIRLATMAZ; basarisizlik null/bos deger olarak doner ve loglanir.
    ///   NAS'in kotu gunu uygulamayi dusurmemeli (F4-5 dersi).
    /// - Anahtar yok/gecersizken <see cref="SetApiKey"/> ile Authorization temizlenir ve
    ///   <see cref="HasKey"/> false olur; cagiran taraf anket ATLAR — sessiz 401 dongusu yok.
    /// - TLS dogrulamasi YALNIZCA yapilandirilmis NAS adresi icin gevsetilir (F19).
    /// </remarks>
    public sealed class TruenasClient : ITruenasClient
    {
        readonly Func<string> _ip;
        readonly ILog _log;
        readonly HttpClient _http;

        // Arayuz adi bir kez bulununca saklanir: her turda uc fallback istegi atmak
        // NAS'i bosu bosuna mesgul ediyordu.
        string _cachedInterface;

        public TruenasClient(Func<string> ip, ILog log, HttpClient http = null)
        {
            _ip = ip ?? (() => "");
            _log = log ?? NullLog.Instance;
            _http = http ?? CreateHttpClient(_ip);
        }

        /// <summary>Authorization basligi dolu mu. false ise hicbir istek atilmamali.</summary>
        public bool HasKey { get; private set; }

        /// <summary>Test/enjeksiyon icin: istemcinin kullandigi HttpClient.</summary>
        public HttpClient Http => _http;

        /// <summary>
        /// F19: SSL bypass YALNIZCA TrueNAS adresine kapsanmistir — genel bir
        /// "her sertifikayi kabul et" degil.
        /// </summary>
        public static HttpClient CreateHttpClient(Func<string> ip)
        {
            var handler = new HttpClientHandler
            {
                ServerCertificateCustomValidationCallback = (msg, cert, chain, errors) =>
                {
                    if (msg.RequestUri?.Host == ip()) return true;   // self-signed NAS cert
                    return errors == System.Net.Security.SslPolicyErrors.None;
                }
            };
            return new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(5) };
        }

        /// <summary>
        /// Normalize edilmis anahtari uygular. Bos/null verilirse baslik TEMIZLENIR.
        /// Anahtarin gecerliligine bu sinif karar VERMEZ — o is
        /// <see cref="KontroXXL.Core.Security.ApiKeyPolicy"/>'de, cagiran taraf orayi kullanir.
        /// </summary>
        public void SetApiKey(string usableKey)
        {
            HasKey = !string.IsNullOrEmpty(usableKey);
            _http.DefaultRequestHeaders.Authorization =
                HasKey ? new AuthenticationHeaderValue("Bearer", usableKey) : null;
        }

        string BaseUrl => $"https://{_ip()}/api/v2.0";

        /// <summary>Tek bir tam anket. Baglanti kurulamazsa <c>null</c>.</summary>
        public async Task<TruenasSnapshot> PollAsync()
        {
            try
            {
                string baseUrl = BaseUrl;

                // Phase 1: Fire ALL independent requests in parallel (F3 optimization)
                var sysTask = _http.GetStringAsync($"{baseUrl}/system/info");
                var cpuTask = PostAsync("reporting/get_data", new { graphs = new[] { new { name = "cpu" } } });
                var tempTask = PostAsync("reporting/get_data", new { graphs = new[] { new { name = "cputemp" } } });
                var memTask = PostAsync("reporting/get_data", new { graphs = new[] { new { name = "memory" } } });
                string netIface = _cachedInterface ?? "enp3s0";
                var netTask = PostAsync("reporting/get_data", new { graphs = new[] { new { name = "interface", identifier = netIface } } });
                var poolTask = SafeGetString($"{baseUrl}/pool");
                var alertTask = SafeGetString($"{baseUrl}/alert/list");
                var svcTask = SafeGetString($"{baseUrl}/service");

                await Task.WhenAll(sysTask, cpuTask, tempTask, memTask, netTask, poolTask, alertTask, svcTask);

                // Phase 2: Parse results
                var sys = JObject.Parse(await sysTask);
                var snap = new TruenasSnapshot { Load = (double)(sys["loadavg"]?[0] ?? 0.0) };

                if (sys["uptime_seconds"] != null)
                {
                    TimeSpan t = TimeSpan.FromSeconds((long)sys["uptime_seconds"]);
                    snap.Uptime = t.Days > 0 ? $"{t.Days}d {t.Hours}h {t.Minutes}m" : $"{t.Hours}h {t.Minutes}m {t.Seconds}s";
                }

                try { var cpuRes = await cpuTask; if (cpuRes != null && cpuRes[0]["data"]?.Last != null) snap.Cpu = (int)Math.Round((double)cpuRes[0]["data"].Last[1]); } catch { }

                try { var tempRes = await tempTask; if (tempRes != null && tempRes[0]["data"]?.Last != null) { var v = tempRes[0]["data"].Last.Children().Skip(1).Where(x => x.Type != JTokenType.Null).Select(x => (double)x); if (v.Any()) snap.Temp = (int)v.Max(); } } catch { }

                if (sys["physmem"] != null)
                {
                    double totalGb = (double)sys["physmem"] / (1024.0 * 1024 * 1024);
                    double freeGb = 0;
                    try { var memRes = await memTask; if (memRes != null && memRes[0]["data"]?.Last != null) freeGb = (double)(memRes[0]["data"].Last[1] ?? 0.0) / (1024.0 * 1024 * 1024); } catch { }
                    snap.Memory = $"{(totalGb - freeGb):0.0}/{totalGb:0.0}GB";
                }

                // Ag: arayuz adi NAS'a gore degisir; bulunca sakla.
                try
                {
                    var netRes = await netTask;
                    if (netRes != null && netRes is JArray && netRes[0]["data"] != null)
                    {
                        var d = netRes[0]["data"] as JArray;
                        for (int k = d.Count - 1; k >= 0; k--)
                        {
                            var pj = d[k] as JArray;
                            if (pj != null && pj.Count >= 3 && pj[1].Type != JTokenType.Null) { snap.Rx = (double)pj[1] / 1000.0; snap.Tx = (double)pj[2] / 1000.0; break; }
                        }
                    }
                    if (snap.Rx == 0 && snap.Tx == 0 && _cachedInterface == null)
                    {
                        foreach (var path in new[] { "en7x", "eno1", "eth0" })
                        {
                            var fallback = await PostAsync("reporting/get_data", new { graphs = new[] { new { name = "interface", identifier = path } } });
                            if (fallback != null && fallback is JArray && fallback[0]["data"] != null)
                            {
                                var d2 = fallback[0]["data"] as JArray;
                                for (int k = d2.Count - 1; k >= 0; k--) { var pj = d2[k] as JArray; if (pj != null && pj.Count >= 3 && pj[1].Type != JTokenType.Null) { snap.Rx = (double)pj[1] / 1000.0; snap.Tx = (double)pj[2] / 1000.0; _cachedInterface = path; break; } }
                            }
                            if (snap.Rx > 0 || snap.Tx > 0) break;
                        }
                    }
                    else if (snap.Rx > 0 || snap.Tx > 0) { _cachedInterface = netIface; }
                }
                catch { }

                try { string poolStr = await poolTask; if (!string.IsNullOrEmpty(poolStr)) { snap.Pools = JArray.Parse(poolStr); foreach (var p in snap.Pools) { long sz = (long)(p["size"] ?? 0L), usd = (long)(p["allocated"] ?? 0L); p["used"] = sz > 0 ? (int)(usd * 100 / sz) : 0; } } } catch { }
                try { string alertStr = await alertTask; if (!string.IsNullOrEmpty(alertStr)) { var aRaw = JArray.Parse(alertStr); snap.Alerts = new JArray(aRaw.Where(a => !(bool)(a["dismissed"] ?? true))); snap.AlertCount = snap.Alerts.Count; } } catch { }
                try { string svcStr = await svcTask; if (!string.IsNullOrEmpty(svcStr)) snap.Services = JArray.Parse(svcStr); } catch { }

                return snap;
            }
            catch (Exception ex)
            {
                _log.Info("GetTruenasData error: " + ex.Message);
                return null;
            }
        }

        /// <summary>Menu listeleri. Basarisizlikta <c>null</c> — cagiran eldekini korur.</summary>
        public async Task<TruenasCatalog> FetchCatalogAsync()
        {
            try
            {
                var apps = JArray.Parse(await _http.GetStringAsync($"{BaseUrl}/app"));
                var pools = JArray.Parse(await _http.GetStringAsync($"{BaseUrl}/pool"));

                var newPools = new JArray();
                foreach (var p in pools)
                {
                    long sz = (long)(p["size"] ?? 0L), usd = (long)(p["allocated"] ?? 0L);
                    newPools.Add(new JObject { ["name"] = p["name"], ["used"] = sz > 0 ? (int)(usd * 100 / sz) : 0 });
                }

                return new TruenasCatalog
                {
                    Apps = new JArray(apps.OrderBy(x => x["name"]?.ToString())),
                    Pools = newPools,
                };
            }
            catch { return null; }
        }

        public async Task AppActionAsync(string name, string action)
        {
            try
            {
                await _http.PostAsync($"{BaseUrl}/app/{action.ToLowerInvariant()}",
                    new StringContent(JsonConvert.SerializeObject(name), Encoding.UTF8, "application/json"));
            }
            catch (Exception ex) { _log.Info("AppAction error: " + ex.Message); }
        }

        public async Task PowerAsync(string action)
        {
            try
            {
                string endpoint = action == "REBOOT" ? "system/reboot" : "system/shutdown";
                _log.Info($"NAS {action} komutu tetiklendi.");
                await _http.PostAsync($"{BaseUrl}/{endpoint}", null);
            }
            catch (Exception ex) { _log.Error($"NAS {action} hatasi", ex); }
        }

        /// <summary>
        /// F13: servis kimligi once son anketin onbelleginden okunur; yalnizca orada
        /// yoksa ek bir istek atilir.
        /// </summary>
        public async Task ServiceActionAsync(JArray cachedServices, string service, string action)
        {
            try
            {
                var svc = cachedServices?.FirstOrDefault(s => (string)s["service"] == service);
                if (svc == null)
                {
                    var sRaw = await SafeGetString($"{BaseUrl}/service");
                    if (string.IsNullOrEmpty(sRaw)) return;
                    svc = JArray.Parse(sRaw).FirstOrDefault(s => (string)s["service"] == service);
                    if (svc == null) return;
                }
                int id = (int)svc["id"];
                await _http.PostAsync($"{BaseUrl}/service/{(action == "START" ? "start" : "stop")}",
                    new StringContent(JsonConvert.SerializeObject(new { id = id }), Encoding.UTF8, "application/json"));
                _log.Info($"NAS Service {service} {(action == "START" ? "started" : "stopped")}.");
            }
            catch (Exception ex) { _log.Info("ServiceAction Error: " + ex.Message); }
        }

        public async Task DismissAlertsAsync()
        {
            try
            {
                _log.Info("NAS Alertlar temizleniyor...");
                string aJson = await _http.GetStringAsync($"{BaseUrl}/alert/list");
                if (string.IsNullOrEmpty(aJson)) return;
                var alerts = JArray.Parse(aJson);
                foreach (var al in alerts)
                {
                    if (!(bool)(al["dismissed"] ?? true))
                    {
                        string aid = al["id"]?.ToString();
                        if (!string.IsNullOrEmpty(aid))
                            await _http.PostAsync($"{BaseUrl}/alert/dismiss",
                                new StringContent(JsonConvert.SerializeObject(new { id = aid }), Encoding.UTF8, "application/json"));
                    }
                }
                _log.Info("NAS Alertlar temizlendi.");
            }
            catch (Exception ex) { _log.Info("Alert temizleme hatası: " + ex.Message); }
        }

        /// <summary>
        /// F4-1: TrueNAS <c>alert/list</c> ogelerini Core'un tanidigi sade kayda cevirir.
        /// Core'un Newtonsoft referansi yok (ArchitectureTests'teki katmanlama), donusum
        /// bu yuzden burada. Tek bir bozuk oge tum tick'i dusurmemeli — her alan
        /// ayri ayri savunuluyor.
        /// </summary>
        public static IReadOnlyList<NasAlert> ToNasAlerts(JArray alerts)
        {
            var list = new List<NasAlert>();
            if (alerts == null) return list;

            foreach (var a in alerts)
            {
                try
                {
                    string id = (string)a["id"];
                    string level = (string)a["level"];
                    // TrueNAS'ta gosterilecek metin "formatted"; eski/kisitli yanitlarda
                    // "text", o da yoksa alarm sinifi ("klass") hic yoktan iyidir.
                    string text = (string)(a["formatted"] ?? a["text"] ?? a["klass"]);
                    list.Add(new NasAlert(id, level, text));
                }
                catch { /* tek oge okunamadi; digerleri islenmeye devam etsin */ }
            }
            return list;
        }

        async Task<JToken> PostAsync(string ep, object data)
        {
            try
            {
                var res = await _http.PostAsync($"{BaseUrl}/{ep}",
                    new StringContent(JsonConvert.SerializeObject(data), Encoding.UTF8, "application/json"));
                return res.IsSuccessStatusCode ? JToken.Parse(await res.Content.ReadAsStringAsync()) : null;
            }
            catch { return null; }
        }

        async Task<string> SafeGetString(string url)
        {
            try { return await _http.GetStringAsync(url); } catch { return null; }
        }

        public void Dispose() { try { _http.Dispose(); } catch { } }
    }
}
