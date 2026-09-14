using System.Globalization;

namespace KontroXXL.Core.Telemetry;

/// <summary>
/// <c>/proc/net/route</c>'tan varsayilan rota arayuzunu bulur.
/// </summary>
/// <remarks>
/// Neden <c>ip route</c> degil: servis bir alt surec baslatmadan, tek bir dosya
/// okumasiyla ayni cevabi alabilir. Ayrica <c>ip</c>'nin ciktisi yerellestirilebilir.
///
/// Varsayilan rota = hedefi VE maskesi 00000000 olan satir. Yalnizca hedefe bakmak
/// yeterli degil; docker0'in 172.17/16 rotasi metrigi 0 oldugu icin "en dusuk metrik"
/// kuralini tek basina uygulayan bir kod onu secer ve ag hizi hep 0 gorunur.
/// </remarks>
public static class ProcNetRouteParser
{
    public static string? FindDefaultInterface(string? procNetRoute)
    {
        if (string.IsNullOrWhiteSpace(procNetRoute)) return null;

        string? best = null;
        long bestMetric = long.MaxValue;

        foreach (string rawLine in procNetRoute!.Split('\n'))
        {
            var f = rawLine.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (f.Length < 8) continue;
            if (f[0] == "Iface") continue;                       // baslik satiri

            if (!IsZero(f[1]) || !IsZero(f[7])) continue;        // Destination + Mask

            if (!long.TryParse(f[6], NumberStyles.Integer, CultureInfo.InvariantCulture, out long metric))
                metric = long.MaxValue - 1;

            // Kablo + wifi birlikte acikken iki varsayilan rota olur; trafik dusuk metrikten akar.
            if (metric < bestMetric) { bestMetric = metric; best = f[0]; }
        }

        return best;
    }

    static bool IsZero(string hex) => long.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out long v) && v == 0;
}
