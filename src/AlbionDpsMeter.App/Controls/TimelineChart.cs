using System.Globalization;
using System.Windows;
using System.Windows.Media;
using AlbionDpsMeter.Core.Meter;

namespace AlbionDpsMeter.App.Controls;

/// <summary>Courbe par seconde (dégâts en ligne pleine, soins en ligne secondaire), dessinée à la main : pas de lib externe.</summary>
public sealed class TimelineChart : FrameworkElement
{
    public static readonly DependencyProperty ValuesProperty = Register(nameof(Values), typeof(IReadOnlyList<double>), null);
    public static readonly DependencyProperty SecondaryValuesProperty = Register(nameof(SecondaryValues), typeof(IReadOnlyList<double>), null);
    public static readonly DependencyProperty LineBrushProperty = Register(nameof(LineBrush), typeof(Brush), Brushes.MediumPurple);
    public static readonly DependencyProperty FillBrushProperty = Register(nameof(FillBrush), typeof(Brush), null);
    public static readonly DependencyProperty SecondaryBrushProperty = Register(nameof(SecondaryBrush), typeof(Brush), Brushes.MediumSeaGreen);
    public static readonly DependencyProperty GridBrushProperty = Register(nameof(GridBrush), typeof(Brush), Brushes.DimGray);
    public static readonly DependencyProperty TextBrushProperty = Register(nameof(TextBrush), typeof(Brush), Brushes.Gray);
    public static readonly DependencyProperty FontFamilyProperty = Register(nameof(FontFamily), typeof(FontFamily), new FontFamily("Segoe UI"));

    private const double LabelWidth = 42;
    private const double LabelHeight = 16;

    public IReadOnlyList<double>? Values { get => (IReadOnlyList<double>?)GetValue(ValuesProperty); set => SetValue(ValuesProperty, value); }
    public IReadOnlyList<double>? SecondaryValues { get => (IReadOnlyList<double>?)GetValue(SecondaryValuesProperty); set => SetValue(SecondaryValuesProperty, value); }
    public Brush LineBrush { get => (Brush)GetValue(LineBrushProperty); set => SetValue(LineBrushProperty, value); }
    public Brush? FillBrush { get => (Brush?)GetValue(FillBrushProperty); set => SetValue(FillBrushProperty, value); }
    public Brush SecondaryBrush { get => (Brush)GetValue(SecondaryBrushProperty); set => SetValue(SecondaryBrushProperty, value); }
    public Brush GridBrush { get => (Brush)GetValue(GridBrushProperty); set => SetValue(GridBrushProperty, value); }
    public Brush TextBrush { get => (Brush)GetValue(TextBrushProperty); set => SetValue(TextBrushProperty, value); }
    public FontFamily FontFamily { get => (FontFamily)GetValue(FontFamilyProperty); set => SetValue(FontFamilyProperty, value); }

    private static DependencyProperty Register(string name, Type type, object? defaultValue) =>
        DependencyProperty.Register(name, type, typeof(TimelineChart),
            new FrameworkPropertyMetadata(defaultValue, FrameworkPropertyMetadataOptions.AffectsRender));

    protected override void OnRender(DrawingContext dc)
    {
        var width = ActualWidth;
        var height = ActualHeight;
        if (width < LabelWidth + 20 || height < LabelHeight * 2 + 10) return;

        // Fond transparent : la zone reste « cliquable » et les infobulles fonctionnent.
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, width, height));

        var primary = Values ?? Array.Empty<double>();
        var secondary = SecondaryValues ?? Array.Empty<double>();
        var count = Math.Max(primary.Count, secondary.Count);
        var max = Math.Max(primary.DefaultIfEmpty(0).Max(), secondary.DefaultIfEmpty(0).Max());
        var top = MeterFormat.NiceCeiling(max);

        var plot = new Rect(LabelWidth, 4, width - LabelWidth - 6, height - LabelHeight - 8);
        var grid = new Pen(GridBrush, 1) { DashStyle = DashStyles.Dot };
        grid.Freeze();

        // Lignes horizontales à valeurs rondes ; une étiquette sur deux si la courbe est petite.
        var divisions = MeterFormat.AxisDivisions(top);
        for (var i = 0; i <= divisions; i++)
        {
            var y = Math.Round(plot.Bottom - plot.Height * i / divisions) + 0.5;
            dc.DrawLine(grid, new Point(plot.Left, y), new Point(plot.Right, y));
            var labelled = i == 0 || i == divisions || plot.Height / divisions >= 22;
            if (labelled && (top > 0 || i == 0))
                DrawText(dc, MeterFormat.Compact(top * i / divisions), new Point(plot.Left - 6, y), alignRight: true);
        }

        // Axe du temps : début, milieu, fin.
        var seconds = Math.Max(0, count - 1);
        for (var i = 0; i <= 2; i++)
        {
            var x = plot.Left + plot.Width * i / 2;
            var label = MeterFormat.Duration(TimeSpan.FromSeconds(Math.Round(seconds * i / 2.0)));
            DrawText(dc, label, new Point(x, plot.Bottom + LabelHeight / 2 + 3), alignRight: i == 2, center: i == 1);
        }

        if (count < 2 || top <= 0) return;

        // Un point par pixel au plus (pics gardés) : un long combat ne se dessine pas seconde par seconde.
        var buckets = Math.Max(2, (int)plot.Width);
        var drawCount = Math.Min(count, buckets);
        if (secondary.Any(v => v > 0)) DrawSeries(dc, MeterFormat.Decimate(Padded(secondary, count), buckets), drawCount, top, plot, SecondaryBrush, null);
        DrawSeries(dc, MeterFormat.Decimate(Padded(primary, count), buckets), drawCount, top, plot, LineBrush, FillBrush);
    }

    /// <summary>Même longueur pour les deux courbes : la réduction les découpe alors aux mêmes instants.</summary>
    private static IReadOnlyList<double> Padded(IReadOnlyList<double> values, int count)
    {
        if (values.Count >= count) return values;
        var padded = new double[count];
        for (var i = 0; i < values.Count; i++) padded[i] = values[i];
        return padded;
    }

    private static void DrawSeries(DrawingContext dc, IReadOnlyList<double> values, int count, double top, Rect plot, Brush line, Brush? fill)
    {
        if (values.Count < 2) return;

        Point At(int i) => new(plot.Left + plot.Width * i / (count - 1), plot.Bottom - plot.Height * Math.Clamp(values[i] / top, 0, 1));

        if (fill is not null)
        {
            var area = new StreamGeometry();
            using (var ctx = area.Open())
            {
                ctx.BeginFigure(new Point(plot.Left, plot.Bottom), true, true);
                for (var i = 0; i < values.Count; i++) ctx.LineTo(At(i), false, false);
                ctx.LineTo(new Point(At(values.Count - 1).X, plot.Bottom), false, false);
            }
            area.Freeze();
            dc.DrawGeometry(fill, null, area);
        }

        var path = new StreamGeometry();
        using (var ctx = path.Open())
        {
            ctx.BeginFigure(At(0), false, false);
            for (var i = 1; i < values.Count; i++) ctx.LineTo(At(i), true, true);
        }
        path.Freeze();
        var pen = new Pen(line, 2) { LineJoin = PenLineJoin.Round };
        pen.Freeze();
        dc.DrawGeometry(null, pen, path);
    }

    private void DrawText(DrawingContext dc, string text, Point anchor, bool alignRight = false, bool center = false)
    {
        if (text.Length == 0) return;
        var formatted = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
            new Typeface(FontFamily, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), 10, TextBrush,
            VisualTreeHelper.GetDpi(this).PixelsPerDip);
        var x = alignRight ? anchor.X - formatted.Width : center ? anchor.X - formatted.Width / 2 : anchor.X;
        dc.DrawText(formatted, new Point(x, anchor.Y - formatted.Height / 2));
    }
}
