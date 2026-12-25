using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using TradingHelper.Core;

namespace TradingHelper.App.Views;

public readonly record struct ChartPoint(DateOnly Date, double Value);

/// <param name="Slot">Color fix de la sèrie: 0 = protagonista, 1 = referència.</param>
public sealed record ChartSeries(string Name, IReadOnlyList<ChartPoint> Points, int Slot);

/// <summary>Gràfic de línies amb llegenda i, en passar-hi el ratolí, els valors del dia.</summary>
public sealed class LineChart : Control
{
    public static readonly StyledProperty<IReadOnlyList<ChartSeries>?> SeriesProperty =
        AvaloniaProperty.Register<LineChart, IReadOnlyList<ChartSeries>?>(nameof(Series));

    private static readonly IBrush[] Colors = [Brush.Parse("#257DE0"), Brush.Parse("#F47230")];
    internal static readonly IBrush Ink = Brush.Parse("#191919"), Muted = Brush.Parse("#5F6368");
    // Immutables: un llapis normal només el pot fer servir el fil que l'ha creat, i això feia fallar les proves de tant en tant.
    internal static readonly IPen Grid = new Pen(Brush.Parse("#E3E5E8")).ToImmutable(), Cross = new Pen(Brush.Parse("#9AA0A6")).ToImmutable();
    private const double Left = 48, Right = 12, Bottom = 26;
    private double? _mouseX;

    static LineChart() => AffectsRender<LineChart>(SeriesProperty);

    public IReadOnlyList<ChartSeries>? Series { get => GetValue(SeriesProperty); set => SetValue(SeriesProperty, value); }

    protected override void OnPointerMoved(PointerEventArgs e) { _mouseX = e.GetPosition(this).X; InvalidateVisual(); }
    protected override void OnPointerExited(PointerEventArgs e) { _mouseX = null; InvalidateVisual(); }

    public override void Render(DrawingContext g)
    {
        g.FillRectangle(Brushes.White, new Rect(Bounds.Size)); // també fa que tot el gràfic rebi el ratolí
        var series = Series?.Where(s => s.Points.Count > 1).ToList();
        // En pantalles estretes la llegenda va en una columna, una sèrie per línia.
        var stacked = Bounds.Width < 520;
        var top = stacked ? 14 + 20.0 * ((series?.Count ?? 0) + 1) : 34;
        double w = Bounds.Width - Left - Right, h = Bounds.Height - top - Bottom;
        if (series is null or [] || w < 50 || h < 50) return;

        int x0 = series.Min(s => s.Points[0].Date.DayNumber), x1 = series.Max(s => s.Points[^1].Date.DayNumber);
        double min = series.Min(s => s.Points.Min(p => p.Value)), max = series.Max(s => s.Points.Max(p => p.Value));
        var step = NiceStep((max - min) / 4);
        min = Math.Floor(min / step) * step;
        max = Math.Max(Math.Ceiling(max / step) * step, min + step);
        double X(int day) => Left + (double)(day - x0) / (x1 - x0) * w;
        double Y(double v) => top + (max - v) / (max - min) * h;

        for (var v = min; v <= max + step / 2; v += step)
        {
            g.DrawLine(Grid, new Point(Left, Y(v)), new Point(Left + w, Y(v)));
            var t = Text(v.ToString("N0", Format.Catalan), Muted);
            g.DrawText(t, new Point(Left - 8 - t.Width, Y(v) - t.Height / 2));
        }
        var firstYear = DateOnly.FromDayNumber(x0).Year + 1;
        var lastYear = DateOnly.FromDayNumber(x1).Year;
        double lastLabel = 0;
        for (var year = firstYear; year <= lastYear; year++)
        {
            var t = Text(year.ToString(CultureInfo.InvariantCulture), Muted);
            var x = X(new DateOnly(year, 1, 1).DayNumber) - t.Width / 2;
            if (x <= Left || x + t.Width >= Bounds.Width || x < lastLabel + 8) continue;
            g.DrawText(t, new Point(x, top + h + 6));
            lastLabel = x + t.Width;
        }

        foreach (var s in series.OrderByDescending(s => s.Slot))
        {
            var geometry = new StreamGeometry();
            using (var c = geometry.Open())
            {
                c.BeginFigure(new Point(X(s.Points[0].Date.DayNumber), Y(s.Points[0].Value)), false);
                foreach (var p in s.Points.Skip(1)) c.LineTo(new Point(X(p.Date.DayNumber), Y(p.Value)));
                c.EndFigure(false);
            }
            g.DrawGeometry(null, new Pen(Colors[s.Slot], 2, lineJoin: PenLineJoin.Round), geometry);
        }

        int? day = _mouseX is { } mx && mx >= Left && mx <= Left + w ? x0 + (int)Math.Round((mx - Left) / w * (x1 - x0)) : null;
        if (day is { } dd) g.DrawLine(Cross, new Point(X(dd), top), new Point(X(dd), top + h));

        // La llegenda ensenya l'últim valor o, amb el ratolí a sobre, el del dia assenyalat.
        double left = Left, line = 15;
        foreach (var s in series)
        {
            var point = day is { } d ? s.Points.LastOrDefault(p => p.Date.DayNumber <= d, s.Points[0]) : s.Points[^1];
            if (day is not null) g.DrawEllipse(Colors[s.Slot], new Pen(Brushes.White, 2), new Point(X(point.Date.DayNumber), Y(point.Value)), 5, 5);
            g.FillRectangle(Colors[s.Slot], new Rect(left, line - 1, 16, 3));
            var t = Text($"{s.Name}: {point.Value.ToString("N0", Format.Catalan)}", Ink);
            g.DrawText(t, new Point(left + 22, line - t.Height / 2));
            if (stacked) line += 20; else left += t.Width + 44;
        }
        if (day is { } shown) g.DrawText(Text(Format.Date(DateOnly.FromDayNumber(shown)), Muted), new Point(left, line - 8));
    }

    internal static FormattedText Text(string s, IBrush brush, double size = 13) =>
        new(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Typeface.Default, size, brush);

    internal static double NiceStep(double raw)
    {
        if (raw <= 0) return 1;
        var power = Math.Pow(10, Math.Floor(Math.Log10(raw)));
        return (raw / power) switch { <= 1 => 1, <= 2 => 2, <= 5 => 5, _ => 10 } * power;
    }
}
