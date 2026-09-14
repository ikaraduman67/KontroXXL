using System.Diagnostics;
using KontroXXL.Core.Logging;
using KontroXXL.Shared.Configuration;
using Microsoft.Extensions.Hosting;

namespace KontroXXL.Linux.Services;

/// <summary>
/// systemd-logind'in <c>PrepareForSleep</c> sinyalini dinler ve uyku oncesi LCD'ye
/// veda gonderip config'i diske indirir; uyanista ekrani bastan cizdirir.
/// </summary>
/// <remarks>
/// <para>
/// Windows'ta bu is <c>SystemEvents.PowerModeChanged</c> ile yapiliyordu. Linux
/// karsiligi D-Bus sistem yolundaki <c>org.freedesktop.login1.Manager.PrepareForSleep</c>
/// sinyalidir. Ek bir NuGet bagimliligi (Tmds.DBus) getirmemek icin sinyal
/// <c>gdbus monitor</c> ile dinleniyor: tek satirlik, ayristirmasi acik bir cikti verir
/// ve <c>gdbus</c> bu makinede zaten kurulu (glib2.0 ile gelir).
/// </para>
/// <para>
/// <b>Zayif nokta, bilerek kabul edildi:</b> bu bir "inhibitor lock" DEGIL, yalnizca
/// dinlemedir. Sistem, biz vedayi yazmayi bitirmeden uyuyabilir. Pratikte sorun
/// degil, cunku firmware'in kendi 20 saniyelik watchdog'u seri trafik kesilince
/// arka isigi zaten sondururuyor — yani en kotu durumda LCD birkac saniye gec kararir.
/// Gercek bir gecikme garantisi gerekirse <c>Inhibit()</c> cagrisi ve tutulan bir
/// dosya tanimlayicisi gerekir; bu Faz L2'ye birakildi.
/// </para>
/// </remarks>
public sealed class SleepWatchService : BackgroundService
{
    const string Args = "monitor --system --dest org.freedesktop.login1 " +
                        "--object-path /org/freedesktop/login1";

    readonly LcdService _lcd;
    readonly AppConfig _config;
    readonly ILog _log;

    public SleepWatchService(LcdService lcd, AppConfig config, ILog log)
    {
        _lcd = lcd;
        _config = config;
        _log = log;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!Platform.ProcessRunner.Exists("gdbus"))
        {
            _log.Info("gdbus bulunamadi; uyku/uyanma sinyali IZLENMIYOR " +
                      "(LCD, firmware watchdog'u ile ~20 sn icinde kendi kararir).");
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try { await MonitorOnceAsync(stoppingToken); }
            catch (OperationCanceledException) { break; }
            catch (Exception ex) { _log.Error("Uyku izleyici hatasi", ex); }

            // gdbus dusrse (D-Bus yeniden baslatildi vb.) yeniden bagla.
            try { await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken); }
            catch (OperationCanceledException) { break; }
        }
    }

    async Task MonitorOnceAsync(CancellationToken ct)
    {
        var psi = new ProcessStartInfo("gdbus", Args)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };

        using var p = Process.Start(psi);
        if (p is null) return;

        _log.Info("systemd-logind PrepareForSleep izleniyor (gdbus).");

        using var reg = ct.Register(() => { try { p.Kill(entireProcessTree: true); } catch { } });

        while (!ct.IsCancellationRequested)
        {
            string? line = await p.StandardOutput.ReadLineAsync(ct);
            if (line is null) break;

            if (!line.Contains("PrepareForSleep", StringComparison.Ordinal)) continue;

            // "(true,)" = uykuya gidiliyor, "(false,)" = uyanildi.
            if (line.Contains("true", StringComparison.OrdinalIgnoreCase))
            {
                _log.Info("Uykuya gidiliyor: config diske indiriliyor, LCD kapatiliyor.");
                try { _config.FlushIfDirty(); } catch (Exception ex) { _log.Error("Uyku oncesi config yazilamadi", ex); }
                _lcd.SendGoodbye();
            }
            else if (line.Contains("false", StringComparison.OrdinalIgnoreCase))
            {
                _log.Info("Uyandi: LCD yeniden ciziliyor.");
                _lcd.WakeUp();
            }
        }
    }
}
