using System.Reflection;
using KontroXXL.Core.Ipc;
using KontroXXL.Linux.Services;
using KontroXXL.Shared.Configuration;
using Newtonsoft.Json.Linq;

namespace KontroXXL.Linux.Ipc;

/// <summary>
/// Servisin ic durumunu (<see cref="AppConfig"/> + <see cref="AppState"/> +
/// <see cref="LcdService"/>) protokolun <see cref="StateMessage"/>'ine cevirir.
/// </summary>
/// <remarks>
/// Tek yonlu ve yan etkisizdir: burada hicbir sey degistirilmez. Ayri bir sinif
/// olmasinin sebebi, soket sunucusunun yalnizca TASIMA ile ilgilenmesi.
/// </remarks>
public sealed class StateProjector
{
    readonly AppConfig _config;
    readonly AppState _state;
    readonly LcdService _lcd;
    readonly NasCoordinator _nas;

    public StateProjector(AppConfig config, AppState state, LcdService lcd, NasCoordinator nas)
    {
        _config = config;
        _state = state;
        _lcd = lcd;
        _nas = nas;
    }

    /// <summary>Servis surumu — arayuzun ust seridinde gosterilir.</summary>
    public static string ServiceVersion =>
        Assembly.GetEntryAssembly()?.GetName().Version?.ToString(3) ?? "0.0.0";

    public StateMessage Build()
    {
        var msg = new StateMessage { Timestamp = DateTimeOffset.Now.ToUnixTimeSeconds() };

        // A4: Last* alanlari arka plan dongulerinden yaziliyor; okurken ayni kilit.
        lock (_config.SyncRoot)
        {
            msg.Pc = new PcState
            {
                Cpu = _config.LastCpu,
                Ram = _config.LastRam,
                Ghz = _config.LastCpuFreq,
                NetMbps = _config.LastNetSpeed,
                Gpu = _config.LastGpu,
                GpuTemp = _config.LastGpuTemp,
                GpuFan = _config.LastGpuFan,
            };

            msg.Nas = new NasState
            {
                Online = _state.NasOnline,
                KeyUsable = _state.NasKeyUsable,
                Enabled = _config.EnableNasModule,
                Cpu = _config.LastNasCpu,
                Temp = _config.LastNasTemp,
                Rx = _config.LastNasRx,
                Tx = _config.LastNasTx,
                Load = _config.LastNasLoad,
                AlertCount = _config.LastNasAlerts,
                Uptime = _config.LastNasUptime ?? "",
                Memory = _config.LastNasMem ?? "",
            };

            msg.Config = new ConfigState
            {
                TruenasIp = _config.TruenasIp ?? "",
                // Anahtarin KENDISI asla hatta cikmaz; yalnizca var mi / okunabiliyor mu.
                HasKey = !string.IsNullOrEmpty(_config.TruenasApiKey),
                KeyUnreadable = _config.SecretUnreadable,
                ArduinoPort = _config.ArduinoPort ?? "",
                AutoDetectPort = _config.AutoDetectPort,
                Baud = _config.ArduinoBaud,
                LcdIntervalMs = _config.LcdIntervalMs,
                PcIntervalMs = _config.PcIntervalMs,
                NasIntervalMs = _config.NasIntervalMs,
                ConfigFlushIntervalMs = _config.ConfigFlushIntervalMs,
                NotifyOnNasAlerts = _config.NotifyOnNasAlerts,
                EnableNasModule = _config.EnableNasModule,
                EnableArduinoModule = _config.EnableArduinoModule,
                EnableShortcutsModule = _config.EnableShortcutsModule,
            };

            foreach (var s in _config.Shortcuts)
                msg.Config.Shortcuts.Add(new ShortcutState
                {
                    Name = s.Name ?? "",
                    Path = s.Path ?? "",
                    Arguments = s.Arguments ?? "",
                });

            // Uyari ve servis listeleri config onbellegindedir (Windows'ta oldugu gibi):
            // arayuz acilista bos ekran degil son bilinen tabloyu gorur.
            AddAlerts(msg.Nas, _config.LastNasAlertsJ);
            AddServices(msg.Nas, _config.LastNasServicesJ);
        }

        // Bu ikisi AppState'te ve TEK ATOMIK REFERANS olarak yayinlaniyor; kilit gerekmez.
        AddApps(msg.Nas, _state.Apps);
        AddPools(msg.Nas, _state.Pools);

        msg.Lcd = new LcdState
        {
            Connected = _lcd.IsSerialConnected,
            Port = _lcd.CurrentPort,
            Line0 = _lcd.CurrentLine0,
            Line1 = _lcd.CurrentLine1,
            Backlight = _lcd.BacklightOn,
        };

        return msg;
    }

    /// <summary>Bir NAS komutunun anlamli olup olmadigi — arayuz dugmeleri buna bakar.</summary>
    public bool NasUsable => _nas.Enabled;

    static void AddApps(NasState nas, JArray apps)
    {
        foreach (var a in apps)
        {
            string state = a["state"]?.ToString() ?? "";
            nas.Apps.Add(new AppItemState
            {
                Name = a["name"]?.ToString() ?? "",
                State = state,
                Running = state is "RUNNING" or "ACTIVE",
            });
        }
    }

    static void AddPools(NasState nas, JArray pools)
    {
        foreach (var p in pools)
            nas.Pools.Add(new PoolState
            {
                Name = p["name"]?.ToString() ?? "",
                UsedPercent = (int)(p["used"] ?? 0),
            });
    }

    static void AddAlerts(NasState nas, JArray? alerts)
    {
        if (alerts is null) return;

        foreach (var a in alerts)
        {
            // TrueNAS'ta gosterilecek metin "formatted"; eski yanitlarda "text",
            // o da yoksa alarm sinifi. TruenasClient.ToNasAlerts ile ayni sira.
            string text = (a["formatted"] ?? a["text"] ?? a["klass"])?.ToString() ?? "";
            nas.Alerts.Add(new AlertItemState
            {
                Id = a["id"]?.ToString() ?? "",
                Level = a["level"]?.ToString() ?? "",
                Text = text,
            });
        }
    }

    static void AddServices(NasState nas, JArray? services)
    {
        if (services is null) return;

        foreach (var s in services)
            nas.Services.Add(new ServiceItemState
            {
                Name = s["service"]?.ToString() ?? "",
                Running = s["state"]?.ToString() == "RUNNING",
            });
    }
}
