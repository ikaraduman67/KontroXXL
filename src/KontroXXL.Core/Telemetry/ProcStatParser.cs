using System.Globalization;

namespace KontroXXL.Core.Telemetry;

/// <summary>
/// <c>/proc/stat</c>'in toplam CPU satirindan alinmis tek bir ornek.
/// Jiffy cinsindendir; tek basina anlamsizdir, ancak iki ornegin FARKI bir yuzde verir.
/// </summary>
public readonly record struct CpuSample(ulong Busy, ulong Total);

/// <summary>
/// Linux CPU kullanimi. Windows'ta bu is <c>PerformanceCounter</c>'a aitti ve
/// sayacin kendisi ortalamayi tutuyordu; <c>/proc/stat</c> ise KUMULATIF sayaclar verir,
/// dolayisiyla yuzde iki ornek arasindaki farktan hesaplanmak zorunda.
/// </summary>
public static class ProcStatParser
{
    /// <summary>
    /// Toplam ("cpu ") satirini okur. Tek cekirdek satirlari ("cpu0") YOK SAYILIR.
    /// </summary>
    public static bool TryParse(string? procStat, out CpuSample sample)
    {
        sample = default;
        if (string.IsNullOrWhiteSpace(procStat)) return false;

        foreach (string rawLine in procStat!.Split('\n'))
        {
            string line = rawLine.Trim();
            if (!line.StartsWith("cpu", StringComparison.Ordinal)) continue;

            var parts = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            // "cpu0" gibi cekirdek satirlarini atla: yalnizca tam olarak "cpu" olan toplam satiri.
            if (parts.Length < 5 || parts[0] != "cpu") continue;

            ulong total = 0, idle = 0;
            for (int i = 1; i < parts.Length; i++)
            {
                if (!ulong.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out ulong v))
                    return false;   // bozuk satir: yariya kadar okunmus bir ornek uretme

                total += v;
                // Alan 4 = idle, alan 5 = iowait. Ikisi de BOSTA gecen zamandir:
                // iowait'i mesgul saymak, disk bekleyen bir makineyi surekli yuklu gosterir.
                if (i == 4 || i == 5) idle += v;
            }

            if (total == 0) return false;
            sample = new CpuSample(total - idle, total);
            return true;
        }

        return false;
    }

    /// <summary>
    /// Iki ornek arasindaki mesgul oran, 0-100. Zaman gecmemisse ya da sayaclar
    /// geriye gitmisse (askiya alma/uyandirma sonrasi sifirlanma) 0 doner.
    /// </summary>
    public static int UsagePercent(CpuSample previous, CpuSample current)
    {
        if (current.Total <= previous.Total) return 0;
        if (current.Busy < previous.Busy) return 0;

        ulong totalDelta = current.Total - previous.Total;
        ulong busyDelta = current.Busy - previous.Busy;

        double percent = busyDelta * 100.0 / totalDelta;
        return (int)Math.Clamp(Math.Round(percent), 0, 100);
    }
}
