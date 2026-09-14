using KontroXXL.Core.Serial;
using Xunit;

namespace KontroXXL.Core.Tests.Serial;

public class SerialPortResolverTests
{
    // BU makinenin gercek by-id girdisi. Dikkat: icinde "CH340" YAZMIYOR —
    // yalnizca satici kimligi 1a86 ve "USB2.0-Serial" gecer.
    const string GercekById = "/dev/serial/by-id/usb-1a86_USB2.0-Serial-if00-port0";

    static readonly string[] HicYok = System.Array.Empty<string>();

    [Fact]
    public void Configured_port_wins_when_it_actually_exists()
    {
        Assert.Equal("/dev/ttyUSB1",
            SerialPortResolver.Resolve("/dev/ttyUSB1", new[] { GercekById }, new[] { "/dev/ttyUSB0", "/dev/ttyUSB1" }));
    }

    [Fact]
    public void Falls_back_to_auto_detection_when_the_configured_port_is_gone()
    {
        // Yakaladigi hata: config'teki olmayan portu koruklemek. Kablo baska bir USB
        // yuvasina takildiginda uygulama sonsuza dek "port acilamadi" derdi.
        Assert.Equal(GercekById,
            SerialPortResolver.Resolve("/dev/ttyUSB9", new[] { GercekById }, new[] { "/dev/ttyUSB0" }));
    }

    [Fact]
    public void Detects_this_machines_ch340_by_its_vendor_id_not_by_the_text_CH340()
    {
        // Yakaladigi hata: "*CH340*" glob'u. Bu adapterin by-id adinda CH340 metni YOK;
        // yalnizca 1a86 (QinHeng) satici kimligi var. Sadece metne bakan bir kesif
        // bu makinede hicbir zaman calismazdi.
        Assert.DoesNotContain("CH340", GercekById, System.StringComparison.OrdinalIgnoreCase);
        Assert.True(SerialPortResolver.LooksLikeSerialAdapter(GercekById));
    }

    [Theory]
    [InlineData("/dev/serial/by-id/usb-Arduino__www.arduino.cc__0043_75437303035351C0F1C1-if00")]
    [InlineData("/dev/serial/by-id/usb-1a86_USB_Single_Serial_567C018192-if00")]
    [InlineData("/dev/serial/by-id/usb-Silicon_Labs_CP2102_USB_to_UART_Bridge_Controller-if00-port0")]
    [InlineData("/dev/serial/by-id/usb-FTDI_FT232R_USB_UART_A50285BI-if00-port0")]
    public void Recognises_the_common_adapter_families(string yol)
    {
        Assert.True(SerialPortResolver.LooksLikeSerialAdapter(yol));
    }

    [Theory]
    [InlineData("/dev/serial/by-id/usb-Generic_Smart_Card_Reader-if00")]
    [InlineData("/dev/serial/by-id/pci-0000:00:16.3-usb-0:1")]
    [InlineData("")]
    public void Does_not_match_everything(string yol)
    {
        // Bu test olmadan "her zaman true dondur" mutasyonu tum digerlerini gecerdi.
        Assert.False(SerialPortResolver.LooksLikeSerialAdapter(yol));
    }

    [Fact]
    public void Prefers_a_recognised_by_id_link_over_a_bare_tty_device()
    {
        // by-id yolu kararlidir: ayni adapter her zaman ayni ada baglanir, ttyUSB0/1
        // ise takma sirasina gore degisir.
        string? secilen = SerialPortResolver.Resolve(null, new[] { GercekById }, new[] { "/dev/ttyUSB0" });
        Assert.Equal(GercekById, secilen);
    }

    [Fact]
    public void Skips_unrecognised_by_id_links_and_takes_the_recognised_one()
    {
        string? secilen = SerialPortResolver.Resolve(null,
            new[] { "/dev/serial/by-id/usb-Generic_Smart_Card_Reader-if00", GercekById },
            HicYok);
        Assert.Equal(GercekById, secilen);
    }

    [Fact]
    public void Falls_back_to_the_first_ttyUSB_when_nothing_is_recognised()
    {
        Assert.Equal("/dev/ttyUSB0", SerialPortResolver.Resolve(null, HicYok, new[] { "/dev/ttyUSB0", "/dev/ttyACM0" }));
    }

    [Fact]
    public void Prefers_ttyUSB_over_ttyACM_regardless_of_listing_order()
    {
        // Yakaladigi hata: "listenin ilkini al". /dev taramasi alfabetik gelirse
        // ttyACM0 once cikar; bizim adapterimiz bir ttyUSB.
        Assert.Equal("/dev/ttyUSB0", SerialPortResolver.Resolve(null, HicYok, new[] { "/dev/ttyACM0", "/dev/ttyUSB0" }));
    }

    [Fact]
    public void Returns_null_when_there_is_nothing_to_open()
    {
        Assert.Null(SerialPortResolver.Resolve(null, HicYok, HicYok));
        Assert.Null(SerialPortResolver.Resolve("  ", HicYok, HicYok));
    }

    [Fact]
    public void Accepts_a_configured_path_that_only_appears_in_the_by_id_listing()
    {
        Assert.Equal(GercekById, SerialPortResolver.Resolve(GercekById, new[] { GercekById }, new[] { "/dev/ttyUSB0" }));
    }
}
