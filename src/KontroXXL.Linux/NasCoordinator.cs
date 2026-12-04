using KontroXXL.Core.Diagnostics;
using KontroXXL.Core.Logging;
using KontroXXL.Core.Security;
using KontroXXL.Linux.Platform;
using KontroXXL.Shared.Configuration;
using KontroXXL.Shared.Nas;

namespace KontroXXL.Linux;

/// <summary>
/// NAS tarafinin tek sahibi: anket, menu listeleri, komutlar ve alarm karari.
/// </summary>
/// <remarks>
/// F4-5 dersi burada da gecerli: anahtar yok ya da bozuksa NAS modulu KENDI ICINDE
/// susar — hicbir istek atilmaz. Eskiden bu durum sessiz bir 401 dongusune
/// donusuyordu ve log'u dolduruyordu.
/// </remarks>
public sealed class NasCoordinator : IDisposable
{
    readonly AppConfig _config;
    readonly AppState _state;
    readonly ILog _log;
    readonly DesktopNotifier _notifier;
    readonly ITruenasClient _client;

    readonly AlertNotificationOptions _alertOptions = new();
    AlertNotificationState _alertState = AlertNotificationState.Initial;

    int _syncing;   // 0/1, Interlocked ile

    /// <summary>Yeni alarm dogdugunda LCD ticker metni. LCD dongusu abone olur.</summary>
    public Action<string>? AlertTicker { get; set; }

    public NasCoordinator(AppConfig config, AppState state, DesktopNotifier notifier, ILog log)
    {
        _config = config;
        _state = state;
        _notifier = notifier;
        _log = log;
        _client = TruenasClientFactory.Create(config.UseLegacyRestApi, () => _config.TruenasIp, log);
    }

    /// <summary>Anahtari degerlendirip uygular; NAS'in konusup konusmayacagini belirler.</summary>
    public void ApplyApiKey()
    {
        var evaluation = ApiKeyPolicy.Evaluate(_config.TruenasApiKey);

        if (evaluation.Status == ApiKeyStatus.Repaired)
        {
            lock (_config.SyncRoot) { _config.TruenasApiKey = evaluation.Key; }
            _config.MarkDirty();
        }

        _state.NasKeyUsable = evaluation.IsUsable;
        _client.SetApiKey(evaluation.IsUsable ? evaluation.Key : null);

        if (evaluation.Message.Length > 0) _log.Info(evaluation.Message);
        if (_config.SecretUnreadable)
            _log.Info("Kayitli API anahtari bu makinede cozulemedi — deger KORUNDU, " +
                      "NAS modulu susuyor. Yeni anahtar: KontroXXL.Linux --set-api-key");
    }

    /// <summary>NAS'a istek atmanin anlamli oldugu durum.</summary>
    public bool Enabled =>
        _config.EnableNasModule && _state.NasKeyUsable && !string.IsNullOrEmpty(_config.TruenasIp);

    public async Task PollAsync()
    {
        if (!Enabled) return;

        var snap = await _client.PollAsync();
        bool conn = snap is not null;

        if (conn)
        {
            _state.Services = snap!.Services;

            var decision = AlertNotificationPolicy.Decide(
                _alertState, TruenasClient.ToNasAlerts(snap.Alerts), _alertOptions, DateTimeOffset.Now);
            _alertState = decision.NextState;

            if (decision.ShouldNotify)
            {
                _log.Info($"LCD ticker tetiklendi: {decision.NewAlertCount} yeni uyari.");
                AlertTicker?.Invoke($"! YENI ALARM: {decision.NewAlertCount} uyari !  ");

                // F4-1'in Linux karsiligi: Windows tepsi balonu yerine masaustu bildirimi.
                // Ayni ayar (NotifyOnNasAlerts) her iki platformda da gecerli; kapaliysa
                // LCD ticker'i yine calisir, yalnizca masaustu bildirimi susar.
                if (_config.NotifyOnNasAlerts) _notifier.Notify(decision.Title, decision.Body);
                else _log.Debug("NotifyOnNasAlerts kapali; masaustu bildirimi atlandi.");
            }
        }

        if (conn && !_state.NasOnline)
        {
            _log.Info("NAS baglantisi saglandi, menu listeleri tazeleniyor.");
            await RefreshCatalogAsync();
        }
        _state.NasOnline = conn;
        if (!conn) return;

        lock (_config.SyncRoot)
        {
            _config.LastNasCpu = snap!.Cpu; _config.LastNasTemp = snap.Temp;
            _config.LastNasRx = snap.Rx; _config.LastNasTx = snap.Tx;
            _config.LastNasLoad = snap.Load; _config.LastNasAlerts = snap.AlertCount;
            _config.LastNasUptime = snap.Uptime; _config.LastNasMem = snap.Memory;
            _config.LastNasServicesJ = snap.Services; _config.LastNasAlertsJ = snap.Alerts;
            _config.LastPools = snap.Pools; _config.LastNasAppsJ = _state.Apps;
            _config.MarkDirty();
        }
    }

    /// <summary>Uygulama ve havuz listelerini tazeler. Es zamanli cagrilar yutulur.</summary>
    public async Task RefreshCatalogAsync()
    {
        if (!Enabled) return;
        if (Interlocked.Exchange(ref _syncing, 1) == 1) return;

        try
        {
            var catalog = await _client.FetchCatalogAsync();
            if (catalog is not null)
            {
                _state.Apps = catalog.Apps;
                _state.Pools = catalog.Pools;
                _log.Debug($"Menu listeleri tazelendi: {catalog.Apps.Count} uygulama, {catalog.Pools.Count} havuz.");
            }
        }
        finally { Interlocked.Exchange(ref _syncing, 0); }
    }

    /// <summary>LCD'den uygulama baslat/durdur: durumuna gore tersine cevirir.</summary>
    public async Task ToggleAppAsync(int index)
    {
        if (!Enabled) return;

        var apps = _state.Apps;
        if (index < 0 || index >= apps.Count) return;

        string name = apps[index]["name"]?.ToString() ?? "";
        string state = apps[index]["state"]?.ToString() ?? "";
        string action = (state == "RUNNING" || state == "ACTIVE") ? "STOP" : "START";

        await AppActionAsync(name, action);
    }

    /// <summary>
    /// Adi verilen uygulamaya acik bir eylem uygular (arayuzun START/STOP/RESTART
    /// dugmeleri). Encoder'dan gelen <see cref="ToggleAppAsync"/> de buraya duser —
    /// iki giris yolu icin tek kod.
    /// </summary>
    public async Task AppActionAsync(string name, string action)
    {
        if (!Enabled || string.IsNullOrEmpty(name)) return;

        await _client.AppActionAsync(name, action);

        // NAS durumu hemen degismiyor; bir saniye bekleyip listeyi tazeliyoruz ki
        // ekranda eski durum yaziyor gibi gorunmesin.
        await Task.Delay(1000);
        await RefreshCatalogAsync();
    }

    public Task PowerAsync(string action) => Enabled ? _client.PowerAsync(action) : Task.CompletedTask;

    public void Dispose() => _client.Dispose();
}
