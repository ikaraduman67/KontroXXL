using System.Globalization;

namespace KontroXXL.Core.Telemetry;

/// <summary>
/// CPU frekansi. Iki kaynak da desteklenir: <c>/proc/cpuinfo</c>'nun "cpu MHz" satirlari
/// ve <c>/sys/devices/system/cpu/*/cpufreq/scaling_cur_freq</c> (kHz).
/// </summary>
/// <remarks>
/// Ayristirmanin tamami <see cref="CultureInfo.InvariantCulture"/> iledir. Bu makinenin
/// yerel ayari tr-TR: kultur duyarli bir <c>double.Parse</c> "4648.017" degerini
/// 4.648.017 olarak okur ve LCD'ye "4648017.00G" yazar.
/// </remarks>
public static class CpuFrequencyParser
{
    /// <summary>"cpu MHz : X" satirlarinin ortalamasi, GHz. Satir yoksa 0.</summary>
    public static double GigahertzFromCpuInfo(string? procCpuInfo)
    {
        if (string.IsNullOrWhiteSpace(procCpuInfo)) return 0;

        double sum = 0;
        int count = 0;

        foreach (string rawLine in procCpuInfo!.Split('\n'))
        {
            int colon = rawLine.IndexOf(':');
            if (colon <= 0) continue;

            // "cpu MHz\t\t" -> bosluklari toparlayip karsilastir.
            string key = string.Join(' ', rawLine.Substring(0, colon)
                .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            if (!key.Equals("cpu MHz", StringComparison.OrdinalIgnoreCase)) continue;

            if (double.TryParse(rawLine.AsSpan(colon + 1).Trim(),
                                NumberStyles.Float, CultureInfo.InvariantCulture, out double mhz))
            {
                sum += mhz;
                count++;
            }
        }

        return count == 0 ? 0 : Math.Round(sum / count / 1000.0, 2);
    }

    /// <summary>
    /// kHz degerlerinin ortalamasi, GHz. Okunamayan girdiler ATLANIR — 0 sayilsalardi
    /// tek bir erisilemez cekirdek dosyasi ortalamayi yariya dusururdu.
    /// </summary>
    public static double GigahertzFromKilohertz(IEnumerable<string?>? values)
    {
        if (values is null) return 0;

        double sum = 0;
        int count = 0;

        foreach (string? raw in values)
        {
            if (string.IsNullOrWhiteSpace(raw)) continue;
            if (!double.TryParse(raw!.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double khz)) continue;
            if (khz <= 0) continue;

            sum += khz;
            count++;
        }

        return count == 0 ? 0 : Math.Round(sum / count / 1_000_000.0, 2);
    }
}
