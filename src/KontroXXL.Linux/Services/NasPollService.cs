using KontroXXL.Core.Logging;
using KontroXXL.Shared.Configuration;
using Microsoft.Extensions.Hosting;

namespace KontroXXL.Linux.Services;

/// <summary>NAS anketi dongusu. Windows'taki <c>nasTimer</c>'in karsiligi.</summary>
public sealed class NasPollService : BackgroundService
{
    readonly AppConfig _config;
    readonly NasCoordinator _nas;
    readonly ILog _log;

    public NasPollService(AppConfig config, NasCoordinator nas, ILog log)
    {
        _config = config;
        _nas = nas;
        _log = log;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_nas.Enabled)
        {
            // F4-5: sessiz 401 dongusu YOK. Neden susuldugu bir kez, acikca yazilir.
            _log.Info(_config.EnableNasModule
                ? "NAS modulu susuyor: API anahtari yok/gecersiz ya da adres bos. Istek ATILMAYACAK."
                : "NAS modulu config'te kapali.");
            return;
        }

        var interval = TimeSpan.FromMilliseconds(Math.Max(1000, _config.NasIntervalMs));
        _log.Info($"NAS anket dongusu basladi ({interval.TotalMilliseconds:0} ms, {_config.TruenasIp}).");

        while (!stoppingToken.IsCancellationRequested)
        {
            try { await _nas.PollAsync(); }
            catch (Exception ex) { _log.Error("NAS telemetri hatasi", ex); }

            try { await Task.Delay(interval, stoppingToken); }
            catch (OperationCanceledException) { break; }
        }
    }
}
