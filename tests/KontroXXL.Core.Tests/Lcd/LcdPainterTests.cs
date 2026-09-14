using KontroXXL.Core.Lcd;
using Xunit;

namespace KontroXXL.Core.Tests.Lcd;

public class LcdPainterTests
{
    static LcdFrame Kare(string l0, string l1, int? bar = null)
        => new(LcdText.Fit(l0), LcdText.Fit(l1), bar);

    [Fact]
    public void First_paint_sends_both_lines()
    {
        var p = new LcdPainter();
        // Beklenen satirlar Fit'ten gecer: 16 karakter invaryanti burada da gecerli.
        Assert.Equal(new[] { "L0=" + LcdText.Fit("CPU:76%   3.60G"), "L1=" + LcdText.Fit("RAM:42%   04:35") },
                     p.Paint(Kare("CPU:76%   3.60G", "RAM:42%   04:35"), forced: false));
    }

    [Fact]
    public void Unchanged_lines_are_not_resent()
    {
        // Bu farkin tek amaci seri hattini bosuna doldurmamak: LCD 200 ms'de bir
        // ciziliyor, her tick'te iki satir gondermek 115200 baud'da gereksiz trafik.
        var p = new LcdPainter();
        var kare = Kare("A", "B");
        p.Paint(kare, false);
        Assert.Empty(p.Paint(kare, false));
    }

    [Fact]
    public void Only_the_changed_line_is_resent()
    {
        var p = new LcdPainter();
        p.Paint(Kare("A", "B"), false);
        Assert.Equal(new[] { "L1=" + LcdText.Fit("C") }, p.Paint(Kare("A", "C"), false));
    }

    [Fact]
    public void Forced_paint_resends_everything_even_when_identical()
    {
        // Arduino yeni baglandiginda ya da CLR'den sonra ekran bostur ama bizim
        // "son gonderilen" hafizamiz doludur; zorlama olmadan ekran bos kalirdi.
        var p = new LcdPainter();
        var kare = Kare("A", "B");
        p.Paint(kare, false);
        Assert.Equal(2, p.Paint(kare, forced: true).Count);
    }

    [Fact]
    public void Bar_frames_use_B1_instead_of_L1()
    {
        var p = new LcdPainter();
        var cikti = p.Paint(Kare("POOL", "", bar: 72), false);
        Assert.Contains("B1=72", cikti);
        Assert.DoesNotContain(cikti, c => c.StartsWith("L1="));
    }

    [Fact]
    public void The_same_bar_value_is_not_resent()
    {
        var p = new LcdPainter();
        p.Paint(Kare("POOL", "", 72), false);
        Assert.Empty(p.Paint(Kare("POOL", "", 72), false));
    }

    [Fact]
    public void A_different_bar_value_is_resent()
    {
        var p = new LcdPainter();
        p.Paint(Kare("POOL", "", 72), false);
        Assert.Equal(new[] { "B1=73" }, p.Paint(Kare("POOL", "", 73), false));
    }

    [Fact]
    public void Switching_from_a_bar_to_text_redraws_the_bottom_line()
    {
        // Yakaladigi hata: bar ve metin icin AYNI "son deger" kutusunu kullanmamak,
        // ya da bar degeriyle metni ayirt etmemek. Bar 72 iken "B1=72" yazan bir
        // ekrana "L1=..." gonderilmezse alt satirda bar takili kalir.
        var p = new LcdPainter();
        p.Paint(Kare("POOL", "", 72), false);
        var cikti = p.Paint(Kare("POOL", "MERHABA"), false);
        Assert.Equal(new[] { "L1=" + LcdText.Fit("MERHABA") }, cikti);
    }

    [Fact]
    public void A_text_line_that_looks_like_a_bar_key_does_not_suppress_the_bar()
    {
        // Kenar durum: alt satirda "BAR_72" yazsaydi ve ardindan gercek bar 72 gelseydi,
        // tek bir metin kutusu kullanan bir uygulama bari HIC gondermezdi.
        var p = new LcdPainter();
        p.Paint(Kare("X", "BAR_72"), false);
        Assert.Equal(new[] { "B1=72" }, p.Paint(Kare("X", "", 72), false));
    }

    [Fact]
    public void Reset_forgets_what_is_on_screen()
    {
        // CLR gonderildikten sonra cagrilir: ekran bos, hafiza da bos olmali.
        var p = new LcdPainter();
        var kare = Kare("A", "B");
        p.Paint(kare, false);
        p.Reset();
        Assert.Equal(2, p.Paint(kare, false).Count);
    }
}

public class LcdAnimatorTests
{
    static readonly DateTime T0 = new(2026, 9, 14, 12, 0, 0);

    [Fact]
    public void Scroll_offset_advances_once_per_step_interval()
    {
        var a = new LcdAnimator();
        a.Advance(T0);
        Assert.Equal(0, a.ScrollOffset);

        a.Advance(T0.AddMilliseconds(399));
        Assert.Equal(0, a.ScrollOffset);          // esik dolmadi

        a.Advance(T0.AddMilliseconds(401));
        Assert.Equal(1, a.ScrollOffset);
    }

    [Fact]
    public void Scroll_offset_does_not_jump_when_ticks_are_missed()
    {
        // Yakaladigi hata: gecen sureyi esige bolup ofseti o kadar artirmak.
        // Sistem 5 sn takilirsa metin bir anda 12 karakter kayar, okunmaz olur.
        var a = new LcdAnimator();
        a.Advance(T0);
        a.Advance(T0.AddSeconds(5));
        Assert.Equal(1, a.ScrollOffset);
    }

    [Fact]
    public void Reset_scroll_puts_the_text_back_to_the_start()
    {
        var a = new LcdAnimator();
        a.Advance(T0);
        a.Advance(T0.AddMilliseconds(500));
        a.ResetScroll();
        Assert.Equal(0, a.ScrollOffset);
    }

    [Fact]
    public void Ticker_is_empty_until_it_is_shown()
    {
        var a = new LcdAnimator();
        a.Advance(T0);
        Assert.Null(a.TickerText);
    }

    [Fact]
    public void Ticker_lives_for_its_duration_and_then_disappears()
    {
        var a = new LcdAnimator();
        a.ShowTicker("! YENI ALARM !", T0, TimeSpan.FromSeconds(10));

        a.Advance(T0.AddSeconds(9));
        Assert.Equal("! YENI ALARM !", a.TickerText);

        a.Advance(T0.AddSeconds(11));
        Assert.Null(a.TickerText);
    }

    [Fact]
    public void Ticker_offset_restarts_at_zero_for_every_new_alert()
    {
        // Yakaladigi hata: ofseti sifirlamamak. Ikinci alarm metni ortasindan
        // kayarak baslar, kullanici "! YENI ALA" yerine "ARM: 3 uya" gorur.
        var a = new LcdAnimator();
        a.ShowTicker("birinci", T0, TimeSpan.FromSeconds(10));
        a.Advance(T0.AddMilliseconds(301));
        a.Advance(T0.AddMilliseconds(602));
        Assert.True(a.TickerOffset > 0);

        a.ShowTicker("ikinci", T0.AddSeconds(1), TimeSpan.FromSeconds(10));
        Assert.Equal(0, a.TickerOffset);
    }

    [Fact]
    public void Ticker_scrolls_faster_than_the_menu_text()
    {
        // Ticker 300 ms, normal kaydirma 400 ms. Ayni esige baglanirlarsa alarm
        // metni menu metni kadar yavas akar ve 10 saniyede bir kez bile donmez.
        var a = new LcdAnimator();
        a.ShowTicker("uzun bir alarm metni", T0, TimeSpan.FromSeconds(10));
        a.Advance(T0.AddMilliseconds(301));
        Assert.Equal(1, a.TickerOffset);
        Assert.Equal(0, a.ScrollOffset);
    }

    [Fact]
    public void Volume_overlay_expires_on_its_own()
    {
        var a = new LcdAnimator();
        Assert.False(a.IsVolumeActive(T0));

        a.ShowVolume(T0, TimeSpan.FromSeconds(2));
        Assert.True(a.IsVolumeActive(T0.AddSeconds(1)));
        Assert.False(a.IsVolumeActive(T0.AddSeconds(3)));
    }
}

public class LcdMenuLayoutTests
{
    [Fact]
    public void Full_layout_is_the_frozen_four_entry_menu()
    {
        Assert.Equal(
            new[] { LcdMenuEntry.Apps, LcdMenuEntry.Pools, LcdMenuEntry.Shortcuts, LcdMenuEntry.NasPower },
            LcdMenuLayout.Full.Entries);
    }

    [Fact]
    public void Shortcuts_disappear_when_none_are_configured()
    {
        var layout = LcdMenuLayout.For(new MenuCounts(Apps: 2, Pools: 1, Shortcuts: 0));
        Assert.DoesNotContain(LcdMenuEntry.Shortcuts, layout.Entries);
        Assert.Equal(3, layout.Count);
    }

    [Fact]
    public void Shortcuts_stay_when_at_least_one_is_configured()
    {
        var layout = LcdMenuLayout.For(new MenuCounts(0, 0, 1));
        Assert.Contains(LcdMenuEntry.Shortcuts, layout.Entries);
        Assert.Equal(4, layout.Count);
    }

    [Fact]
    public void Numbering_closes_the_gap_when_shortcuts_are_hidden()
    {
        // Kullanicinin gordugu sey: "3. SHORTCUTS" yerine dogrudan "3. NAS POWER".
        var layout = LcdMenuLayout.For(new MenuCounts(0, 0, 0));
        var state = new LcdMenuState(LcdMode.Menu, Index: 2, Page: 0);
        var kare = LcdFormatter.Render(state, Bos(), Ctx(), layout);
        Assert.Equal(LcdText.Fit("3. NAS POWER"), kare.Line1);
    }

    [Fact]
    public void Clicking_the_third_entry_opens_nas_power_when_shortcuts_are_hidden()
    {
        // Yakaladigi hata: menuyu gorsel olarak kisaltip TIKLAMA esleme tablosunu
        // sabit birakmak. O durumda "3. NAS POWER" yazan satir SHORTCUTS'u acardi.
        var counts = new MenuCounts(0, 0, 0);
        var layout = LcdMenuLayout.For(counts);
        var state = new LcdMenuState(LcdMode.Menu, Index: 2, Page: 0);

        var t = LcdMenuModel.Apply(state, LcdInput.Click, counts, layout);
        Assert.Equal(LcdMode.NasPower, t.State.Mode);
    }

    [Fact]
    public void Turning_past_the_end_wraps_over_the_shortened_menu()
    {
        var counts = new MenuCounts(0, 0, 0);
        var layout = LcdMenuLayout.For(counts);
        var state = new LcdMenuState(LcdMode.Menu, Index: 2, Page: 0);

        var t = LcdMenuModel.Apply(state, LcdInput.Up, counts, layout);
        Assert.Equal(0, t.State.Index);   // 3 ogeli menude 2'den sonra basa doner
    }

    [Fact]
    public void The_default_overload_still_behaves_exactly_like_before()
    {
        // Windows davranisi DEGISMEZ: layout verilmezse tam menu kullanilir,
        // kisayol sayisi 0 olsa bile ucuncu oge SHORTCUTS'tur.
        var counts = new MenuCounts(0, 0, 0);
        var state = new LcdMenuState(LcdMode.Menu, Index: 2, Page: 0);

        var t = LcdMenuModel.Apply(state, LcdInput.Click, counts);
        Assert.Equal(LcdMode.Shortcuts, t.State.Mode);
        Assert.Equal(LcdText.Fit("3. SHORTCUTS"), LcdFormatter.Render(state, Bos(), Ctx()).Line1);
    }

    static LcdViewData Bos() => new(
        0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, false,
        Array.Empty<string>(), Array.Empty<bool>(),
        Array.Empty<string>(), Array.Empty<int>(),
        Array.Empty<string>());

    static LcdRenderContext Ctx() => new(new DateTime(2026, 9, 14, 12, 0, 0), 0, false, 0, null, 0);
}
