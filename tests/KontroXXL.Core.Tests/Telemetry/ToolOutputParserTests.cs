using KontroXXL.Core.Telemetry;
using Xunit;

namespace KontroXXL.Core.Tests.Telemetry;

public class NvidiaSmiParserTests
{
    [Fact]
    public void Parses_the_real_three_column_output()
    {
        // `nvidia-smi --query-gpu=utilization.gpu,temperature.gpu,fan.speed
        //  --format=csv,noheader,nounits` bu makinede (RTX 2060) tam olarak bunu veriyor.
        Assert.True(NvidiaSmiParser.TryParse("0, 36, 43\n", out var g));
        Assert.Equal(0, g.Utilization);
        Assert.Equal(36, g.Temperature);
        Assert.Equal(43, g.FanSpeed);
    }

    [Fact]
    public void Accepts_two_columns_and_reports_no_fan()
    {
        // Fansiz/laptop GPU'larinda ucuncu sutun hic gelmez. Windows tarafinin
        // davranisi birebir korunuyor: fan = 0, okuma yine gecerli.
        Assert.True(NvidiaSmiParser.TryParse("17, 55", out var g));
        Assert.Equal(17, g.Utilization);
        Assert.Equal(55, g.Temperature);
        Assert.Equal(0, g.FanSpeed);
    }

    [Fact]
    public void Treats_not_available_fields_as_zero_without_failing_the_whole_read()
    {
        // Yakaladigi hata: "[N/A]" alanini int.Parse'a vermek. Windows'ta bu, tum
        // okumayi try/catch'e dusurup GPU'yu sonsuza dek onbellekteki eski degerde birakirdi.
        Assert.True(NvidiaSmiParser.TryParse("12, 61, [N/A]", out var g));
        Assert.Equal(12, g.Utilization);
        Assert.Equal(61, g.Temperature);
        Assert.Equal(0, g.FanSpeed);
    }

    [Fact]
    public void Uses_the_first_gpu_when_several_are_present()
    {
        Assert.True(NvidiaSmiParser.TryParse("31, 70, 55\n88, 80, 90\n", out var g));
        Assert.Equal(31, g.Utilization);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   \n  ")]
    [InlineData("NVIDIA-SMI has failed because it couldn't communicate with the driver")]
    public void Rejects_output_that_is_not_a_csv_row(string cikti)
    {
        // NVIDIA surucusu yoksa komut duz metin hata basar; bunu "%0 GPU" diye
        // gostermek yerine okuma BASARISIZ sayilir, cagiran eski degeri korur.
        Assert.False(NvidiaSmiParser.TryParse(cikti, out _));
    }
}

public class WpctlVolumeParserTests
{
    [Fact]
    public void Parses_the_real_wpctl_output()
    {
        // `wpctl get-volume @DEFAULT_AUDIO_SINK@` -> "Volume: 0.81"
        Assert.True(WpctlVolumeParser.TryParse("Volume: 0.81\n", out int yuzde, out bool sessiz));
        Assert.Equal(81, yuzde);
        Assert.False(sessiz);
    }

    [Fact]
    public void Detects_the_muted_marker()
    {
        Assert.True(WpctlVolumeParser.TryParse("Volume: 0.35 [MUTED]", out int yuzde, out bool sessiz));
        Assert.Equal(35, yuzde);
        Assert.True(sessiz);
    }

    [Fact]
    public void Parses_with_invariant_culture_not_the_machine_locale()
    {
        // Yakaladigi hata (BU makinede gercek): yerel ayar tr-TR, ondalik ayirici virgul.
        // Kultur duyarli Parse "0.81"i 81 olarak okur -> yuzde 8100, bar hep dolu.
        var onceki = System.Threading.Thread.CurrentThread.CurrentCulture;
        try
        {
            System.Threading.Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo("tr-TR");
            Assert.True(WpctlVolumeParser.TryParse("Volume: 0.81", out int yuzde, out _));
            Assert.Equal(81, yuzde);
        }
        finally { System.Threading.Thread.CurrentThread.CurrentCulture = onceki; }
    }

    [Fact]
    public void Clamps_boost_above_one_hundred_percent()
    {
        // PipeWire 1.0'in uzerine cikabilir; LCD bari 0-100 bekliyor.
        Assert.True(WpctlVolumeParser.TryParse("Volume: 1.40", out int yuzde, out _));
        Assert.Equal(100, yuzde);
    }

    [Theory]
    [InlineData("")]
    [InlineData("Node 52 not found")]
    [InlineData("Volume: abc")]
    public void Rejects_unusable_output(string cikti)
    {
        Assert.False(WpctlVolumeParser.TryParse(cikti, out _, out _));
    }

    [Fact]
    public void Formats_the_set_volume_argument_invariantly()
    {
        // wpctl set-volume noktali ondalik bekler; tr-TR'de "0,81" yazarsak komut reddedilir.
        var onceki = System.Threading.Thread.CurrentThread.CurrentCulture;
        try
        {
            System.Threading.Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo("tr-TR");
            Assert.Equal("0.81", WpctlVolumeParser.FormatVolumeArgument(81));
            Assert.Equal("0.00", WpctlVolumeParser.FormatVolumeArgument(-5));
            Assert.Equal("1.00", WpctlVolumeParser.FormatVolumeArgument(140));
        }
        finally { System.Threading.Thread.CurrentThread.CurrentCulture = onceki; }
    }
}

public class NetworkThroughputTests
{
    static readonly DateTimeOffset T0 = new(2026, 9, 14, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Converts_a_byte_delta_into_megabits_per_second()
    {
        // 1 saniyede 1_000_000 bayt = 8 Mbps.
        var once = new NetSample(0, T0);
        var simdi = new NetSample(1_000_000, T0.AddSeconds(1));
        Assert.Equal(8.0, NetworkThroughput.Mbps(once, simdi));
    }

    [Fact]
    public void Divides_by_the_real_elapsed_time_not_by_one()
    {
        // Yakaladigi hata: zamanlayici periyodunu sabit varsaymak. Sistem yuk altinda
        // tick'i kacirirsa gercek aralik 2 sn olur ve hiz iki kat sisirilmis gorunur.
        var once = new NetSample(0, T0);
        var simdi = new NetSample(1_000_000, T0.AddSeconds(2));
        Assert.Equal(4.0, NetworkThroughput.Mbps(once, simdi));
    }

    [Fact]
    public void Returns_zero_when_the_counter_went_backwards()
    {
        // Arayuz yeniden baslarsa sayac sifirlanir; ulong cikarmasi tasar ve
        // terabitlerce hiz gorunurdu.
        var once = new NetSample(5_000_000, T0);
        var simdi = new NetSample(10, T0.AddSeconds(1));
        Assert.Equal(0.0, NetworkThroughput.Mbps(once, simdi));
    }

    [Fact]
    public void Returns_zero_for_a_too_short_or_negative_interval()
    {
        var once = new NetSample(0, T0);
        Assert.Equal(0.0, NetworkThroughput.Mbps(once, new NetSample(1_000_000, T0.AddMilliseconds(50))));
        Assert.Equal(0.0, NetworkThroughput.Mbps(once, new NetSample(1_000_000, T0.AddSeconds(-1))));
    }

    [Fact]
    public void Rounds_to_two_decimals()
    {
        var once = new NetSample(0, T0);
        var simdi = new NetSample(123_456, T0.AddSeconds(1));
        Assert.Equal(0.99, NetworkThroughput.Mbps(once, simdi));
    }
}
