using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace KontroXXL.Desktop.Controls;

/// <summary>
/// WinForms'taki <c>DonutProgress</c>'in Avalonia karsiligi: halka + ortada deger.
/// </summary>
/// <remarks>
/// Yeniden yazildi, tasinmadi. Olculer SABIT DEGIL, denetimin o anki boyutundan
/// hesaplanir — WinForms surumunde sabit bir 100x100 dikdortgen vardi ve pencere
/// buyudugunde halka kucuk kaliyordu.
/// </remarks>
public sealed class DonutGauge : Control
{
    public static readonly StyledProperty<double> ValueProperty =
        AvaloniaProperty.Register<DonutGauge, double>(nameof(Value));

    public static readonly StyledProperty<double> MaximumProperty =
        AvaloniaProperty.Register<DonutGauge, double>(nameof(Maximum), 100d);

    public static readonly StyledProperty<string> TitleProperty =
        AvaloniaProperty.Register<DonutGauge, string>(nameof(Title), "");

    public static readonly StyledProperty<string> UnitProperty =
        AvaloniaProperty.Register<DonutGauge, string>(nameof(Unit), "%");

    public static readonly StyledProperty<IBrush> ArcBrushProperty =
        AvaloniaProperty.Register<DonutGauge, IBrush>(nameof(ArcBrush), Brushes.DeepSkyBlue);

    static DonutGauge()
    {
        AffectsRender<DonutGauge>(ValueProperty, MaximumProperty, TitleProperty,
                                  UnitProperty, ArcBrushProperty);
    }

    public double Value { get => GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    public double Maximum { get => GetValue(MaximumProperty); set => SetValue(MaximumProperty, value); }
    public string Title { get => GetValue(TitleProperty); set => SetValue(TitleProperty, value); }
    public string Unit { get => GetValue(UnitProperty); set => SetValue(UnitProperty, value); }
    public IBrush ArcBrush { get => GetValue(ArcBrushProperty); set => SetValue(ArcBrushProperty, value); }

    static readonly IBrush TrackBrush = new SolidColorBrush(Color.FromRgb(0x1E, 0x1E, 0x28));
    static readonly IBrush TitleBrush = new SolidColorBrush(Color.FromRgb(0xD3, 0xD3, 0xD3));

    public override void Render(DrawingContext ctx)
    {
        double w = Bounds.Width, h = Bounds.Height;
        if (w < 24 || h < 40) return;

        const double labelBand = 34;              // baslik icin altta ayrilan yer
        double d = Math.Max(20, Math.Min(w - 16, h - labelBand - 28));
        double stroke = Math.Max(6, d * 0.10);
        var center = new Point(w / 2, (h - labelBand) / 2);
        double r = (d - stroke) / 2;

        ctx.DrawEllipse(null, new Pen(TrackBrush, stroke), center, r, r);

        double max = Maximum <= 0 ? 100 : Maximum;
        double fraction = Math.Clamp(Value / max, 0, 1);

        if (fraction > 0.002)
        {
            var geometry = ArcGeometry(center, r, fraction);

            // Parlama: ayni yay, daha kalin ve saydam. WinForms'ta alfa 40'ti.
            ctx.DrawGeometry(null, new Pen(ArcBrush, stroke * 1.4)
            {
                LineCap = PenLineCap.Round,
                Brush = new SolidColorBrush(ToColor(ArcBrush), 0.16),
            }, geometry);

            ctx.DrawGeometry(null, new Pen(ArcBrush, stroke) { LineCap = PenLineCap.Round }, geometry);
        }

        var value = new FormattedText($"{Value:F0}{Unit}", System.Globalization.CultureInfo.CurrentCulture,
            FlowDirection.LeftToRight, Typeface.Default, Math.Max(14, d * 0.26), Brushes.White);
        ctx.DrawText(value, new Point(center.X - value.Width / 2, center.Y - value.Height / 2));

        if (Title.Length > 0)
        {
            var title = new FormattedText(Title.ToUpperInvariant(), System.Globalization.CultureInfo.CurrentCulture,
                FlowDirection.LeftToRight, Typeface.Default, 11, TitleBrush);
            ctx.DrawText(title, new Point(w / 2 - title.Width / 2, h - labelBand + 6));
        }
    }

    /// <summary>Saat 12'den baslayip saat yonunde <paramref name="fraction"/> kadar yay.</summary>
    static Geometry ArcGeometry(Point center, double r, double fraction)
    {
        var geometry = new StreamGeometry();
        using var g = geometry.Open();

        double sweep = fraction * 2 * Math.PI;
        var start = new Point(center.X, center.Y - r);

        g.BeginFigure(start, isFilled: false);

        if (fraction >= 0.999)
        {
            // Tam cember tek ArcTo ile cizilemez (baslangic = bitis): iki yarim.
            g.ArcTo(new Point(center.X, center.Y + r), new Size(r, r), 0, true, SweepDirection.Clockwise);
            g.ArcTo(start, new Size(r, r), 0, true, SweepDirection.Clockwise);
        }
        else
        {
            var end = new Point(center.X + r * Math.Sin(sweep), center.Y - r * Math.Cos(sweep));
            g.ArcTo(end, new Size(r, r), 0, fraction > 0.5, SweepDirection.Clockwise);
        }

        g.EndFigure(false);
        return geometry;
    }

    static Color ToColor(IBrush brush) =>
        brush is ISolidColorBrush s ? s.Color : Colors.DeepSkyBlue;
}
