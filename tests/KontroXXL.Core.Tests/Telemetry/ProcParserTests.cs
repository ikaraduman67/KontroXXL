using KontroXXL.Core.Telemetry;
using Xunit;

namespace KontroXXL.Core.Tests.Telemetry;

/// <summary>
/// Ornekler bu makineden (Ubuntu, AMD, 16 GB) CANLI alindi; uydurma degil.
/// </summary>
public class ProcStatParserTests
{
    // /proc/stat, 2026-09-14 tarihli gercek ciktinin ilk uc satiri.
    const string Gercek = """
        cpu  221873 25075 459698 2438742 101848 0 256 0 0 0
        cpu0 21575 1547 45181 200030 5117 0 15 0 0 0
        cpu1 9986 3026 19367 230562 7211 0 17 0 0 0
        """;

    [Fact]
    public void Reads_the_aggregate_cpu_line_not_a_core_line()
    {
        // Yakaladigi hata: "cpu" yerine "cpu0" satirini almak. O satirin sayilari
        // toplamin ~1/16'si; tek basina bakildiginda makul gorunur ve sessizce yanlis olur.
        Assert.True(ProcStatParser.TryParse(Gercek, out var s));

        ulong toplam = 221873 + 25075 + 459698 + 2438742 + 101848 + 0 + 256;
        Assert.Equal(toplam, s.Total);
        Assert.Equal(toplam - (2438742UL + 101848UL), s.Busy);   // idle + iowait bosta sayilir
    }

    [Fact]
    public void Counts_iowait_as_idle()
    {
        // Yakaladigi hata: iowait'i mesgul saymak. Disk bekleyen bir makinede CPU
        // yuzdesi hicbir sey hesaplamadan %30'larda takili gorunurdu.
        ProcStatParser.TryParse("cpu 0 0 0 100 100 0 0 0 0 0", out var s);
        Assert.Equal(0UL, s.Busy);
        Assert.Equal(200UL, s.Total);
    }

    [Fact]
    public void Usage_is_the_busy_share_of_the_delta_between_two_samples()
    {
        var once = new CpuSample(Busy: 100, Total: 1000);
        var simdi = new CpuSample(Busy: 150, Total: 1200);
        Assert.Equal(25, ProcStatParser.UsagePercent(once, simdi));   // 50/200
    }

    [Fact]
    public void Usage_is_zero_when_no_time_passed()
    {
        // Yakaladigi hata: sifira bolme. Iki tick arasinda jiffy farki olmayabilir.
        var s = new CpuSample(100, 1000);
        Assert.Equal(0, ProcStatParser.UsagePercent(s, s));
    }

    [Fact]
    public void Usage_is_zero_when_counters_went_backwards()
    {
        // Yakaladigi hata: sayac sifirlanmasini (askiya alma/uyandirma) negatif fark
        // olarak isleyip ulong tasmasiyla sacma bir yuzde uretmek.
        var once = new CpuSample(500, 5000);
        var simdi = new CpuSample(10, 100);
        Assert.Equal(0, ProcStatParser.UsagePercent(once, simdi));
    }

    [Fact]
    public void Usage_never_leaves_zero_to_hundred()
    {
        var once = new CpuSample(0, 0);
        var simdi = new CpuSample(500, 100);   // mesgul > toplam: bozuk girdi
        int v = ProcStatParser.UsagePercent(once, simdi);
        Assert.InRange(v, 0, 100);
    }

    [Theory]
    [InlineData("")]
    [InlineData("intr 12345")]
    [InlineData("cpu")]
    [InlineData("cpu abc def")]
    public void Rejects_input_without_a_usable_cpu_line(string girdi)
    {
        Assert.False(ProcStatParser.TryParse(girdi, out _));
    }
}

public class MemInfoParserTests
{
    const string Gercek = """
        MemTotal:       15768896 kB
        MemFree:         3611200 kB
        MemAvailable:   11984628 kB
        Buffers:         1309172 kB
        Cached:          6063780 kB
        SwapCached:            0 kB
        """;

    [Fact]
    public void Prefers_MemAvailable_over_MemFree()
    {
        // Yakaladigi hata: MemFree kullanmak. Bu makinede MemFree %23, MemAvailable %76;
        // MemFree ile LCD surekli "RAM:77%" derdi — sayfa onbellegi kullanim sayilirdi.
        Assert.True(MemInfoParser.TryParse(Gercek, out var m));
        Assert.Equal(15768896UL, m.TotalKb);
        Assert.Equal(11984628UL, m.AvailableKb);
        Assert.Equal(24, MemInfoParser.UsedPercent(m));
    }

    [Fact]
    public void Falls_back_to_free_plus_buffers_plus_cached_when_MemAvailable_is_missing()
    {
        // MemAvailable cekirdek 3.14 oncesinde yok; konteyner/yabanci cekirdeklerde de olmayabilir.
        const string eski = """
            MemTotal:       1000 kB
            MemFree:         100 kB
            Buffers:          50 kB
            Cached:          250 kB
            """;
        Assert.True(MemInfoParser.TryParse(eski, out var m));
        Assert.Equal(400UL, m.AvailableKb);
        Assert.Equal(60, MemInfoParser.UsedPercent(m));
    }

    [Fact]
    public void Used_percent_is_zero_when_total_is_unknown()
    {
        Assert.Equal(0, MemInfoParser.UsedPercent(new MemInfo(0, 0)));
    }

    [Fact]
    public void Available_is_clamped_to_total()
    {
        // Yakaladigi hata: available > total olan bozuk girdide negatif yuzde.
        Assert.Equal(0, MemInfoParser.UsedPercent(new MemInfo(100, 500)));
    }

    [Fact]
    public void Rejects_input_without_MemTotal()
    {
        Assert.False(MemInfoParser.TryParse("MemFree: 100 kB", out _));
    }
}

public class CpuFrequencyParserTests
{
    // /proc/cpuinfo'nun gercek MHz satirlari (bu makinede 16 mantiksal cekirdek var).
    const string Gercek = """
        processor	: 0
        cpu MHz		: 4648.017
        processor	: 1
        cpu MHz		: 4641.948
        processor	: 2
        cpu MHz		: 4649.639
        processor	: 3
        cpu MHz		: 3956.390
        """;

    [Fact]
    public void Averages_the_per_core_megahertz_values()
    {
        // (4648.017+4641.948+4649.639+3956.390)/4 = 4473.9985 MHz -> 4.47 GHz
        Assert.Equal(4.47, CpuFrequencyParser.GigahertzFromCpuInfo(Gercek), 2);
    }

    [Fact]
    public void Parses_with_invariant_culture_not_the_machine_locale()
    {
        // Yakaladigi hata (BU makinede gercek): sistem yerel ayari tr-TR. double.Parse
        // varsayilan kulturle "4648.017"yi 4648017 olarak okur -> LCD'de "4648017.00G".
        var tr = new System.Globalization.CultureInfo("tr-TR");
        var onceki = System.Threading.Thread.CurrentThread.CurrentCulture;
        try
        {
            System.Threading.Thread.CurrentThread.CurrentCulture = tr;
            Assert.Equal(4.65, CpuFrequencyParser.GigahertzFromCpuInfo("cpu MHz : 4648.017"), 2);
            Assert.Equal(4.65, CpuFrequencyParser.GigahertzFromKilohertz(new[] { "4648017" }), 2);
        }
        finally { System.Threading.Thread.CurrentThread.CurrentCulture = onceki; }
    }

    [Fact]
    public void Reads_scaling_cur_freq_kilohertz()
    {
        // /sys/devices/system/cpu/cpu0/cpufreq/scaling_cur_freq -> "4648017" (kHz)
        Assert.Equal(4.65, CpuFrequencyParser.GigahertzFromKilohertz(new[] { "4648017" }), 2);
        // Iki cekirdegin ORTALAMASI alinir: (4648017+4641948)/2 = 4644982.5 kHz.
        // Yakaladigi hata: ilk degeri alip gerisini yok saymak ya da toplamak.
        Assert.Equal(4.64, CpuFrequencyParser.GigahertzFromKilohertz(new[] { "4648017", "4641948" }), 2);
    }

    [Fact]
    public void Ignores_unreadable_entries_instead_of_dragging_the_average_to_zero()
    {
        // Yakaladigi hata: okunamayan cekirdegi 0 sayip ortalamayi yariya dusurmek.
        Assert.Equal(4.65, CpuFrequencyParser.GigahertzFromKilohertz(new[] { "4648017", "", "  ", null! }), 2);
    }

    [Theory]
    [InlineData("")]
    [InlineData("model name : AMD")]
    public void Returns_zero_when_no_frequency_is_present(string girdi)
    {
        Assert.Equal(0.0, CpuFrequencyParser.GigahertzFromCpuInfo(girdi));
    }
}

public class ProcNetRouteParserTests
{
    // /proc/net/route'un gercek cikitisi (docker0 satiri dahil).
    const string Gercek =
        "Iface\tDestination\tGateway \tFlags\tRefCnt\tUse\tMetric\tMask\t\tMTU\tWindow\tIRTT\n" +
        "enp42s0\t00000000\t0132A8C0\t0003\t0\t0\t100\t00000000\t0\t0\t0\n" +
        "docker0\t000011AC\t00000000\t0001\t0\t0\t0\t0000FFFF\t0\t0\t0\n" +
        "enp42s0\t0032A8C0\t00000000\t0001\t0\t0\t100\t00FFFFFF\t0\t0\t0\n";

    [Fact]
    public void Finds_the_default_route_interface()
    {
        Assert.Equal("enp42s0", ProcNetRouteParser.FindDefaultInterface(Gercek));
    }

    [Fact]
    public void Does_not_mistake_dockers_bridge_for_the_default_route()
    {
        // Yakaladigi hata: "ilk veri satirini al" ya da "metrigi en dusuk olani al".
        // docker0'in metrigi 0 (en dusuk) ama hedefi 172.17.0.0/16 — varsayilan rota DEGIL.
        // Bu satir secilse ag hizi hep 0 Mbps gorunurdu.
        string sirasiDegisik =
            "Iface\tDestination\tGateway \tFlags\tRefCnt\tUse\tMetric\tMask\t\tMTU\tWindow\tIRTT\n" +
            "docker0\t000011AC\t00000000\t0001\t0\t0\t0\t0000FFFF\t0\t0\t0\n" +
            "enp42s0\t00000000\t0132A8C0\t0003\t0\t0\t100\t00000000\t0\t0\t0\n";
        Assert.Equal("enp42s0", ProcNetRouteParser.FindDefaultInterface(sirasiDegisik));
    }

    [Fact]
    public void Prefers_the_lowest_metric_among_default_routes()
    {
        // Kablo + wifi acikken iki varsayilan rota olur; trafik dusuk metrikten akar.
        string ikiVarsayilan =
            "Iface\tDestination\tGateway \tFlags\tRefCnt\tUse\tMetric\tMask\t\tMTU\tWindow\tIRTT\n" +
            "wlp1s0\t00000000\t0132A8C0\t0003\t0\t0\t600\t00000000\t0\t0\t0\n" +
            "enp42s0\t00000000\t0132A8C0\t0003\t0\t0\t100\t00000000\t0\t0\t0\n";
        Assert.Equal("enp42s0", ProcNetRouteParser.FindDefaultInterface(ikiVarsayilan));
    }

    [Fact]
    public void Returns_null_when_there_is_no_default_route()
    {
        string yok =
            "Iface\tDestination\tGateway \tFlags\tRefCnt\tUse\tMetric\tMask\t\tMTU\tWindow\tIRTT\n" +
            "docker0\t000011AC\t00000000\t0001\t0\t0\t0\t0000FFFF\t0\t0\t0\n";
        Assert.Null(ProcNetRouteParser.FindDefaultInterface(yok));
        Assert.Null(ProcNetRouteParser.FindDefaultInterface(""));
    }
}
