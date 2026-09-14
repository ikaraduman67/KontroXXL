using KontroXXL.Core.Logging;
using KontroXXL.Core.Telemetry;

namespace KontroXXL.Linux.Platform;

/// <summary>
/// Ayristiricilari (Core'da, birim testli) gercek dosya ve komutlara baglar.
/// Burada ayristirma YOKTUR — yalnizca okuma, onbellek ve hata yutma vardir.
/// </summary>
public sealed class LinuxTelemetry
{
    const string ProcStat = "/proc/stat";
    const string ProcMeminfo = "/proc/meminfo";
    const string ProcCpuinfo = "/proc/cpuinfo";
    const string ProcNetRoute = "/proc/net/route";
    const string CpuFreqRoot = "/sys/devices/system/cpu";

    readonly ILog _log;

    CpuSample _lastCpu;
    bool _haveCpu;

    NetSample _lastNet;
    bool _haveNet;
    string? _interface;
    DateTimeOffset _interfaceCheckedAt = DateTimeOffset.MinValue;

    GpuReading _gpu;
    DateTimeOffset _gpuReadAt = DateTimeOffset.MinValue;
    bool _gpuMissingLogged;

    public LinuxTelemetry(ILog log) => _log = log;

    /// <summary>Iki ornek arasi CPU yuzdesi. Ilk cagri her zaman 0 dondurur.</summary>
    public int ReadCpuPercent()
    {
        string? text = ReadFile(ProcStat);
        if (text is null || !ProcStatParser.TryParse(text, out var now)) return 0;

        int percent = _haveCpu ? ProcStatParser.UsagePercent(_lastCpu, now) : 0;
        _lastCpu = now;
        _haveCpu = true;
        return percent;
    }

    public int ReadRamPercent()
    {
        string? text = ReadFile(ProcMeminfo);
        return text is not null && MemInfoParser.TryParse(text, out var m) ? MemInfoParser.UsedPercent(m) : 0;
    }

    /// <summary>
    /// GHz. Once cekirdek basina <c>scaling_cur_freq</c> denenir (guncel deger);
    /// surucu yoksa <c>/proc/cpuinfo</c>'ya duser.
    /// </summary>
    public double ReadCpuGigahertz()
    {
        var values = new List<string?>();
        try
        {
            foreach (string dir in Directory.EnumerateDirectories(CpuFreqRoot, "cpu*"))
            {
                string f = Path.Combine(dir, "cpufreq", "scaling_cur_freq");
                if (File.Exists(f)) values.Add(ReadFile(f));
            }
        }
        catch { }

        double ghz = CpuFrequencyParser.GigahertzFromKilohertz(values);
        if (ghz > 0) return ghz;

        string? cpuinfo = ReadFile(ProcCpuinfo);
        return cpuinfo is null ? 0 : CpuFrequencyParser.GigahertzFromCpuInfo(cpuinfo);
    }

    /// <summary>Varsayilan rota arayuzunun toplam (rx+tx) hizi, Mbps.</summary>
    public double ReadNetworkMbps()
    {
        string? iface = ResolveInterface();
        if (iface is null) return 0;

        ulong rx = ReadCounter(iface, "rx_bytes");
        ulong tx = ReadCounter(iface, "tx_bytes");
        var sample = new NetSample(rx + tx, DateTimeOffset.UtcNow);

        double mbps = _haveNet ? NetworkThroughput.Mbps(_lastNet, sample) : 0;
        _lastNet = sample;
        _haveNet = true;
        return mbps;
    }

    /// <summary>
    /// GPU yuk/sicaklik/fan. <c>nvidia-smi</c> pahali bir cagridir; Windows tarafindaki
    /// gibi 2 saniye onbelleklenir.
    /// </summary>
    public GpuReading ReadGpu()
    {
        var now = DateTimeOffset.UtcNow;
        if (now - _gpuReadAt < TimeSpan.FromSeconds(2)) return _gpu;

        string? output = ProcessRunner.Run("nvidia-smi",
            "--query-gpu=utilization.gpu,temperature.gpu,fan.speed --format=csv,noheader,nounits");

        if (output is not null && NvidiaSmiParser.TryParse(output, out var reading))
        {
            _gpu = reading;
            _gpuReadAt = now;
        }
        else if (!_gpuMissingLogged)
        {
            // Bir kez soyle, sonra sus: 2 saniyede bir tekrarlarsa log kullanilmaz olur.
            _log.Info("nvidia-smi okunamadi; GPU sayfasi sifir gosterecek.");
            _gpuMissingLogged = true;
            _gpuReadAt = now;
        }

        return _gpu;
    }

    /// <summary>Varsayilan ses cikisinin seviyesi (0-100). Okunamazsa null.</summary>
    public int? ReadVolumePercent()
    {
        string? output = ProcessRunner.Run("wpctl", "get-volume @DEFAULT_AUDIO_SINK@", 1500);
        if (output is null || !WpctlVolumeParser.TryParse(output, out int percent, out bool muted)) return null;
        return muted ? 0 : percent;
    }

    /// <summary>Ses seviyesini mutlak olarak ayarlar.</summary>
    public void SetVolumePercent(int percent)
    {
        string arg = WpctlVolumeParser.FormatVolumeArgument(percent);
        if (ProcessRunner.Run("wpctl", $"set-volume @DEFAULT_AUDIO_SINK@ {arg}", 1500) is null)
            _log.Debug($"wpctl set-volume {arg} basarisiz.");
    }

    /// <summary>Varsayilan rota arayuzu; 30 saniyede bir yeniden bakilir (kablo/wifi degisimi).</summary>
    string? ResolveInterface()
    {
        var now = DateTimeOffset.UtcNow;
        if (_interface is not null && now - _interfaceCheckedAt < TimeSpan.FromSeconds(30)) return _interface;

        string? route = ReadFile(ProcNetRoute);
        string? found = route is null ? null : ProcNetRouteParser.FindDefaultInterface(route);

        if (found != _interface)
        {
            // Arayuz degistiyse sayac tabani da gecersizdir; yoksa ilk olcum
            // iki arayuzun farkini hiz sanardi.
            _haveNet = false;
            if (found is not null) _log.Info("Ag arayuzu: " + found);
        }

        _interface = found;
        _interfaceCheckedAt = now;
        return _interface;
    }

    static ulong ReadCounter(string iface, string name)
    {
        string? v = ReadFile($"/sys/class/net/{iface}/statistics/{name}");
        return v is not null && ulong.TryParse(v.Trim(), out ulong n) ? n : 0;
    }

    static string? ReadFile(string path)
    {
        try { return File.ReadAllText(path); } catch { return null; }
    }
}
