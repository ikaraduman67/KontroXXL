using System.Diagnostics;
using KontroXXL.Core.Logging;
using KontroXXL.Core.Session;
using KontroXXL.Linux.Platform;
using KontroXXL.Shared.Configuration;
using Microsoft.Extensions.Hosting;

namespace KontroXXL.Linux.Services;

/// <summary>
/// systemd-logind'in <c>PrepareForSleep</c> sinyalini dinler, uyku oncesi LCD'ye veda
/// gonderip config'i diske indirir, uyanista ekrani bastan cizdirir.
/// </summary>
/// <remarks>
/// <para>
/// Windows'ta bu is <c>SystemEvents.PowerModeChanged</c> ile yapiliyordu. Linux
/// karsiligi D-Bus sistem yolundaki <c>org.freedesktop.login1.Manager.PrepareForSleep</c>
/// sinyalidir. Ek bir NuGet bagimliligi (Tmds.DBus) getirmemek icin sinyal
/// <c>gdbus monitor</c> ile dinleniyor; satirin cozumu Core'daki test edilebilir
/// <see cref="PrepareForSleepParser"/> icinde.
/// </para>
/// <para>
/// <b>Faz L1.5'te kapanan borc (D-L6):</b> artik yalnizca dinlemiyoruz, bir GECIKME
/// KILIDI de tutuyoruz (<see cref="SleepInhibitor"/>). Sira sudur: kilit acilista alinir;
/// sinyal gelince once config diske iner ve LCD'ye veda yazilir, SONRA kilit birakilir —
/// yani "BYE BYE" hatta cikmadan makine uyuyamaz. Uyanista kilit geri alinir.
/// Kilit alinamazsa (systemd-inhibit yoksa) davranis Faz L1'deki gibi kalir: veda
/// denenir, garanti verilmez.
/// </para>
/// </remarks>
public sealed class SleepWatchService : BackgroundService
{
    const string Args = "monitor --system --dest org.freedesktop.login1 " +
                        "--object-path /org/freedesktop/login1";

    readonly LcdService _lcd;
    readonly AppConfig _config;
    readonly SleepInhibitor _inhibitor;
    readonly ILog _log;

    public SleepWatchService(LcdService lcd, AppConfig config, SleepInhibitor inhibitor, ILog log)
    {
        _lcd = lcd;
        _config = config;
        _inhibitor = inhibitor;
        _log = log;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!ProcessRunner.Exists("gdbus"))
        {
            // Kilidi BILEREK almiyoruz: birakacak kimse olmadan tutulan bir gecikme
            // kilidi her uykuyu InhibitDelayMaxSec kadar geciktirir, karsiliginda
            // hicbir sey kazandirmaz.
            _log.Info("gdbus bulunamadi; uyku/uyanma sinyali IZLENMIYOR ve uyku kilidi " +
                      "ALINMIYOR (LCD, firmware watchdog'u ile ~20 sn icinde kendi kararir).");
            return;
        }

        if (!_inhibitor.Available)
            _log.Info("systemd-inhibit bulunamadi; uyku kilidi YOK. Veda yine denenir " +
                      "ama hatta cikmadan makine uyuyabilir.");

        _inhibitor.Acquire();

        try
        {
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
        finally
        {
            // Servis duruyor: kilidi birak, yoksa kapanis sirasinda bir uyku
            // istegi bosu bosuna beklerdi.
            _inhibitor.Release();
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

            switch (PrepareForSleepParser.Parse(line))
            {
                case SleepSignal.GoingToSleep: OnGoingToSleep(); break;
                case SleepSignal.WokeUp: OnWokeUp(); break;
            }
        }
    }

    void OnGoingToSleep()
    {
        _log.Info("Uykuya gidiliyor: config diske indiriliyor, LCD kapatiliyor.");

        try { _config.FlushIfDirty(); }
        catch (Exception ex) { _log.Error("Uyku oncesi config yazilamadi", ex); }

        // SIRA ONEMLI: once veda, sonra kilidin birakilmasi. Ters sirada kilidin
        // varligi hicbir sey garanti etmezdi.
        try { _lcd.SendGoodbye(); }
        catch (Exception ex) { _log.Error("Uyku oncesi veda gonderilemedi", ex); }
        finally { _inhibitor.Release(); }
    }

    void OnWokeUp()
    {
        _log.Info("Uyandi: LCD yeniden ciziliyor.");
        _lcd.WakeUp();
        _inhibitor.Acquire();   // bir sonraki uyku icin kilidi geri al
    }
}
