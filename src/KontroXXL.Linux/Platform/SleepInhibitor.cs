using System.Diagnostics;
using KontroXXL.Core.Logging;

namespace KontroXXL.Linux.Platform;

/// <summary>
/// systemd-logind <c>Inhibit()</c> gecikme kilidi: uykuya gecis, biz vedayi yazana
/// kadar bekletilir.
/// </summary>
/// <remarks>
/// <para>
/// <b>Faz L1'in borcu (D-L6).</b> Orada yalnizca <c>PrepareForSleep</c> DINLENIYORDU;
/// dinlemek bir kilit degildir, sistem veda hatta cikmadan uyuyabilirdi. Gercek garanti
/// <c>org.freedesktop.login1.Manager.Inhibit("sleep", ..., "delay")</c> cagrisindan
/// donen DOSYA TANIMLAYICISINI tutmakla saglanir: logind, tum "delay" kilitleri
/// birakilana (ya da <c>InhibitDelayMaxSec</c> dolana) kadar uykuyu ertelemez.
/// </para>
/// <para>
/// <b>Neden <c>systemd-inhibit</c> ile, D-Bus kutuphanesiyle degil:</b> donen sey bir
/// UNIX fd'sidir; <c>gdbus call</c> onu cagirana veremez, .NET tarafinda almak ise
/// Tmds.DBus bagimliligi demektir. <c>systemd-inhibit</c> kilidi kendi tutar ve cocuk
/// sureci calistigi surece elinde saklar (fd CLOEXEC'tir, cocuga gecmez). Yani
/// <c>systemd-inhibit</c> surecini OLDURMEK kilidi birakmaktir — bize gereken tam olarak
/// bu: <c>PrepareForSleep(true)</c> gelince veda yazilir, sonra kilit birakilir ve
/// sistem yoluna devam eder.
/// </para>
/// <para>
/// Servis cokerse kilit de gider: <c>systemd-inhibit</c> birimin cgroup'undadir, birim
/// yikilinca oldurulur. Yani asili kalmis bir kilit makineyi uyuyamaz hale getiremez.
/// </para>
/// </remarks>
public sealed class SleepInhibitor : IDisposable
{
    readonly ILog _log;
    Process? _process;

    public SleepInhibitor(ILog log)
    {
        _log = log;
        Available = ProcessRunner.Exists("systemd-inhibit");
    }

    /// <summary><c>systemd-inhibit</c> PATH'te mi.</summary>
    public bool Available { get; }

    /// <summary>Kilit su anda elimizde mi.</summary>
    public bool IsHeld
    {
        get
        {
            var p = _process;
            try { return p is not null && !p.HasExited; }
            catch { return false; }
        }
    }

    /// <summary>Kilidi alir. Zaten elimizdeyse hicbir sey yapmaz.</summary>
    public void Acquire()
    {
        if (!Available || IsHeld) return;

        try
        {
            var psi = new ProcessStartInfo("systemd-inhibit")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            psi.ArgumentList.Add("--what=sleep");
            psi.ArgumentList.Add("--who=KontroXXL");
            psi.ArgumentList.Add("--why=LCD'ye veda yaziliyor");
            psi.ArgumentList.Add("--mode=delay");
            // Kendi basina hicbir sey yapmayan, kilit birakilana kadar yasayan cocuk.
            psi.ArgumentList.Add("sleep");
            psi.ArgumentList.Add("infinity");

            _process = Process.Start(psi);
            if (_process is null) { _log.Error("Uyku kilidi alinamadi: surec baslatilamadi."); return; }

            _log.Info("Uyku kilidi alindi (logind delay inhibitor).");
        }
        catch (Exception ex)
        {
            _process = null;
            _log.Error("Uyku kilidi alinamadi", ex);
        }
    }

    /// <summary>
    /// Kilidi birakir ve sistemin uyumasina izin verir. Cagrilmazsa logind
    /// <c>InhibitDelayMaxSec</c> kadar bekler ve yine de uyur — yani en kotu durumda
    /// gecikme olur, kilitlenme olmaz.
    /// </summary>
    public void Release()
    {
        var p = Interlocked.Exchange(ref _process, null);
        if (p is null) return;

        try
        {
            if (!p.HasExited) p.Kill(entireProcessTree: true);
            p.WaitForExit(2000);
            _log.Info("Uyku kilidi birakildi; sistem uyuyabilir.");
        }
        catch (Exception ex) { _log.Error("Uyku kilidi birakilamadi", ex); }
        finally { try { p.Dispose(); } catch { } }
    }

    public void Dispose() => Release();
}
