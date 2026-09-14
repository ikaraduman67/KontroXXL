using System.Globalization;

namespace KontroXXL.Core.Telemetry;

/// <summary>Toplam ve gercekten kullanilabilir bellek, kB cinsinden.</summary>
public readonly record struct MemInfo(ulong TotalKb, ulong AvailableKb);

/// <summary>
/// <c>/proc/meminfo</c> okuyucusu.
/// </summary>
/// <remarks>
/// Kritik ayrim: <c>MemFree</c> DEGIL <c>MemAvailable</c>. Linux bos RAM'i sayfa
/// onbellegi olarak kullanir; MemFree bu makinede %23 iken MemAvailable %76'dir.
/// MemFree'ye bakan bir gosterge LCD'de kalici "RAM:77%" yazar ve kullaniciyi
/// olmayan bir bellek sorununa inandirir.
/// </remarks>
public static class MemInfoParser
{
    public static bool TryParse(string? procMeminfo, out MemInfo info)
    {
        info = default;
        if (string.IsNullOrWhiteSpace(procMeminfo)) return false;

        ulong total = 0, available = 0, free = 0, buffers = 0, cached = 0;
        bool haveTotal = false, haveAvailable = false;

        foreach (string rawLine in procMeminfo!.Split('\n'))
        {
            int colon = rawLine.IndexOf(':');
            if (colon <= 0) continue;

            string key = rawLine.Substring(0, colon).Trim();
            if (!TryReadKb(rawLine.AsSpan(colon + 1), out ulong value)) continue;

            switch (key)
            {
                case "MemTotal": total = value; haveTotal = true; break;
                case "MemAvailable": available = value; haveAvailable = true; break;
                case "MemFree": free = value; break;
                case "Buffers": buffers = value; break;
                case "Cached": cached = value; break;
            }
        }

        if (!haveTotal || total == 0) return false;

        // MemAvailable cekirdek 3.14'te geldi; olmayan cekirdeklerde klasik yaklasim.
        info = new MemInfo(total, haveAvailable ? available : free + buffers + cached);
        return true;
    }

    /// <summary>Kullanim yuzdesi, 0-100. Toplam bilinmiyorsa 0.</summary>
    public static int UsedPercent(MemInfo info)
    {
        if (info.TotalKb == 0) return 0;

        ulong available = Math.Min(info.AvailableKb, info.TotalKb);   // bozuk girdide negatife dusme
        double percent = (info.TotalKb - available) * 100.0 / info.TotalKb;
        return (int)Math.Clamp(Math.Round(percent), 0, 100);
    }

    static bool TryReadKb(ReadOnlySpan<char> tail, out ulong value)
    {
        value = 0;
        var trimmed = tail.Trim();
        int space = trimmed.IndexOf(' ');
        if (space > 0) trimmed = trimmed.Slice(0, space);   // " kB" ekini at
        return ulong.TryParse(trimmed, NumberStyles.None, CultureInfo.InvariantCulture, out value);
    }
}
