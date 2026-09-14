using KontroXXL.Core.Logging;
using KontroXXL.Shared.Configuration;
using Microsoft.Extensions.Hosting;

namespace KontroXXL.Linux.Services;

/// <summary>
/// Kirli config'i periyodik olarak diske indirir (A4). Windows'taki <c>flushTimer</c>.
/// </summary>
/// <remarks>
/// C-1 korumasi <c>AppConfig.FlushIfDirty</c> icinde: dosya okunamamissa OTOMATIK
/// YAZIM YAPILMAZ, cunku elimizdeki nesne kullanicinin gercek ayarlari degil bos
/// bir varsayilandir ve uzerine yazmak onlari kalici siler.
/// </remarks>
public sealed class ConfigFlushService : BackgroundService
{
    readonly AppConfig _config;
    readonly ILog _log;

    public ConfigFlushService(AppConfig config, ILog log)
    {
        _config = config;
        _log = log;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = TimeSpan.FromMilliseconds(Math.Max(5000, _config.ConfigFlushIntervalMs));

        while (!stoppingToken.IsCancellationRequested)
        {
            try { await Task.Delay(interval, stoppingToken); }
            catch (OperationCanceledException) { break; }

            Flush();
        }

        Flush();   // kapanista son hali diske insin
    }

    void Flush()
    {
        try { _config.FlushIfDirty(); }
        catch (Exception ex) { _log.Error("Config yazma hatasi", ex); }
    }
}
