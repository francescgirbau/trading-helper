using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using TradingHelper.Core;

namespace TradingHelper.App.Views;

public readonly record struct ChartPoint(DateOnly Date, double Value);

/// <param name="Slot">Color fix de la sèrie: 0 = protagonista, 1 = referència o primera mitjana, 2 i 3 = altres mitjanes.</param>
public sealed record ChartSeries(string Name, IReadOnlyList<ChartPoint> Points, int Slot);

/// <summary>Gràfic de línies amb llegenda i, en passar-hi el ratolí, els valors del dia.</summary>
public sealed class LineChart : Control
{
    public static readonly StyledProperty<IReadOnlyList<ChartSeries>?> SeriesProperty =
        AvaloniaProperty.Register<LineChart, IReadOnlyList<ChartSeries>?>(nameof(Series));

    /// <summary>Suports i resistències: franges horitzontals amb el preu del mig.</summary>
    public static readonly StyledProperty<IReadOnlyList<PriceLevel>?> LevelsProperty =
        AvaloniaProperty.Register<LineChart, IReadOnlyList<PriceLevel>?>(nameof(Levels));

    /// <summary>Decimals dels valors de la llegenda.</summary>
    public static readonly StyledProperty<int> DecimalsProperty = AvaloniaProperty.Register<LineChart, int>(nameof(Decimals));

    private static readonly IBrush[] Colors = [Brush.Parse("#257DE0"), Brush.Parse("#F47230"), Brush.Parse("#1BAF7A"), Brush.Parse("#4A3AA7")];
    private static readonly IBrush Ink = Brush.Parse("#191919"), Muted = Brush.Parse("#5F6368");
    private static readonly IPen Grid = new Pen(Brush.Parse("#E3E5E8")), Cross = new Pen(Brush.Parse("#9AA0A6"));
    private static readonly Color SupportColor = Color.Parse("#137A3F"), ResistanceColor = Color.Parse("#B3261E");
    private static readonly IBrush LabelBack = new SolidColorBrush(Avalonia.Media.Colors.White, 0.85);
    private const double Left = 48, Right = 12, Bottom = 26;
    private double? _mouseX;

    static LineChart() => AffectsRender<LineChart>(SeriesProperty, DecimalsProperty, LevelsProperty);

    public IReadOnlyList<ChartSeries>? Series { get => GetValue(SeriesProperty); set => SetValue(SeriesProperty, value); }

    public IReadOnlyList<PriceLevel>? Levels { get => GetValue(LevelsProperty); set => SetValue(LevelsProperty, value); }
    public int Decimals { get => GetValue(DecimalsProperty); set => SetValue(DecimalsProperty, value); }

    protected override void OnPointerMoved(PointerEventArgs e) { _mouseX = e.GetPosition(this).X; InvalidateVisual(); }
    protected override void OnPointerExited(PointerEventArgs e) { _mouseX = null; InvalidateVisual(); }

    public override void Render(DrawingContext g)
    {
        g.FillRectangle(Brushes.White, new Rect(Bounds.Size)); // també fa que tot el gràfic rebi el ratolí
        var series = Series?.Where(s => s.Points.Count > 1).ToList();
        // En pantalles estretes la llegenda va en una columna, una sèrie per línia.
        var stacked = Bounds.Width < 520 || Bounds.Width < Left + 85 + (series?.Sum(s => Legend(s, s.Points[^1]).Width + 44) ?? 0);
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
            var t = Text(v.ToString(step < 1 ? "N2" : "N0", Format.Catalan), Muted);
            g.DrawText(t, new Point(Left - 8 - t.Width, Y(v) - t.Height / 2));
        }
        foreach (var level in Levels ?? [])
        {
            var color = level.Kind == LevelKind.Support ? SupportColor : ResistanceColor;
            double y0 = Math.Clamp(Y(level.High), top, top + h), y1 = Math.Clamp(Y(level.Low), top, top + h), middle = (y0 + y1) / 2;
            // Una zona molt estreta també s'ha de veure.
            if (y1 - y0 < 4) (y0, y1) = (middle - 2, middle + 2);
            g.FillRectangle(new SolidColorBrush(color, 0.16), new Rect(Left, y0, w, y1 - y0));
            g.DrawLine(new Pen(new SolidColorBrush(color), 1, DashStyle.Dash), new Point(Left, middle), new Point(Left + w, middle));
        }

        // Anys, o mesos si el gràfic és curt.
        var months = x1 - x0 < 550;
        var (from, to) = (DateOnly.FromDayNumber(x0), DateOnly.FromDayNumber(x1));
        double lastLabel = 0;
        for (var date = months ? new DateOnly(from.Year, from.Month, 1) : new DateOnly(from.Year + 1, 1, 1); date <= to; date = date.AddMonths(months ? 1 : 12))
        {
            var t = Text(months && date.Month != 1 ? Format.Month(date) : date.Year.ToString(CultureInfo.InvariantCulture), Muted);
            var x = X(date.DayNumber) - t.Width / 2;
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

        // Els noms van a sobre de les línies, amb fons blanc perquè es llegeixin.
        var lastBottom = double.NegativeInfinity;
        foreach (var level in (Levels ?? []).OrderByDescending(l => l.Middle))
        {
            var support = level.Kind == LevelKind.Support;
            var name = Bounds.Width < 520 ? (support ? "S" : "R") : support ? "Suport" : "Resistència"; // al mòbil, curt per no tapar el preu
            var t = Text($"{name} {level.Middle.ToString("N" + Decimals, Format.Catalan)}", new SolidColorBrush(support ? SupportColor : ResistanceColor), 11.5);
            var y = Math.Max(Math.Clamp(Y(level.Middle) - t.Height / 2, top, top + h - t.Height), lastBottom + 3);
            if (y + t.Height > top + h) continue;
            g.FillRectangle(LabelBack, new Rect(Left + 4, y - 1, t.Width + 8, t.Height + 2), 3);
            g.DrawText(t, new Point(Left + 8, y));
            lastBottom = y + t.Height;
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
            var t = Legend(s, point);
            g.DrawText(t, new Point(left + 22, line - t.Height / 2));
            if (stacked) line += 20; else left += t.Width + 44;
        }
        if (day is { } shown) g.DrawText(Text(Format.Date(DateOnly.FromDayNumber(shown)), Muted), new Point(left, line - 8));
    }

    private FormattedText Legend(ChartSeries s, ChartPoint point) => Text($"{s.Name}: {point.Value.ToString("N" + Decimals, Format.Catalan)}", Ink);

    private static FormattedText Text(string s, IBrush brush, double size = 13) =>
        new(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Typeface.Default, size, brush);

    private static double NiceStep(double raw)
    {
        if (raw <= 0) return 1;
        var power = Math.Pow(10, Math.Floor(Math.Log10(raw)));
        return (raw / power) switch { <= 1 => 1, <= 2 => 2, <= 5 => 5, _ => 10 } * power;
    }
}
