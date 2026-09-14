using KontroXXL.Core.Configuration;
using KontroXXL.Core.Logging;
using KontroXXL.Core.Security;
using KontroXXL.Linux;
using KontroXXL.Linux.Platform;
using KontroXXL.Linux.Services;
using KontroXXL.Shared.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

// =============================================================================
// KontroXXL — bassiz Linux servisi (Faz L1)
//
// Windows tepsi uygulamasindaki dort zamanlayici dongusunun karsiligi dort
// BackgroundService'tir: PC telemetrisi, NAS anketi, LCD cizimi (seri okuma
// dahil) ve config flush. Besincisi uyku/uyanma sinyalini dinler.
//
// Bicimlendirme, menu durum makinesi, alarm politikasi, seri yeniden baglanma
// ritmi ve ayristiricilarin TAMAMI KontroXXL.Core'dadir — burada kopyasi yoktur.
// =============================================================================

var paths = AppPaths.ForCurrentUser();
Directory.CreateDirectory(paths.Root);
Directory.CreateDirectory(paths.StateRoot);

// A6/Faz 2 gocu: exe'nin yanindaki eski config.json bir KEZ tasinir. Idempotent:
// hedef zaten varsa dokunmaz, yani kullanicinin yeni ayarlari ezilmez.
string legacyConfig = Path.Combine(AppContext.BaseDirectory, "config.json");
bool migrated = ConfigMigrator.MigrateIfNeeded(legacyConfig, paths.ConfigFile);

ILog log;
try { log = new ConsoleTeeLog(new RollingFileLogger(paths.LogFile, KontroXXL.Core.Logging.LogLevel.Info)); }
catch { log = NullLog.Instance; }

log.Info("KontroXXL Linux servisi baslatiliyor.");
log.Info($"config: {paths.ConfigFile}");
log.Info($"log   : {paths.LogFile}");
if (migrated) log.Info("Eski config.json goc ettirildi.");

var config = AppConfig.Load(paths.ConfigFile);
if (migrated)
{
    lock (config.SyncRoot) { config.SchemaVersion = 3; }
    config.MarkDirty();
}

if (config.LoadFailed)
{
    // C-1: okunamayan dosyanin uzerine OTOMATIK yazmayiz. Kullaniciyi bilgilendir.
    log.Error("config.json okunamadi; varsayilanlarla devam ediliyor ve " +
              "dosyanin UZERINE YAZILMAYACAK. Dosyayi duzeltip servisi yeniden baslatin.");
}

var secrets = new LinuxSecretProtector(paths.SecretFile, log);
if (config.UnprotectSecrets(secrets))
{
    config.MarkDirty();
    log.Info("API anahtari guvenli depoya tasindi (goc).");
}

// --- Tek seferlik komut: anahtari stdin'den al ve sakla ------------------------
if (args.Contains("--set-api-key"))
    return SetApiKey(config, secrets, log);

// TESHIS: bildirim ucunun GERCEKTEN calistigini gostermek icin. Uretim davranisini
// degistirmez; yalnizca bu bayrak verildiginde tek bir bildirim gonderir ve ciker.
if (args.Contains("--notify-test"))
{
    var probe = new DesktopNotifier(log);
    if (!probe.Available) { Console.Error.WriteLine("notify-send yok."); return 1; }
    probe.Notify("KontroXXL: bildirim testi",
                 "Bunu gorduyseniz NAS alarm bildirimleri calisiyor demektir.");
    return 0;
}

if (args.Contains("--where"))
{
    Console.WriteLine($"config : {paths.ConfigFile}");
    Console.WriteLine($"log    : {paths.LogFile}");
    Console.WriteLine($"sir    : {(secrets.UsesKeyring ? "secret-tool (libsecret)" : paths.SecretFile + " (0600)")}");
    Console.WriteLine($"seri   : {LinuxPortDiscovery.Resolve(config.ArduinoPort) ?? "(bulunamadi)"}");
    return 0;
}

// --- Servisler ---------------------------------------------------------------
var state = new AppState();
var notifier = new DesktopNotifier(log);
var inhibitor = new SleepInhibitor(log);
var nas = new NasCoordinator(config, state, notifier, log);
nas.ApplyApiKey();

var builder = Host.CreateApplicationBuilder(args);

// Framework'un kendi log'u sessiz kalsin: bizim tek log kanalimiz ILog.
builder.Logging.ClearProviders();
builder.Logging.SetMinimumLevel(Microsoft.Extensions.Logging.LogLevel.Warning);

builder.Services.AddSingleton(config);
builder.Services.AddSingleton(state);
builder.Services.AddSingleton(log);
builder.Services.AddSingleton(nas);
builder.Services.AddSingleton(notifier);
builder.Services.AddSingleton(inhibitor);
builder.Services.AddSingleton(new LinuxTelemetry(log));
builder.Services.AddSingleton(new ShellShortcutRunner(log));
builder.Services.AddSingleton<ISecretProtector>(secrets);
builder.Services.AddSingleton<KontroXXL.Linux.Ipc.StateProjector>();
builder.Services.AddSingleton<KontroXXL.Linux.Ipc.CommandHandler>();

// LcdService hem barindirilan servis hem de uyku izleyicinin bagimliligi:
// TEK ORNEK olmali, yoksa iki ayri seri baglanti acilir.
builder.Services.AddSingleton<LcdService>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<LcdService>());
builder.Services.AddHostedService<PcTelemetryService>();
builder.Services.AddHostedService<NasPollService>();
builder.Services.AddHostedService<ConfigFlushService>();
builder.Services.AddHostedService<SleepWatchService>();
builder.Services.AddHostedService<IpcServerService>();

var host = builder.Build();

// SIGTERM/SIGINT: generic host bunlari zaten ApplicationStopping'e cevirir.
// LcdService.StopAsync vedayi gonderip portu birakir, ConfigFlushService son
// yazimi yapar. Burada yalnizca kapanisi loga dusuruyoruz.
host.Services.GetRequiredService<Microsoft.Extensions.Hosting.IHostApplicationLifetime>()
    .ApplicationStopping.Register(() => log.Info("Kapanma sinyali alindi."));

try
{
    await host.RunAsync();
}
finally
{
    nas.Dispose();
    inhibitor.Dispose();   // asili kalmis bir uyku kilidi birakilmasin
    log.Info("KontroXXL Linux servisi durdu.");
    (log as IDisposable)?.Dispose();
}

return 0;

// -----------------------------------------------------------------------------

static int SetApiKey(AppConfig config, ISecretProtector secrets, ILog log)
{
    Console.Error.WriteLine("TrueNAS API anahtarini yapistirip Enter'a basin (ekranda gorunur):");
    string? entered = Console.ReadLine();

    var evaluation = ApiKeyPolicy.Evaluate(entered);
    if (!evaluation.IsUsable)
    {
        Console.Error.WriteLine(evaluation.Message);
        return 1;
    }

    lock (config.SyncRoot) { config.TruenasApiKey = evaluation.Key; }

    var result = config.ApplyProtection(secrets);
    if (result == SecretApplyResult.Failed)
    {
        // Faz 2 kurali: sifreleme basarisizsa ESKI deger korunur, uzerine bos yazilmaz.
        Console.Error.WriteLine("Anahtar guvenli depoya yazilamadi; ONCEKI deger korundu.");
        return 1;
    }

    config.MarkDirty();
    try { config.Save(); }
    catch (Exception ex) { Console.Error.WriteLine("config.json yazilamadi: " + ex.Message); return 1; }

    if (evaluation.Status == ApiKeyStatus.Repaired) Console.Error.WriteLine(ApiKeyPolicy.RepairedMessage);
    Console.Error.WriteLine("Anahtar kaydedildi.");
    log.Info("TrueNAS API anahtari elle guncellendi.");
    return 0;
}
