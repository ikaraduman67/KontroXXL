namespace KontroXXL.Core.Lcd;

/// <summary>
/// Bir kareyi seri komutlara cevirir ve DEGISMEYEN satirlari tekrar gondermez.
/// </summary>
/// <remarks>
/// Bu fark mantigi Faz 1'den beri <c>TrayApplicationContext.UpdateLCD</c> icinde,
/// WinForms'a yapisik duruyordu. Faz L1'de Core'a alindi: Linux servisi de ayni
/// davranisa muhtac ve ikinci bir kopya iki ekranin zamanla ayrisması demekti.
///
/// Alt satirin iki ayri bicimi var (metin ve bar) ve bunlar AYRI kutularda tutulur.
/// Tek kutu kullanan eski kod, bar degerini "BAR_72" gibi bir anahtarla saklayarak
/// carpismayi onluyordu; ayri kutu bunu yapisal olarak cozer.
/// </remarks>
public sealed class LcdPainter
{
    string? _lastLine0;
    string? _lastLine1;
    int? _lastBar;

    /// <param name="forced">
    /// true ise ekranda ne oldugu varsayilmaz ve her sey yeniden gonderilir.
    /// Arduino yeni baglandiginda ya da CLR sonrasinda gereklidir.
    /// </param>
    public IReadOnlyList<string> Paint(LcdFrame frame, bool forced)
    {
        var commands = new List<string>(2);

        if (forced || frame.Line0 != _lastLine0)
        {
            commands.Add("L0=" + frame.Line0);
            _lastLine0 = frame.Line0;
        }

        if (frame.BarValue.HasValue)
        {
            int bar = frame.BarValue.Value;
            if (forced || _lastBar != bar)
            {
                commands.Add("B1=" + bar.ToString(System.Globalization.CultureInfo.InvariantCulture));
                _lastBar = bar;
                _lastLine1 = null;   // alt satirda artik metin yok
            }
        }
        else if (forced || frame.Line1 != _lastLine1)
        {
            commands.Add("L1=" + frame.Line1);
            _lastLine1 = frame.Line1;
            _lastBar = null;         // alt satirda artik bar yok
        }

        return commands;
    }

    /// <summary>Ekranin bosaldigini (CLR gonderildigini) bildirir.</summary>
    public void Reset()
    {
        _lastLine0 = null;
        _lastLine1 = null;
        _lastBar = null;
    }
}
