using KontroXXL.Core.Ipc;

namespace KontroXXL.Core.Tests.Ipc;

public class IpcCodecTests
{
    static StateMessage SampleState() => new()
    {
        Timestamp = 1_700_000_000,
        Pc = new PcState { Cpu = 42, Ram = 61, Ghz = 4.65, NetMbps = 12.5, Gpu = 7, GpuTemp = 37, GpuFan = 43 },
        Nas = new NasState
        {
            Online = true, KeyUsable = true, Enabled = true,
            Cpu = 6, Temp = 48, Rx = 1.5, Tx = 0.25, Load = 0.87,
            AlertCount = 2, Uptime = "4d 20h 52m", Memory = "24,3/31,2GB",
            Pools = { new PoolState { Name = "NasServer", UsedPercent = 75 },
                      new PoolState { Name = "ssd-app", UsedPercent = 46 } },
            Apps = { new AppItemState { Name = "plex", State = "RUNNING", Running = true } },
            Alerts = { new AlertItemState { Id = "a1", Level = "CRITICAL", Text = "Havuz doldu" } },
            Services = { new ServiceItemState { Name = "smb", Running = true } },
        },
        Lcd = new LcdState
        {
            Connected = true, Port = "/dev/serial/by-id/usb-1a86_USB2.0-Serial-if00-port0",
            Line0 = "CPU:42%    4.65G", Line1 = "RAM:61%    12:05", Backlight = true,
        },
        Config = new ConfigState
        {
            TruenasIp = "192.168.50.163", HasKey = true, KeyUnreadable = false,
            ArduinoPort = "/dev/ttyUSB0", AutoDetectPort = true, Baud = 115200,
            LcdIntervalMs = 200, PcIntervalMs = 1000, NasIntervalMs = 5000,
            ConfigFlushIntervalMs = 30000,
            NotifyOnNasAlerts = true, EnableNasModule = true,
            EnableArduinoModule = true, EnableShortcutsModule = false,
            Shortcuts = { new ShortcutState { Name = "Obsidian", Path = "flatpak run md.obsidian.Obsidian", Arguments = "" } },
        },
    };

    [Fact]
    public void State_survives_a_round_trip()
    {
        var decoded = Assert.IsType<StateMessage>(IpcCodec.Decode(IpcCodec.Encode(SampleState())));
        var expected = SampleState();

        Assert.Equal(IpcProtocol.TypeState, decoded.Type);
        Assert.Equal(expected.Timestamp, decoded.Timestamp);
        Assert.Equal(expected.Pc.Cpu, decoded.Pc.Cpu);
        Assert.Equal(expected.Pc.Ghz, decoded.Pc.Ghz);
        Assert.Equal(expected.Nas.Uptime, decoded.Nas.Uptime);
        Assert.Equal(expected.Nas.Memory, decoded.Nas.Memory);
        Assert.Equal(2, decoded.Nas.Pools.Count);
        Assert.Equal("ssd-app", decoded.Nas.Pools[1].Name);
        Assert.Equal(46, decoded.Nas.Pools[1].UsedPercent);
        Assert.True(decoded.Nas.Apps[0].Running);
        Assert.Equal("CRITICAL", decoded.Nas.Alerts[0].Level);
        Assert.Equal("smb", decoded.Nas.Services[0].Name);
        Assert.Equal(expected.Lcd.Line0, decoded.Lcd.Line0);
        Assert.Equal(expected.Lcd.Port, decoded.Lcd.Port);
        Assert.Equal("192.168.50.163", decoded.Config.TruenasIp);
        Assert.True(decoded.Config.HasKey);
        Assert.False(decoded.Config.EnableShortcutsModule);
        Assert.Equal(30000, decoded.Config.ConfigFlushIntervalMs);
        Assert.Equal("Obsidian", decoded.Config.Shortcuts[0].Name);
    }

    [Fact]
    public void Command_survives_a_round_trip()
    {
        var cmd = new CommandMessage
        {
            Id = 7,
            Name = IpcProtocol.CmdAppStart,
            Args = { [IpcProtocol.ArgName] = "plex" },
        };

        var decoded = Assert.IsType<CommandMessage>(IpcCodec.Decode(IpcCodec.Encode(cmd)));
        Assert.Equal(7, decoded.Id);
        Assert.Equal(IpcProtocol.CmdAppStart, decoded.Name);
        Assert.Equal("plex", decoded.Args[IpcProtocol.ArgName]);
    }

    [Fact]
    public void Ack_and_hello_survive_a_round_trip()
    {
        var ack = Assert.IsType<AckMessage>(IpcCodec.Decode(
            IpcCodec.Encode(new AckMessage { Id = 3, Ok = false, Message = "bilinmeyen komut" })));
        Assert.Equal(3, ack.Id);
        Assert.False(ack.Ok);
        Assert.Equal("bilinmeyen komut", ack.Message);

        var hello = Assert.IsType<HelloMessage>(IpcCodec.Decode(
            IpcCodec.Encode(new HelloMessage { Service = "2.2.2" })));
        Assert.Equal(IpcProtocol.Version, hello.Protocol);
        Assert.Equal("2.2.2", hello.Service);
    }

    /// <summary>
    /// Cerceve guvenligi: alarm govdesi cok satirlidir. Kodlanan satirin ICINDE gercek
    /// bir satir sonu bulunursa karsi taraf mesaji ikiye boler ve ikisi de cozulemez.
    /// </summary>
    [Fact]
    public void Encoded_line_never_contains_a_raw_newline()
    {
        var ack = new AckMessage
        {
            Id = 1, Ok = true,
            Message = "Havuz doldu\nSicaklik yuksek\r\n... ve 2 tane daha",
        };

        string line = IpcCodec.Encode(ack);
        Assert.DoesNotContain("\n", line);
        Assert.DoesNotContain("\r", line);

        var decoded = Assert.IsType<AckMessage>(IpcCodec.Decode(line));
        Assert.Equal(ack.Message, decoded.Message);
    }

    [Fact]
    public void Turkish_characters_survive_unescaped()
    {
        var ack = new AckMessage { Id = 1, Ok = true, Message = "Şığüöç — başlıksız uyarı" };
        string line = IpcCodec.Encode(ack);

        Assert.Contains("başlıksız", line);          // \u kacisi YOK
        Assert.Equal(ack.Message, ((AckMessage)IpcCodec.Decode(line)!).Message);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("bu json degil")]
    [InlineData("{")]
    [InlineData("[1,2,3]")]
    [InlineData("\"sadece bir dize\"")]
    [InlineData("{\"id\":1}")]                       // t alani yok
    [InlineData("{\"t\":42}")]                       // t dize degil
    [InlineData("{\"t\":\"gelecekten-bir-tip\"}")]   // bilinmeyen tip
    public void Undecodable_lines_return_null_without_throwing(string? line)
        => Assert.Null(IpcCodec.Decode(line));

    /// <summary>
    /// Ileri uyumluluk: yeni bir servis surumunun ekledigi alanlar eski arayuzu
    /// dusurmemeli, yalnizca yok sayilmali.
    /// </summary>
    [Fact]
    public void Unknown_fields_are_ignored_not_fatal()
    {
        string line = "{\"t\":\"state\",\"ts\":5,\"gelecek\":{\"x\":1},\"pc\":{\"cpu\":9,\"yeni\":true}}";

        var decoded = Assert.IsType<StateMessage>(IpcCodec.Decode(line));
        Assert.Equal(5, decoded.Timestamp);
        Assert.Equal(9, decoded.Pc.Cpu);
    }

    /// <summary>Eksik alt nesneler null degil, bos varsayilan olmali — arayuz null kontrol etmesin.</summary>
    [Fact]
    public void Missing_sections_decode_to_empty_defaults()
    {
        var decoded = Assert.IsType<StateMessage>(IpcCodec.Decode("{\"t\":\"state\"}"));

        Assert.NotNull(decoded.Pc);
        Assert.NotNull(decoded.Nas);
        Assert.NotNull(decoded.Lcd);
        Assert.NotNull(decoded.Config);
        Assert.Empty(decoded.Nas.Pools);
        Assert.Empty(decoded.Config.Shortcuts);
    }

    [Fact]
    public void Line_limit_is_measured_in_utf8_bytes()
    {
        Assert.True(IpcCodec.FitsLineLimit("kisa"));
        Assert.False(IpcCodec.FitsLineLimit(new string('x', IpcProtocol.MaxLineBytes + 1)));

        // Turkce harf 2 bayt: yarisi kadar karakter siniri doldurur.
        Assert.False(IpcCodec.FitsLineLimit(new string('ş', IpcProtocol.MaxLineBytes / 2 + 1)));
    }

    [Fact]
    public void Encoding_a_null_message_is_not_fatal()
        => Assert.Equal("", IpcCodec.Encode(null!));
}
