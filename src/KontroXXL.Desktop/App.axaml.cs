using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using KontroXXL.Core.Ipc;
using KontroXXL.Desktop.Services;
using KontroXXL.Desktop.ViewModels;
using KontroXXL.Desktop.Views;

namespace KontroXXL.Desktop;

public partial class App : Application
{
    IpcClient? _client;
    MainWindow? _window;
    MainViewModel? _model;

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            // Pencere kapatilinca uygulama OLMEZ: tepsi ikonundan geri acilir.
            desktop.ShutdownMode = Avalonia.Controls.ShutdownMode.OnExplicitShutdown;

            _client = new IpcClient();
            _model = new MainViewModel(_client, ConfirmAsync);

            // Soket olaylari kendi gorevinde tetikleniyor; arayuze buradan geciyoruz.
            _client.StateReceived += s => Dispatcher.UIThread.Post(() => _model.Apply(s));
            _client.ConnectionChanged += c => Dispatcher.UIThread.Post(() => _model.SetConnected(c));
            _client.HelloReceived += h => Dispatcher.UIThread.Post(() => _model.SetHello(h));
            _client.Start();

            _window = new MainWindow { DataContext = _model };
            _window.Closing += (_, e) => { e.Cancel = true; _window.Hide(); };

            if (!StartHidden || ScreenshotPath is not null) _window.Show();

            if (ScreenshotPath is not null) ScheduleScreenshot(desktop, ScreenshotPath);

            desktop.Exit += async (_, _) =>
            {
                if (_client is not null) await _client.DisposeAsync();
            };
        }

        base.OnFrameworkInitializationCompleted();
    }

    /// <summary>Otomatik baslatmada pencere acilmaz, yalnizca tepsi ikonu gorunur.</summary>
    public static bool StartHidden { get; set; }

    /// <summary>Teshis: doluysa pencere cizildikten sonra PNG yazilir ve cikilir.</summary>
    public static string? ScreenshotPath { get; set; }

    /// <summary>Teshis: yakalanacak sayfa (pc/nas/apps/quick/settings).</summary>
    public static string? ScreenshotPage { get; set; }

    /// <summary>
    /// Pencere gorundukten ve servisten birkac kare geldikten SONRA yakalar. Hemen
    /// yakalamak bos bir iskelet uretirdi: ilk durum karesi soketten gelene kadar
    /// ekranda sifirlar durur.
    /// </summary>
    void ScheduleScreenshot(IClassicDesktopStyleApplicationLifetime desktop, string path)
    {
        if (_model is not null && ScreenshotPage is not null)
            _model.Page = ScreenshotPage.ToLowerInvariant() switch
            {
                "nas" => DesktopPage.Nas,
                "apps" => DesktopPage.Apps,
                "quick" => DesktopPage.Quick,
                "settings" => DesktopPage.Settings,
                _ => DesktopPage.Pc,
            };

        DispatcherTimer.RunOnce(() =>
        {
            bool ok = _window is not null && Views.Screenshot.Capture(_window, path);
            desktop.Shutdown(ok ? 0 : 1);
        }, TimeSpan.FromSeconds(5));
    }

    Task<bool> ConfirmAsync(string question) =>
        _window is null ? Task.FromResult(false) : ConfirmDialog.ShowAsync(_window, question);

    void OnTrayClicked(object? sender, EventArgs e) => ShowWindow();
    void OnTrayOpen(object? sender, EventArgs e) => ShowWindow();

    void OnTrayReload(object? sender, EventArgs e) =>
        _ = _client?.SendAsync(IpcProtocol.CmdConfigReload);

    void OnTrayExit(object? sender, EventArgs e)
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            desktop.Shutdown();
    }

    void ShowWindow()
    {
        if (_window is null) return;
        _window.Show();
        _window.WindowState = Avalonia.Controls.WindowState.Normal;
        _window.Activate();
    }
}
