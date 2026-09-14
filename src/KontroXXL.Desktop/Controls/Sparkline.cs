using System.Collections.Specialized;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace KontroXXL.Desktop.Controls;

/// <summary>
/// Kucuk gecmis grafigi: yatay izgara + tek cizgi + "MAX" etiketi.
/// </summary>
/// <remarks>
/// WinForms'taki <c>LineChart</c>'in karsiligi, iki farkla: birim SABIT DEGIL
/// (<see cref="Unit"/> ile verilir — eski kontrolde " Mbps" koda gomuluydu ve NAS
/// grafiginde yanlis birim yaziyordu), ve olcek denetimin gercek boyutundan gelir.
/// </remarks>
public sealed class Sparkline : Control
{
    public static readonly StyledProperty<IEnumerable<double>?> ValuesProperty =
        AvaloniaProperty.Register<Sparkline, IEnumerable<double>?>(nameof(Values));

    public static readonly StyledProperty<IBrush> LineBrushProperty =
        AvaloniaProperty.Register<Sparkline, IBrush>(nameof(LineBrush), Brushes.Cyan);

    public static readonly StyledProperty<string> UnitProperty =
        AvaloniaProperty.Register<Sparkline, string>(nameof(Unit), "");

    /// <summary>Olcegin inebilecegi en dusuk tavan; 0'a bolmeyi ve zipzip grafigi onler.</summary>
    public static readonly StyledProperty<double> MinimumScaleProperty =
        AvaloniaProperty.Register<Sparkline, double>(nameof(MinimumScale), 10d);

    static Sparkline()
    {
        AffectsRender<Sparkline>(ValuesProperty, LineBrushProperty, UnitProperty, MinimumScaleProperty);
        ValuesProperty.Changed.AddClassHandler<Sparkline>((x, e) => x.OnValuesChanged(e));
    }

    public IEnumerable<double>? Values { get => GetValue(ValuesProperty); set => SetValue(ValuesProperty, value); }
    public IBrush LineBrush { get => GetValue(LineBrushProperty); set => SetValue(LineBrushProperty, value); }
    public string Unit { get => GetValue(UnitProperty); set => SetValue(UnitProperty, value); }
    public double MinimumScale { get => GetValue(MinimumScaleProperty); set => SetValue(MinimumScaleProperty, value); }

    static readonly IBrush GridBrush = new SolidColorBrush(Colors.White, 0.08);
    static readonly IBrush LabelBrush = new SolidColorBrush(Colors.White, 0.59);

    INotifyCollectionChanged? _watched;

    void OnValuesChanged(AvaloniaPropertyChangedEventArgs e)
    {
        if (_watched is not null) _watched.CollectionChanged -= OnCollectionChanged;

        _watched = e.NewValue as INotifyCollectionChanged;
        if (_watched is not null) _watched.CollectionChanged += OnCollectionChanged;

        InvalidateVisual();
    }

    void OnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) => InvalidateVisual();

    public override void Render(DrawingContext ctx)
    {
        double w = Bounds.Width, h = Bounds.Height;
        if (w < 8 || h < 8) return;

        var gridPen = new Pen(GridBrush, 1);
        for (int i = 0; i <= 4; i++)
        {
            double y = h / 4 * i;
            ctx.DrawLine(gridPen, new Point(0, y), new Point(w, y));
        }

        var series = Snapshot();
        if (series.Count < 2) return;

        double max = MinimumScale;
        foreach (double v in series) if (v * 1.2 > max) max = v * 1.2;

        double step = w / Math.Max(1, series.Count - 1);
        var geometry = new StreamGeometry();
        using (var g = geometry.Open())
        {
            g.BeginFigure(Plot(0, series[0], max, h), isFilled: false);
            for (int i = 1; i < series.Count; i++)
                g.LineTo(Plot(i * step, series[i], max, h));
            g.EndFigure(false);
        }

        ctx.DrawGeometry(null, new Pen(LineBrush, 2), geometry);

        double observed = 0;
        foreach (double v in series) if (v > observed) observed = v;

        var label = new FormattedText($"MAX: {observed:F1}{Unit}",
            System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            Typeface.Default, 11, LabelBrush);
        ctx.DrawText(label, new Point(Math.Max(0, w - label.Width - 4), 4));
    }

    IReadOnlyList<double> Snapshot()
    {
        var list = new List<double>();
        if (Values is not null) list.AddRange(Values);
        return list;
    }

    static Point Plot(double x, double value, double max, double h) =>
        new(x, h - Math.Clamp(value / max, 0, 1) * h);
}
