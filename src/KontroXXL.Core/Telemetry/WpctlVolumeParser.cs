using System.Globalization;

namespace KontroXXL.Core.Telemetry;

/// <summary>
/// PipeWire ses seviyesi. <c>wpctl get-volume @DEFAULT_AUDIO_SINK@</c> ciktisi
/// "Volume: 0.81" ya da "Volume: 0.35 [MUTED]" bicimindedir.
/// </summary>
/// <remarks>
/// Hem okuma hem yazma <see cref="CultureInfo.InvariantCulture"/> ile yapilir.
/// Bu makinenin yerel ayari tr-TR (ondalik ayirici virgul): kultur duyarli bir
/// okuma "0.81"i 81 sayar (ses %8100 gorunur), kultur duyarli bir yazma ise
/// wpctl'e "0,81" gonderir ve komut reddedilir.
/// </remarks>
public static class WpctlVolumeParser
{
    const string Prefix = "Volume:";

    public static bool TryParse(string? output, out int percent, out bool muted)
    {
        percent = 0;
        muted = false;
        if (string.IsNullOrWhiteSpace(output)) return false;

        foreach (string rawLine in output!.Split('\n'))
        {
            string line = rawLine.Trim();
            int at = line.IndexOf(Prefix, StringComparison.OrdinalIgnoreCase);
            if (at < 0) continue;

            string tail = line.Substring(at + Prefix.Length).Trim();
            muted = tail.Contains("MUTED", StringComparison.OrdinalIgnoreCase);

            // Ilk bosluga kadar olan kisim degerin kendisi; gerisi "[MUTED]" gibi ekler.
            int space = tail.IndexOf(' ');
            string number = space > 0 ? tail.Substring(0, space) : tail;

            if (!double.TryParse(number, NumberStyles.Float, CultureInfo.InvariantCulture, out double v))
                return false;

            // PipeWire 1.0'in uzerine cikabilir (boost); LCD bari 0-100 bekliyor.
            percent = (int)Math.Clamp(Math.Round(v * 100.0), 0, 100);
            return true;
        }

        return false;
    }

    /// <summary><c>wpctl set-volume</c> icin 0.00-1.00 arasi, noktali deger.</summary>
    public static string FormatVolumeArgument(int percent)
        => (Math.Clamp(percent, 0, 100) / 100.0).ToString("0.00", CultureInfo.InvariantCulture);
}
