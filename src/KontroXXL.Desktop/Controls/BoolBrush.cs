using Avalonia.Data.Converters;
using Avalonia.Media;

namespace KontroXXL.Desktop.Controls;

/// <summary>
/// "Calisiyor mu" bilgisini renge cevirir. Uc farkli cift var, cunku ayni bilgi uc
/// yerde farkli anlam tasiyor: bir servis calismiyorsa kotudur, bir uygulama
/// calismiyorsa yalnizca durakdir.
/// </summary>
public static class BoolBrush
{
    static readonly IBrush Ok = Brushes.LimeGreen;
    static readonly IBrush Bad = Brushes.Tomato;
    static readonly IBrush Grey = new SolidColorBrush(Color.FromRgb(0x50, 0x50, 0x50));
    static readonly IBrush Salmon = Brushes.Salmon;

    /// <summary>Servis: calisiyor yesil, durmus kirmizi.</summary>
    public static readonly IValueConverter OkBad = Make(Ok, Bad);

    /// <summary>Uygulama gostergesi: calisiyor yesil, degilse gri.</summary>
    public static readonly IValueConverter OkGrey = Make(Ok, Grey);

    /// <summary>Uygulama durum metni: calisiyor yesil, degilse somon.</summary>
    public static readonly IValueConverter OkSalmon = Make(Ok, Salmon);

    static IValueConverter Make(IBrush whenTrue, IBrush whenFalse) =>
        new FuncValueConverter<bool, IBrush>(v => v ? whenTrue : whenFalse);
}
