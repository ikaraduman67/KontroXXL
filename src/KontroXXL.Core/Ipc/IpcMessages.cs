using System.Text.Json.Serialization;

namespace KontroXXL.Core.Ipc;

/// <summary>Protokoldeki her mesajin ortak tabani. Ayirici alan <c>t</c>.</summary>
public abstract class IpcMessage
{
    [JsonPropertyName("t")] public string Type { get; set; } = "";
}

/// <summary>Baglanti kurulur kurulmaz sunucunun yolladigi ilk satir.</summary>
public sealed class HelloMessage : IpcMessage
{
    public HelloMessage() { Type = IpcProtocol.TypeHello; }

    /// <summary>Sunucunun konustugu protokol surumu.</summary>
    [JsonPropertyName("proto")] public int Protocol { get; set; } = IpcProtocol.Version;

    /// <summary>Servis surumu (gosterim icin; karar burada verilmez).</summary>
    [JsonPropertyName("service")] public string Service { get; set; } = "";
}

/// <summary>Arayuzden servise giden komut.</summary>
public sealed class CommandMessage : IpcMessage
{
    public CommandMessage() { Type = IpcProtocol.TypeCommand; }

    /// <summary>Cevabi eslestirmek icin istemcinin urettigi numara.</summary>
    [JsonPropertyName("id")] public long Id { get; set; }

    [JsonPropertyName("name")] public string Name { get; set; } = "";

    /// <summary>
    /// Yalnizca GONDERILEN anahtarlar uygulanir. <c>config.set</c>'in sozlesmesi budur:
    /// arayuzun elindeki bayat bir kopya, dokunmadigi bir ayari EZEMEZ.
    /// </summary>
    [JsonPropertyName("args")] public Dictionary<string, string> Args { get; set; } = new();
}

/// <summary>Bir komutun sonucu.</summary>
public sealed class AckMessage : IpcMessage
{
    public AckMessage() { Type = IpcProtocol.TypeAck; }

    [JsonPropertyName("id")] public long Id { get; set; }
    [JsonPropertyName("ok")] public bool Ok { get; set; }
    [JsonPropertyName("msg")] public string Message { get; set; } = "";
}

// ---------------------------------------------------------------------------
// Durum anlik goruntusu
// ---------------------------------------------------------------------------

/// <summary>PC telemetrisi.</summary>
public sealed class PcState
{
    [JsonPropertyName("cpu")] public int Cpu { get; set; }
    [JsonPropertyName("ram")] public int Ram { get; set; }
    [JsonPropertyName("ghz")] public double Ghz { get; set; }
    [JsonPropertyName("net")] public double NetMbps { get; set; }
    [JsonPropertyName("gpu")] public int Gpu { get; set; }
    [JsonPropertyName("gpuTemp")] public int GpuTemp { get; set; }
    [JsonPropertyName("gpuFan")] public int GpuFan { get; set; }
}

/// <summary>Bir NAS havuzu (ad + kullanim yuzdesi).</summary>
public sealed class PoolState
{
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("used")] public int UsedPercent { get; set; }
}

/// <summary>Bir NAS uygulamasi.</summary>
public sealed class AppItemState
{
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("state")] public string State { get; set; } = "";
    [JsonPropertyName("running")] public bool Running { get; set; }
}

/// <summary>Bir NAS servisi.</summary>
public sealed class ServiceItemState
{
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("running")] public bool Running { get; set; }
}

/// <summary>Bir NAS uyarisi.</summary>
public sealed class AlertItemState
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("level")] public string Level { get; set; } = "";
    [JsonPropertyName("text")] public string Text { get; set; } = "";
}

/// <summary>NAS tarafi.</summary>
public sealed class NasState
{
    [JsonPropertyName("online")] public bool Online { get; set; }

    /// <summary>Anahtar kullanilabilir mi. false ise NAS modulu hicbir istek atmaz.</summary>
    [JsonPropertyName("keyUsable")] public bool KeyUsable { get; set; }

    /// <summary>Modul config'te acik mi.</summary>
    [JsonPropertyName("enabled")] public bool Enabled { get; set; }

    [JsonPropertyName("cpu")] public int Cpu { get; set; }
    [JsonPropertyName("temp")] public int Temp { get; set; }
    [JsonPropertyName("rx")] public double Rx { get; set; }
    [JsonPropertyName("tx")] public double Tx { get; set; }
    [JsonPropertyName("load")] public double Load { get; set; }
    [JsonPropertyName("alertCount")] public int AlertCount { get; set; }
    [JsonPropertyName("uptime")] public string Uptime { get; set; } = "";
    [JsonPropertyName("memory")] public string Memory { get; set; } = "";

    [JsonPropertyName("pools")] public List<PoolState> Pools { get; set; } = new();
    [JsonPropertyName("apps")] public List<AppItemState> Apps { get; set; } = new();
    [JsonPropertyName("alerts")] public List<AlertItemState> Alerts { get; set; } = new();
    [JsonPropertyName("services")] public List<ServiceItemState> Services { get; set; } = new();
}

/// <summary>LCD'nin o anda gosterdigi sey ve seri baglantinin durumu.</summary>
public sealed class LcdState
{
    [JsonPropertyName("connected")] public bool Connected { get; set; }
    [JsonPropertyName("port")] public string Port { get; set; } = "";
    [JsonPropertyName("line0")] public string Line0 { get; set; } = "";
    [JsonPropertyName("line1")] public string Line1 { get; set; } = "";
    [JsonPropertyName("backlight")] public bool Backlight { get; set; }
}

/// <summary>Bir kisayol girdisi.</summary>
public sealed class ShortcutState
{
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("path")] public string Path { get; set; } = "";
    [JsonPropertyName("args")] public string Arguments { get; set; } = "";
}

/// <summary>Arayuzun duzenleyebildigi ayarlarin ANLIK hali.</summary>
/// <remarks>
/// Anahtarin kendisi ASLA gonderilmez; yalnizca "var mi" bilgisi (<see cref="HasKey"/>).
/// Arayuz anahtari okuyamaz, yalnizca yenisini yazabilir.
/// </remarks>
public sealed class ConfigState
{
    [JsonPropertyName("ip")] public string TruenasIp { get; set; } = "";
    [JsonPropertyName("hasKey")] public bool HasKey { get; set; }

    /// <summary>Kayitli anahtar bu makinede cozulemedi (ornegin Windows DPAPI blob'u).</summary>
    [JsonPropertyName("keyUnreadable")] public bool KeyUnreadable { get; set; }

    [JsonPropertyName("arduinoPort")] public string ArduinoPort { get; set; } = "";
    [JsonPropertyName("autoDetect")] public bool AutoDetectPort { get; set; }
    [JsonPropertyName("baud")] public int Baud { get; set; }

    [JsonPropertyName("lcdMs")] public int LcdIntervalMs { get; set; }
    [JsonPropertyName("pcMs")] public int PcIntervalMs { get; set; }
    [JsonPropertyName("nasMs")] public int NasIntervalMs { get; set; }
    [JsonPropertyName("flushMs")] public int ConfigFlushIntervalMs { get; set; }

    [JsonPropertyName("notify")] public bool NotifyOnNasAlerts { get; set; }
    [JsonPropertyName("nasModule")] public bool EnableNasModule { get; set; }
    [JsonPropertyName("arduinoModule")] public bool EnableArduinoModule { get; set; }
    [JsonPropertyName("shortcutModule")] public bool EnableShortcutsModule { get; set; }

    [JsonPropertyName("shortcuts")] public List<ShortcutState> Shortcuts { get; set; } = new();
}

/// <summary>Dunyanin tam anlik goruntusu. Baglaninca bir kez, sonra periyodik.</summary>
public sealed class StateMessage : IpcMessage
{
    public StateMessage() { Type = IpcProtocol.TypeState; }

    /// <summary>Unix zaman damgasi (saniye). Arayuz "veri bayat mi" diye bakar.</summary>
    [JsonPropertyName("ts")] public long Timestamp { get; set; }

    [JsonPropertyName("pc")] public PcState Pc { get; set; } = new();
    [JsonPropertyName("nas")] public NasState Nas { get; set; } = new();
    [JsonPropertyName("lcd")] public LcdState Lcd { get; set; } = new();
    [JsonPropertyName("cfg")] public ConfigState Config { get; set; } = new();
}
