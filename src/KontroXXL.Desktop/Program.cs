using Avalonia;
using KontroXXL.Desktop.Views;

namespace KontroXXL.Desktop;

// =============================================================================
// KontroXXL — masaustu arayuzu (Faz L2)
//
// Servise $XDG_RUNTIME_DIR/kontroxxl.sock uzerinden baglanir. Seri porta ve
// config.json'a DOKUNMAZ: LCD'nin ve yapilandirmanin tek sahibi servistir.
// Servis kapaliyken de acilir, "servis calismiyor" durumunu gosterir.
// =============================================================================
internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        // TESHIS: uygulamayi normal acar, birkac saniye CANLI veri bekler, pencereyi
        // PNG'ye yazar ve ciker. Bu makinede hicbir ekran goruntusu araci yok
        // (gnome-screenshot/grim/import/xwd), o yuzden kanit uygulamanin KENDI
        // ciziminden aliniyor — ayrintisi Screenshot sinifinda.
        int shot = Array.IndexOf(args, "--screenshot");
        if (shot >= 0 && shot + 1 < args.Length) App.ScreenshotPath = args[shot + 1];

        // Hangi sayfa yakalanacak: --page nas|apps|quick|settings (varsayilan pc).
        int page = Array.IndexOf(args, "--page");
        if (page >= 0 && page + 1 < args.Length) App.ScreenshotPage = args[page + 1];

        // Otomatik baslatmada (autostart) yalnizca tepsi ikonu gorunur.
        App.StartHidden = args.Contains("--tray");

        return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
                  .UsePlatformDetect()
                  .WithInterFont()
                  .LogToTrace();
}
