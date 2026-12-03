using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using AlbionDpsMeter.Core.Meter;

namespace AlbionDpsMeter.App.Controls;

/// <summary>Une courbe du graphique superposé.</summary>
public sealed record ChartSeries(string Name, IReadOnlyList<double> Values, Brush Brush, bool Emphasis);

/// <summary>
/// Courbes superposées (une par joueur), un seul axe, grille discrète. Au survol : ligne verticale et bulle
/// avec la valeur de chaque joueur à cette seconde, triées. Dessiné à la main : pas de lib externe.
/// </summary>
public sealed class MultiLineChart : FrameworkElement
{
    public static readonly DependencyProperty SeriesProperty = Register(nameof(Series), typeof(IReadOnlyList<ChartSeries>), null);
    public static readonly DependencyProperty GridBrushProperty = Register(nameof(GridBrush), typeof(Brush), Brushes.DimGray);
    public static readonly DependencyProperty TextBrushProperty = Register(nameof(TextBrush), typeof(Brush), Brushes.Gray);
    public static readonly DependencyProperty StrongTextBrushProperty = Register(nameof(StrongTextBrush), typeof(Brush), Brushes.White);
    public static readonly DependencyProperty TooltipBrushProperty = Register(nameof(TooltipBrush), typeof(Brush), Brushes.Black);
    public static readonly DependencyProperty TooltipBorderBrushProperty = Register(nameof(TooltipBorderBrush), typeof(Brush), Brushes.Gray);
    public static readonly DependencyProperty SurfaceBrushProperty = Register(nameof(SurfaceBrush), typeof(Brush), Brushes.Black);
    public static readonly DependencyProperty FontFamilyProperty = Register(nameof(FontFamily), typeof(FontFamily), new FontFamily("Segoe UI"));
    public static readonly DependencyProperty UnitProperty = Register(nameof(Unit), typeof(string), "/s");

    private const double LabelWidth = 46;
    private const double LabelHeight = 16;
    private int? _hoverIndex;

    public IReadOnlyList<ChartSeries>? Series { get => (IReadOnlyList<ChartSeries>?)GetValue(SeriesProperty); set => SetValue(SeriesProperty, value); }
    public Brush GridBrush { get => (Brush)GetValue(GridBrushProperty); set => SetValue(GridBrushProperty, value); }
    public Brush TextBrush { get => (Brush)GetValue(TextBrushProperty); set => SetValue(TextBrushProperty, value); }
    public Brush StrongTextBrush { get => (Brush)GetValue(StrongTextBrushProperty); set => SetValue(StrongTextBrushProperty, value); }
    public Brush TooltipBrush { get => (Brush)GetValue(TooltipBrushProperty); set => SetValue(TooltipBrushProperty, value); }
    public Brush TooltipBorderBrush { get => (Brush)GetValue(TooltipBorderBrushProperty); set => SetValue(TooltipBorderBrushProperty, value); }
    /// <summary>Couleur du fond : anneau autour des points survolés, pour les détacher des courbes voisines.</summary>
    public Brush SurfaceBrush { get => (Brush)GetValue(SurfaceBrushProperty); set => SetValue(SurfaceBrushProperty, value); }
    public FontFamily FontFamily { get => (FontFamily)GetValue(FontFamilyProperty); set => SetValue(FontFamilyProperty, value); }
    public string Unit { get => (string)GetValue(UnitProperty); set => SetValue(UnitProperty, value); }

    private static DependencyProperty Register(string name, Type type, object? defaultValue) =>
        DependencyProperty.Register(name, type, typeof(MultiLineChart),
            new FrameworkPropertyMetadata(defaultValue, FrameworkPropertyMetadataOptions.AffectsRender));

    private Rect Plot => new(LabelWidth, 6, Math.Max(0, ActualWidth - LabelWidth - 8), Math.Max(0, ActualHeight - LabelHeight - 12));

    private int Count => Series is { Count: > 0 } s ? s.Max(x => x.Values.Count) : 0;

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var plot = Plot;
        var count = Count;
        int? index = null;
        if (count >= 2 && plot.Width > 0)
        {
            var x = e.GetPosition(this).X;
            if (x >= plot.Left - 4 && x <= plot.Right + 4)
                index = (int)Math.Round(Math.Clamp((x - plot.Left) / plot.Width, 0, 1) * (count - 1));
        }
        if (index != _hoverIndex)
        {
            _hoverIndex = index;
            InvalidateVisual();
        }
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        _hoverIndex = null;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (ActualWidth < LabelWidth + 40 || ActualHeight < LabelHeight * 2 + 20) return;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, ActualWidth, ActualHeight)); // zone de survol

        var series = Series ?? Array.Empty<ChartSeries>();
        var count = Count;
        var max = series.SelectMany(s => s.Values).DefaultIfEmpty(0).Max();
        var top = MeterFormat.NiceCeiling(max);
        var plot = Plot;

        var grid = new Pen(GridBrush, 1) { DashStyle = DashStyles.Dot };
        grid.Freeze();
        var divisions = MeterFormat.AxisDivisions(top);
        for (var i = 0; i <= divisions; i++)
        {
            var y = Math.Round(plot.Bottom - plot.Height * i / divisions) + 0.5;
            dc.DrawLine(grid, new Point(plot.Left, y), new Point(plot.Right, y));
            if (top > 0 || i == 0) DrawText(dc, MeterFormat.Compact(top * i / divisions), new Point(plot.Left - 6, y), TextBrush, align: 1);
        }
        var seconds = Math.Max(0, count - 1);
        for (var i = 0; i <= 4; i++)
        {
            var x = plot.Left + plot.Width * i / 4;
            var label = MeterFormat.Duration(TimeSpan.FromSeconds(Math.Round(seconds * i / 4.0)));
            DrawText(dc, label, new Point(x, plot.Bottom + LabelHeight / 2 + 4), TextBrush, align: i == 0 ? -1 : i == 4 ? 1 : 0);
        }
        if (count < 2 || top <= 0) return;

        Point At(IReadOnlyList<double> values, int i) =>
            new(plot.Left + plot.Width * i / (count - 1), plot.Bottom - plot.Height * Math.Clamp(values[i] / top, 0, 1));

        // Un point par pixel au plus (pics gardés) : un long combat ne se dessine pas seconde par seconde.
        // Le survol garde les valeurs exactes de chaque seconde.
        var buckets = Math.Max(2, (int)plot.Width);
        var drawCount = Math.Min(count, buckets);
        Point Drawn(IReadOnlyList<double> values, int i) =>
            new(plot.Left + plot.Width * i / (drawCount - 1), plot.Bottom - plot.Height * Math.Clamp(values[i] / top, 0, 1));

        // Courbe mise en avant (joueur local) dessinée en dernier, au-dessus des autres.
        foreach (var s in series.OrderBy(s => s.Emphasis))
        {
            if (s.Values.Count < 2) continue;
            var values = MeterFormat.Decimate(s.Values.Count == count ? s.Values : Padded(s.Values, count), buckets);
            var geometry = new StreamGeometry();
            using (var ctx = geometry.Open())
            {
                ctx.BeginFigure(Drawn(values, 0), false, false);
                for (var i = 1; i < values.Count; i++) ctx.LineTo(Drawn(values, i), true, true);
            }
            geometry.Freeze();
            var pen = new Pen(s.Brush, s.Emphasis ? 3 : 2) { LineJoin = PenLineJoin.Round };
            pen.Freeze();
            dc.DrawGeometry(null, pen, geometry);
        }

        if (_hoverIndex is { } hover && hover < count) DrawHover(dc, series, hover, count, plot, At);
    }

    private void DrawHover(DrawingContext dc, IReadOnlyList<ChartSeries> series, int index, int count, Rect plot,
        Func<IReadOnlyList<double>, int, Point> at)
    {
        var x = plot.Left + plot.Width * index / (count - 1);
        var cross = new Pen(TextBrush, 1);
        cross.Freeze();
        dc.DrawLine(cross, new Point(Math.Round(x) + 0.5, plot.Top), new Point(Math.Round(x) + 0.5, plot.Bottom));

        var ring = new Pen(SurfaceBrush, 2);
        ring.Freeze();
        var rows = series
            .Where(s => index < s.Values.Count)
            .Select(s => (s, value: s.Values[index]))
            .OrderByDescending(r => r.value)
            .ToList();
        foreach (var (s, _) in rows) dc.DrawEllipse(s.Brush, ring, at(s.Values, index), 4, 4);

        // Bulle : temps puis une ligne par joueur (pastille de couleur + nom + valeur en couleur de texte).
        const double pad = 8, line = 16, swatch = 8;
        var title = MeterFormat.Duration(TimeSpan.FromSeconds(index));
        var texts = rows.Select(r => (r.s, name: Format(r.s.Name, 11, TextBrush), value: Format(MeterFormat.Compact(r.value) + Unit, 11, StrongTextBrush))).ToList();
        var nameWidth = texts.Select(t => t.name.Width).DefaultIfEmpty(0).Max();
        var valueWidth = texts.Select(t => t.value.Width).DefaultIfEmpty(0).Max();
        var width = pad * 2 + swatch + 6 + nameWidth + 14 + valueWidth;
        var height = pad * 2 + line * (texts.Count + 1);
        var left = x + 12 + width > plot.Right ? x - 12 - width : x + 12;
        var box = new Rect(Math.Max(plot.Left, left), plot.Top + 4, width, height);
        dc.DrawRoundedRectangle(TooltipBrush, new Pen(TooltipBorderBrush, 1), box, 8, 8);
        DrawText(dc, title, new Point(box.Left + pad, box.Top + pad + line / 2), TextBrush, align: -1);
        for (var i = 0; i < texts.Count; i++)
        {
            var y = box.Top + pad + line * (i + 1) + line / 2;
            dc.DrawRoundedRectangle(texts[i].s.Brush, null, new Rect(box.Left + pad, y - swatch / 2, swatch, swatch), 2, 2);
            dc.DrawText(texts[i].name, new Point(box.Left + pad + swatch + 6, y - texts[i].name.Height / 2));
            dc.DrawText(texts[i].value, new Point(box.Right - pad - texts[i].value.Width, y - texts[i].value.Height / 2));
        }
    }

    private static IReadOnlyList<double> Padded(IReadOnlyList<double> values, int count)
    {
        var padded = new double[count];
        for (var i = 0; i < Math.Min(values.Count, count); i++) padded[i] = values[i];
        return padded;
    }

    private FormattedText Format(string text, double size, Brush brush) =>
        new(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
            new Typeface(FontFamily, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), size, brush,
            VisualTreeHelper.GetDpi(this).PixelsPerDip);

    /// <param name="align">-1 gauche, 0 centré, 1 droite par rapport au point.</param>
    private void DrawText(DrawingContext dc, string text, Point anchor, Brush brush, int align)
    {
        var formatted = Format(text, 10, brush);
        var x = align switch { 1 => anchor.X - formatted.Width, 0 => anchor.X - formatted.Width / 2, _ => anchor.X };
        dc.DrawText(formatted, new Point(x, anchor.Y - formatted.Height / 2));
    }
}
