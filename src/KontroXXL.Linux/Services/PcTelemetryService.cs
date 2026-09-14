using KontroXXL.Core.Logging;
using KontroXXL.Linux.Platform;
using KontroXXL.Shared.Configuration;
using Microsoft.Extensions.Hosting;

namespace KontroXXL.Linux.Services;

/// <summary>
/// PC telemetrisi (CPU/RAM/GHz/ag/GPU) dongusu. Windows'taki <c>pcTimer</c>'in karsiligi.
/// </summary>
/// <remarks>
/// A8: bagimsiz periyot. Yavas bir NAS cagrisinin bu dongude ISI YOK, ayni sekilde
/// bu dongunun yavaslamasi LCD cizimini durdurmaz.
/// </remarks>
public sealed class PcTelemetryService : BackgroundService
{
    readonly AppConfig _config;
    readonly LinuxTelemetry _telemetry;
    readonly ILog _log;

    public PcTelemetryService(AppConfig config, LinuxTelemetry telemetry, ILog log)
    {
        _config = config;
        _telemetry = telemetry;
        _log = log;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = TimeSpan.FromMilliseconds(Math.Max(250, _config.PcIntervalMs));
        _log.Info($"PC telemetri dongusu basladi ({interval.TotalMilliseconds:0} ms).");

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                int cpu = _telemetry.ReadCpuPercent();
                int ram = _telemetry.ReadRamPercent();
                double ghz = _telemetry.ReadCpuGigahertz();
                double net = _telemetry.ReadNetworkMbps();
                var gpu = _telemetry.ReadGpu();

                // A4: yazim ve serilestirme ayni kilidi paylasmak zorunda.
                lock (_config.SyncRoot)
                {
                    _config.LastCpu = cpu;
                    _config.LastRam = ram;
                    _config.LastCpuFreq = ghz;
                    _config.LastNetSpeed = net;
                    _config.LastGpu = gpu.Utilization;
                    _config.LastGpuTemp = gpu.Temperature;
                    _config.LastGpuFan = gpu.FanSpeed;
                    _config.MarkDirty();
                }
            }
            catch (Exception ex) { _log.Error("PC telemetri hatasi", ex); }

            try { await Task.Delay(interval, stoppingToken); }
            catch (OperationCanceledException) { break; }
        }
    }
}
