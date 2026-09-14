namespace KontroXXL.Core.Telemetry;

/// <summary>Bir arayuzun kumulatif bayt sayaci ve okundugu an.</summary>
public readonly record struct NetSample(ulong Bytes, DateTimeOffset At);

/// <summary>
/// Bayt sayaci farkindan Mbps. <c>/sys/class/net/&lt;if&gt;/statistics/{rx,tx}_bytes</c>
/// kumulatiftir; hiz yalnizca iki okumanin farkindan cikar.
/// </summary>
public static class NetworkThroughput
{
    /// <summary>Aralik bundan kisaysa olcum gurultuden ibarettir.</summary>
    const double MinimumSeconds = 0.1;

    public static double Mbps(NetSample previous, NetSample current)
    {
        double seconds = (current.At - previous.At).TotalSeconds;
        if (seconds <= MinimumSeconds) return 0;

        // Arayuz yeniden baslarsa sayac sifirlanir. ulong cikarmasi burada tasar ve
        // terabit mertebesinde sacma bir hiz uretirdi.
        if (current.Bytes < previous.Bytes) return 0;

        ulong delta = current.Bytes - previous.Bytes;
        return Math.Round(delta * 8.0 / (1e6 * seconds), 2);
    }
}
