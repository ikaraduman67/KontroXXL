using KontroXXL.Core.Lcd;
using KontroXXL.Shared.Configuration;
using Newtonsoft.Json.Linq;

namespace KontroXXL.Linux;

/// <summary>
/// Servisler arasinda paylasilan, config.json'a ait OLMAYAN durum.
/// </summary>
/// <remarks>
/// Telemetrinin kalici kismi (Last* alanlari) kasten <c>AppConfig</c>'te tutulur:
/// Windows'taki gibi acilista onbellekten okunur, yani Arduino ilk saniyede bos
/// ekran degil son bilinen degerleri gorur. Burada yalnizca surece ozel, diske
/// yazilmayan seyler var.
///
/// Liste alanlari TEK ATOMIK REFERANS olarak yayinlanir (yerinde degistirilmez),
/// boylece LCD dongusu yarim doldurulmus bir liste goremez.
/// </remarks>
public sealed class AppState
{
    volatile JArray _apps = new();
    volatile JArray _pools = new();
    volatile JArray _services = new();

    public JArray Apps { get => _apps; set => _apps = value ?? new JArray(); }
    public JArray Pools { get => _pools; set => _pools = value ?? new JArray(); }
    public JArray Services { get => _services; set => _services = value ?? new JArray(); }

    /// <summary>Son NAS anketi basarili miydi. LCD'nin NAS sayfasi buna bakar.</summary>
    public volatile bool NasOnline;

    /// <summary>NAS anahtari kullanilabilir durumda mi; degilse hic istek atilmaz.</summary>
    public volatile bool NasKeyUsable;

    /// <summary>Formatter ve durum makinesi icin dunyanin anlik goruntusu.</summary>
    public LcdViewData BuildViewData(AppConfig config)
    {
        var apps = Apps;      // yerel kopya — arada degisse bile tutarli okuruz
        var pools = Pools;

        var appNames = new List<string>(apps.Count);
        var appRunning = new List<bool>(apps.Count);
        foreach (var a in apps)
        {
            appNames.Add(a["name"]?.ToString() ?? "");
            string? st = a["state"]?.ToString();
            appRunning.Add(st == "RUNNING" || st == "ACTIVE");
        }

        var poolNames = new List<string>(pools.Count);
        var poolUsed = new List<int>(pools.Count);
        foreach (var p in pools)
        {
            poolNames.Add(p["name"]?.ToString() ?? "");
            poolUsed.Add((int)(p["used"] ?? 0));
        }

        var shortcutNames = new List<string>(config.Shortcuts.Count);
        foreach (var s in config.Shortcuts) shortcutNames.Add(s.Name ?? "");

        return new LcdViewData(
            config.LastCpu, config.LastCpuFreq, config.LastRam,
            config.LastGpu, config.LastGpuTemp, config.LastGpuFan, config.LastNetSpeed,
            config.LastNasCpu, config.LastNasTemp, config.LastNasRx, config.LastNasTx,
            config.LastNasAlerts, NasOnline,
            appNames, appRunning, poolNames, poolUsed, shortcutNames);
    }
}
