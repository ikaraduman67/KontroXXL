using KontroXXL.Core.Logging;

namespace KontroXXL.Linux.Platform;

/// <summary>
/// Masaustu bildirimi (<c>org.freedesktop.Notifications</c>) — <c>notify-send</c> ucu.
/// </summary>
/// <remarks>
/// <para>
/// Windows'ta bunun karsiligi <c>trayIcon.ShowBalloonTip</c> idi (F4-1). Karar mantigi
/// zaten Core'da ve platformdan bagimsiz (<c>AlertNotificationPolicy</c>); burada
/// yalnizca GOSTERIM ucu var — "Avalonia'ya gecersek balon isi yeniden yazilir"
/// endisesinin ucuza kapanan hali.
/// </para>
/// <para>
/// <b>Neden <c>notify-send</c>, D-Bus kutuphanesi degil:</b> tek bir ek NuGet bagimliligi
/// getirmeden ayni sonuc alinir; <c>libnotify-bin</c> masaustu kurulumlarinda zaten var
/// ve yoksa modul sessizce devre disi kalir. Servis bir systemd KULLANICI birimi oldugu
/// icin <c>DBUS_SESSION_BUS_ADDRESS</c> ortamda hazir gelir (bu makinede olculdu).
/// </para>
/// <para>
/// <b>Sessiz basarisizlik yasak</b> (spec §9 ruhu): gonderildiyse de gonderilemediyse de
/// loga bir satir duser. Windows tarafinda "balon kullanicinin bildirim ayarina takilirsa
/// sessizce kaybolur" pürüzü not edilmisti; ayni pürüz burada da var, o yuzden log
/// "gonderildi" der, "goruldu" demez.
/// </para>
/// </remarks>
public sealed class DesktopNotifier
{
    /// <summary>GNOME bildirimi bu ada gore <c>.desktop</c> girdisiyle eslestirir.</summary>
    const string DesktopEntry = "kontroxxl";

    readonly ILog _log;

    public DesktopNotifier(ILog log)
    {
        _log = log;
        Available = ProcessRunner.Exists("notify-send");

        if (!Available)
            _log.Info("notify-send bulunamadi; masaustu bildirimleri KAPALI " +
                      "(alarm yine LCD ticker'inda ve log'da gorunur).");
    }

    /// <summary>false ise <see cref="Notify"/> hicbir sey yapmaz.</summary>
    public bool Available { get; }

    /// <summary>
    /// Bir bildirim gonderir. Metin LCD'ye gitmedigi icin <c>LcdText.Sanitize</c>
    /// UYGULANMAZ — Turkce harfler oldugu gibi korunur.
    /// </summary>
    public void Notify(string title, string body)
    {
        if (!Available) return;
        if (string.IsNullOrWhiteSpace(title)) return;

        // Argumanlar tek tek veriliyor: alarm basligi NAS'tan gelir, icinde tirnak ya da
        // tire bulunabilir ve bir kabuk satirina gomulmemelidir.
        var args = new List<string>
        {
            "--app-name=KontroXXL",
            "--icon=dialog-warning",
            "--urgency=normal",
            "--expire-time=15000",
            "--hint=string:desktop-entry:" + DesktopEntry,
            title,
        };
        if (!string.IsNullOrEmpty(body)) args.Add(body);

        // Zaman asimi: bildirim sunucusu askida kalirsa NAS anket dongusu kilitlenmesin.
        string? result = ProcessRunner.Run("notify-send", args, timeoutMs: 3000);

        if (result is null) _log.Error("Masaustu bildirimi gonderilemedi: " + title);
        else _log.Info("Masaustu bildirimi gonderildi: " + title);
    }
}
