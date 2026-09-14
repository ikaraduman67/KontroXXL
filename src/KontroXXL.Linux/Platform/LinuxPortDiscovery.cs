using KontroXXL.Core.Serial;

namespace KontroXXL.Linux.Platform;

/// <summary>
/// <c>/dev</c> taramasini <see cref="SerialPortResolver"/>'a baglar. Karar Core'da
/// ve testli; burada yalnizca dizin listeleme var.
/// </summary>
/// <remarks>
/// <c>SerialPort.GetPortNames()</c>'e GUVENILMEZ: Unix'te ne dondurecegi surume gore
/// degisir ve <c>/dev/serial/by-id</c> altindaki kararli sembolik baglari hic gormez.
/// Bizim adapterimizin by-id adi <c>usb-1a86_USB2.0-Serial-if00-port0</c>.
/// </remarks>
public static class LinuxPortDiscovery
{
    const string ByIdDir = "/dev/serial/by-id";

    public static string? Resolve(string? configuredPort)
        => SerialPortResolver.Resolve(configuredPort, ByIdPaths(), TtyDevices());

    public static IReadOnlyList<string> ByIdPaths()
    {
        try
        {
            if (!Directory.Exists(ByIdDir)) return Array.Empty<string>();
            var list = Directory.GetFileSystemEntries(ByIdDir);
            Array.Sort(list, StringComparer.Ordinal);
            return list;
        }
        catch { return Array.Empty<string>(); }
    }

    public static IReadOnlyList<string> TtyDevices()
    {
        var found = new List<string>();
        foreach (string pattern in new[] { "ttyUSB*", "ttyACM*" })
        {
            try
            {
                var entries = Directory.GetFiles("/dev", pattern);
                Array.Sort(entries, StringComparer.Ordinal);
                found.AddRange(entries);
            }
            catch { }
        }
        return found;
    }
}
