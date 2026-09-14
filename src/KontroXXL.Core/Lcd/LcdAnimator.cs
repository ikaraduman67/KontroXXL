namespace KontroXXL.Core.Lcd;

/// <summary>
/// LCD'nin zamana bagli kucuk durumlari: metin kaydirma sayaci, alarm ticker'i ve
/// ses gostergesinin omru. Zaman ICERIDEN OKUNMAZ, her cagriya parametre olarak
/// gecilir — boylece testte saat ileri sarilabilir ve <see cref="LcdFormatter"/>
/// saf kalmaya devam eder.
/// </summary>
public sealed class LcdAnimator
{
    /// <summary>Menu/uygulama adlarinin kaydirma adimi.</summary>
    public static readonly TimeSpan ScrollStep = TimeSpan.FromMilliseconds(400);

    /// <summary>Alarm ticker'inin kaydirma adimi — kasten daha hizli.</summary>
    public static readonly TimeSpan TickerStep = TimeSpan.FromMilliseconds(300);

    DateTime _lastScroll = DateTime.MinValue;
    DateTime _lastTickerScroll = DateTime.MinValue;
    DateTime _tickerUntil = DateTime.MinValue;
    DateTime _volumeUntil = DateTime.MinValue;
    string? _tickerText;

    public int ScrollOffset { get; private set; }
    public int TickerOffset { get; private set; }

    /// <summary>Gosterilecek alarm metni; ticker kapaliysa null.</summary>
    public string? TickerText => _tickerText;

    /// <summary>Bir cizim tick'i. Sayaclari ilerletir, suresi dolan ticker'i kapatir.</summary>
    public void Advance(DateTime now)
    {
        // Ilk cagri sayaci ilerletmez: referans noktasini kurar.
        if (_lastScroll == DateTime.MinValue) _lastScroll = now;
        else if (now - _lastScroll >= ScrollStep)
        {
            // Kacirilan tick'ler TELAFI EDILMEZ. Gecen sureyi adima bolup ofseti
            // o kadar artirmak, sistem bir sure takildiginda metni bir anda
            // okunamayacak kadar kaydirirdi.
            ScrollOffset++;
            _lastScroll = now;
        }

        if (_tickerText != null)
        {
            if (now >= _tickerUntil) { _tickerText = null; }
            else if (now - _lastTickerScroll >= TickerStep)
            {
                TickerOffset++;
                _lastTickerScroll = now;
            }
        }
    }

    /// <summary>Yeni bir alarm metni gosterir. Ofset her seferinde bastan baslar.</summary>
    public void ShowTicker(string text, DateTime now, TimeSpan duration)
    {
        _tickerText = string.IsNullOrEmpty(text) ? null : text;
        _tickerUntil = now + duration;
        _lastTickerScroll = now;
        TickerOffset = 0;
    }

    /// <summary>Mod/sayfa degisti: metin bastan okunsun.</summary>
    public void ResetScroll() => ScrollOffset = 0;

    /// <summary>Encoder cevrildi: ses gostergesi kisa sure ana sayfayi devralir.</summary>
    public void ShowVolume(DateTime now, TimeSpan duration) => _volumeUntil = now + duration;

    public bool IsVolumeActive(DateTime now) => now < _volumeUntil;
}
