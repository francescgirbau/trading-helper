using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using TradingHelper.Core;

namespace TradingHelper.App.Views;

/// <param name="Weekly">Cada vela és una setmana, amb la data de l'últim dia.</param>
/// <param name="Watched">Nivells de les idees per vigilar.</param>
/// <param name="Bars">Tota la història. El gràfic n'ensenya les últimes <paramref name="Sessions"/>.</param>
public sealed record CandleData(IReadOnlyList<Bar> Bars, IReadOnlyList<MovingAverage> Averages, IReadOnlyList<PriceLevel> Levels, int Sessions, IReadOnlyList<double> Watched, BollingerBands Bands, bool Weekly = false);

/// <summary>Veles japoneses amb mitjanes, suports i resistències i, a sota, el volum. Amb el ratolí o el dit a sobre, ensenya els valors del dia.</summary>
public sealed class CandleChart : Control
{
    public static readonly StyledProperty<CandleData?> DataProperty = AvaloniaProperty.Register<CandleChart, CandleData?>(nameof(Data));

    // La vela que puja és més clara que la que baixa, perquè també es distingeixin sense veure bé els colors.
    private static readonly Color UpColor = Color.Parse("#2FB574"), DownColor = Color.Parse("#B3261E");
    private static readonly IBrush Up = new SolidColorBrush(UpColor).ToImmutable(), Down = new SolidColorBrush(DownColor).ToImmutable();
    private static readonly IBrush UpVolume = new SolidColorBrush(UpColor, 0.55).ToImmutable(), DownVolume = new SolidColorBrush(DownColor, 0.55).ToImmutable();
    private static readonly IBrush[] AverageColors = [Brush.Parse("#F47230"), Brush.Parse("#257DE0"), Brush.Parse("#4A3AA7")];
    private static readonly Color SupportColor = Color.Parse("#137A3F"), ResistanceColor = Color.Parse("#B3261E");
    private static readonly Color BandColor = Color.Parse("#0E7C86");
    private static readonly IBrush Band = new SolidColorBrush(BandColor).ToImmutable(), BandFill = new SolidColorBrush(BandColor, 0.07).ToImmutable();
    private static readonly IBrush LabelBack = new SolidColorBrush(Colors.White, 0.85).ToImmutable();
    private const double Left = 48, Right = 12, Bottom = 26, Line = 20;
    /// <summary>Per a la vista ampliada: la roda, els dits i arrossegar canvien les veles que es veuen.</summary>
    public static readonly StyledProperty<bool> CanZoomProperty = AvaloniaProperty.Register<CandleChart, bool>(nameof(CanZoom));

    public static readonly StyledProperty<bool> ShowBandsProperty = AvaloniaProperty.Register<CandleChart, bool>(nameof(ShowBands), true);

    private readonly PanZoom _gestures;
    private CandleWindow? _window;
    private double? _x;

    static CandleChart()
    {
        AffectsRender<CandleChart>(DataProperty, ShowBandsProperty);
        DataProperty.Changed.AddClassHandler<CandleChart>((c, _) => (c._x, c._window) = (null, null));
    }

    public CandleChart() => _gestures = new(
        d => Show(Window.Pan(d.X / PlotWidth, Data?.Bars.Count ?? 0)),
        (p, factor) => Show(Window.Zoom(Math.Clamp((p.X - Left) / PlotWidth, 0, 1), factor, Data?.Bars.Count ?? 0)));

    /// <summary>Dibuixa les bandes de Bollinger.</summary>
    public bool ShowBands { get => GetValue(ShowBandsProperty); set => SetValue(ShowBandsProperty, value); }
    public bool CanZoom { get => GetValue(CanZoomProperty); set => SetValue(CanZoomProperty, value); }

    private double PlotWidth => Math.Max(1, Bounds.Width - Left - Right);
    internal CandleWindow Window => _window ?? new(0, Math.Min(Data?.Sessions ?? 0, Data?.Bars.Count ?? 0));

    private void Show(CandleWindow window)
    {
        if (Data is null) return;
        _window = window;
        InvalidateVisual();
    }

    public CandleData? Data { get => GetValue(DataProperty); set => SetValue(DataProperty, value); }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        if (CanZoom) _gestures.Pressed(e.Pointer.Id, e.GetPosition(this));
        Point(e);
    }
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        if (CanZoom) _gestures.Moved(e.Pointer.Id, e.GetPosition(this));
        Point(e);
    }
    protected override void OnPointerReleased(PointerReleasedEventArgs e) => _gestures.Released(e.Pointer.Id);
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e) => _gestures.Released(e.Pointer.Id);
    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        if (CanZoom) _gestures.Wheel(e, this);
    }
    protected override void OnPointerExited(PointerEventArgs e)
    {
        // Al mòbil, el dia tocat es queda marcat quan s'aixeca el dit.
        if (e.Pointer.Type == PointerType.Touch) return;
        _x = null;
        InvalidateVisual();
    }
    private void Point(PointerEventArgs e) { _x = e.GetPosition(this).X; InvalidateVisual(); }

    public override void Render(DrawingContext g)
    {
        g.FillRectangle(Brushes.White, new Rect(Bounds.Size)); // també fa que tot el gràfic rebi el ratolí
        if (Data is not { Bars.Count: > 1 } data) return;
        // Tot el que hi ha després de l'última vela visible no existeix per al dibuix.
        var window = Window;
        var end = data.Bars.Count - (int)Math.Round(window.Back);
        var count = Math.Clamp((int)Math.Round(window.Count), 2, end);
        if (end < data.Bars.Count)
            data = data with { Bars = [.. data.Bars.Take(end)], Averages = [.. data.Averages.Select(a => a with { Values = [.. a.Values.Take(end)] })], Bands = data.Bands.At(Enumerable.Range(0, end)) };
        var bars = data.Bars;
        var first = end - count;
        var w = Bounds.Width - Left - Right;
        if (w < 50) return;

        var slot = w / count;
        double X(int i) => Left + (i - first + 0.5) * slot;
        var pointed = _x is { } mx && mx >= Left && mx <= Left + w ? Math.Min(bars.Count - 1, first + (int)((mx - Left) / slot)) : (int?)null;
        var shown = pointed ?? bars.Count - 1;

        // L'alçada reservada no depèn del dia assenyalat, perquè el gràfic no salti.
        var legend = Legend(data, shown);
        var rows = Math.Max(Flow(null, legend, w), Flow(null, Legend(data, bars.Count - 1), w));
        var top = 14 + Line * rows;
        var volumeMax = Enumerable.Range(first, count).Max(i => bars[i].Volume);
        var area = Bounds.Height - top - Bottom;
        var volumeHeight = volumeMax > 0 ? area * 0.2 : 0;
        var h = area - (volumeHeight > 0 ? volumeHeight + 12 : 0);
        if (h < 50) return;
        Flow(g, legend, w);

        var (min, max) = Range(data, first);
        var step = LineChart.NiceStep((max - min) / 4);
        double Y(double v) => top + (max - v) / (max - min) * h;

        for (var v = Math.Ceiling(min / step) * step; v <= max; v += step)
        {
            g.DrawLine(LineChart.Grid, new Point(Left, Y(v)), new Point(Left + w, Y(v)));
            var t = LineChart.Text(v.ToString(step < 1 ? "N2" : "N0", Format.Catalan), LineChart.Muted);
            g.DrawText(t, new Point(Left - 8 - t.Width, Y(v) - t.Height / 2));
        }
        DrawMonths(g, bars, first, X, top + area + 6);

        var visible = data.Levels.Where(l => l.Middle >= min && l.Middle <= max).OrderByDescending(l => l.Middle).ToList();
        foreach (var level in visible)
        {
            var color = level.Kind == LevelKind.Support ? SupportColor : ResistanceColor;
            double y0 = Math.Max(Y(level.High), top), y1 = Math.Min(Y(level.Low), top + h), middle = Y(level.Middle);
            // Una zona molt estreta també s'ha de veure.
            if (y1 - y0 < 4) (y0, y1) = (middle - 2, middle + 2);
            g.FillRectangle(new SolidColorBrush(color, 0.14), new Rect(Left, y0, w, y1 - y0));
            g.DrawLine(new Pen(new SolidColorBrush(color), 1, DashStyle.Dash), new Point(Left, middle), new Point(Left + w, middle));
        }

        if (ShowBands)
            using (g.PushClip(new Rect(Left, top, w, h)))
                DrawBands(g, data.Bands, first, X, Y);

        var body = Math.Max(1, Math.Min(slot * 0.7, 14));
        for (var i = first; i < bars.Count; i++)
        {
            var b = bars[i];
            var rises = b.Close >= b.Open;
            g.DrawLine(new Pen(rises ? Up : Down), new Point(X(i), Y(b.High)), new Point(X(i), Y(b.Low)));
            double y0 = Y(Math.Max(b.Open, b.Close)), y1 = Y(Math.Min(b.Open, b.Close));
            g.FillRectangle(rises ? Up : Down, new Rect(X(i) - body / 2, y0, body, Math.Max(1, y1 - y0)));
            if (volumeHeight <= 0) continue;
            var height = b.Volume / volumeMax * volumeHeight;
            g.FillRectangle(rises ? UpVolume : DownVolume, new Rect(X(i) - body / 2, top + area - height, body, height));
        }
        if (volumeHeight > 0)
        {
            var baseline = top + area;
            g.DrawLine(LineChart.Grid, new Point(Left, baseline), new Point(Left + w, baseline));
            var t = LineChart.Text(Volume(volumeMax), LineChart.Muted, 11.5);
            g.DrawText(t, new Point(Left - 8 - t.Width, baseline - volumeHeight - 2));
            var name = LineChart.Text("Vol.", LineChart.Muted, 11.5);
            g.DrawText(name, new Point(Left - 8 - name.Width, baseline - name.Height));
        }

        using (g.PushClip(new Rect(Left, top, w, h)))
            for (var a = 0; a < data.Averages.Count; a++)
                DrawAverage(g, data.Averages[a].Values, first, X, Y, AverageColors[a % AverageColors.Length]);

        DrawLevelNames(g, visible, Y, top, h);
        foreach (var level in data.Watched.Where(l => l >= min && l <= max))
        {
            // Al costat dels noms dels suports i les resistències, i lluny de les últimes veles, que són les que importen.
            g.DrawLine(new Pen(LineChart.Ink, 1.5), new Point(Left, Y(level)), new Point(Left + w, Y(level)));
            var t = LineChart.Text($"{(Bounds.Width < 520 ? "Vigilar" : "A vigilar")} {Price(level)}", LineChart.Ink, 11.5);
            var x = Left + (Bounds.Width < 520 ? 75 : 145);
            var at = Math.Clamp(Y(level) - t.Height - 3, top, top + h - t.Height);
            g.FillRectangle(LabelBack, new Rect(x - 4, at - 1, t.Width + 8, t.Height + 2), 3);
            g.DrawText(t, new Point(x, at));
        }
        if (pointed is { } p)
        {
            g.DrawLine(LineChart.Cross, new Point(X(p), top), new Point(X(p), top + area));
            g.DrawLine(LineChart.Cross, new Point(Left, Y(bars[p].Close)), new Point(Left + w, Y(bars[p].Close)));
        }
    }

    /// <summary>Els preus manen. Les mitjanes i els nivells només amplien l'escala si són a prop, perquè no aixafin les veles.</summary>
    private (double Min, double Max) Range(CandleData data, int first)
    {
        double low = double.MaxValue, high = double.MinValue;
        for (var i = first; i < data.Bars.Count; i++) (low, high) = (Math.Min(low, data.Bars[i].Low), Math.Max(high, data.Bars[i].High));
        var span = Math.Max(high - low, high * 0.01);
        double min = low, max = high;
        foreach (var v in data.Levels.SelectMany(l => new[] { l.Low, l.High }).Concat(data.Watched).Concat(data.Averages.Select(a => a.Values).Concat(ShowBands ? [data.Bands.Upper, data.Bands.Lower] : []).SelectMany(a => a.Skip(first).OfType<double>())))
        {
            if (v < min && v > low - span * 0.35) min = v;
            if (v > max && v < high + span * 0.35) max = v;
        }
        return (min - span * 0.03, max + span * 0.03);
    }

    /// <summary>Darrere de les veles: la zona entre les bandes, una mica pintada, i les dues vores.</summary>
    private static void DrawBands(DrawingContext g, BollingerBands bands, int first, Func<int, double> x, Func<double, double> y)
    {
        var days = Enumerable.Range(first, bands.Upper.Count - first).Where(i => bands.Upper[i] is not null).ToList();
        if (days.Count < 2) return;
        var up = days.Select(i => new Point(x(i), y(bands.Upper[i]!.Value))).ToList();
        var low = days.Select(i => new Point(x(i), y(bands.Lower[i]!.Value))).ToList();
        g.DrawGeometry(BandFill, null, new PolylineGeometry([.. up, .. low.AsEnumerable().Reverse()], true));
        foreach (var edge in new[] { up, low }) g.DrawGeometry(null, new Pen(Band, 1.2, lineJoin: PenLineJoin.Round), new PolylineGeometry(edge, false));
    }

    private static void DrawAverage(DrawingContext g, IReadOnlyList<double?> values, int first, Func<int, double> x, Func<double, double> y, IBrush brush)
    {
        var start = first;
        while (start < values.Count && values[start] is null) start++;
        if (start >= values.Count - 1) return;
        var geometry = new StreamGeometry();
        using (var c = geometry.Open())
        {
            c.BeginFigure(new Point(x(start), y(values[start]!.Value)), false);
            for (var i = start + 1; i < values.Count; i++) c.LineTo(new Point(x(i), y(values[i]!.Value)));
            c.EndFigure(false);
        }
        g.DrawGeometry(null, new Pen(brush, 1.8, lineJoin: PenLineJoin.Round), geometry);
    }

    private void DrawMonths(DrawingContext g, IReadOnlyList<Bar> bars, int first, Func<int, double> x, double y)
    {
        double last = 0;
        // En un període llarg, només alguns mesos, perquè el nom de cada any sempre hi càpiga.
        var every = bars[^1].Date.DayNumber - bars[first].Date.DayNumber < 400 ? 1 : Bounds.Width < 520 ? 6 : 3;
        for (var i = first + 1; i < bars.Count; i++)
        {
            var date = bars[i].Date;
            if (date.Month == bars[i - 1].Date.Month || (date.Month - 1) % every != 0) continue;
            var t = LineChart.Text(date.Month == 1 ? date.Year.ToString(Format.Catalan) : Format.Month(date), LineChart.Muted);
            var left = x(i) - t.Width / 2;
            if (left < last + 8 || left < Left - 8 || left + t.Width > Bounds.Width) continue;
            g.DrawText(t, new Point(left, y));
            last = left + t.Width;
        }
    }

    /// <summary>Els noms van a sobre de les línies, amb fons blanc perquè es llegeixin.</summary>
    private void DrawLevelNames(DrawingContext g, List<PriceLevel> levels, Func<double, double> y, double top, double height)
    {
        var bottom = double.NegativeInfinity;
        foreach (var level in levels)
        {
            var support = level.Kind == LevelKind.Support;
            var name = Bounds.Width < 520 ? (support ? "S" : "R") : support ? "Suport" : "Resistència"; // al mòbil, curt per no tapar el preu
            var t = LineChart.Text($"{name} {Price(level.Middle)}", new SolidColorBrush(support ? SupportColor : ResistanceColor), 11.5);
            var at = Math.Max(Math.Clamp(y(level.Middle) - t.Height / 2, top, top + height - t.Height), bottom + 3);
            if (at + t.Height > top + height) continue;
            g.FillRectangle(LabelBack, new Rect(Left + 4, at - 1, t.Width + 8, t.Height + 2), 3);
            g.DrawText(t, new Point(Left + 8, at));
            bottom = at + t.Height;
        }
    }

    private List<(IBrush? Mark, string Text)> Legend(CandleData data, int i)
    {
        var b = data.Bars[i];
        var change = i > 0 ? $" ({Format.Percent(b.Close / data.Bars[i - 1].Close - 1)})" : "";
        List<(IBrush?, string)> items =
        [
            (null, data.Weekly ? $"Setmana fins al {Format.Date(b.Date)}" : Format.Date(b.Date)), (null, $"Obre {Price(b.Open)}"), (null, $"Màx. {Price(b.High)}"), (null, $"Mín. {Price(b.Low)}"),
            (null, $"Tanca {Price(b.Close)}{change}"),
        ];
        if (b.Volume > 0) items.Add((null, $"Volum {Volume(b.Volume)}"));
        for (var a = 0; a < data.Averages.Count; a++)
            items.Add((AverageColors[a % AverageColors.Length], $"{data.Averages[a].Name}: {(data.Averages[a].Values[i] is { } v ? Price(v) : "–")}"));
        if (ShowBands) items.Add((Band, $"Bollinger: {(data.Bands.Lower[i] is { } low && data.Bands.Upper[i] is { } up ? $"{Price(low)} i {Price(up)}" : "–")}"));
        return items;
    }

    /// <summary>Escriu els textos un darrere l'altre i salta de línia quan no hi caben. Sense <paramref name="g"/>, només compta les línies.</summary>
    private static int Flow(DrawingContext? g, List<(IBrush? Mark, string Text)> items, double width)
    {
        double x = 0;
        var row = 0;
        foreach (var (mark, text) in items)
        {
            var t = LineChart.Text(text, LineChart.Ink);
            var needed = t.Width + (mark is null ? 0 : 22);
            // Les mitjanes comencen línia, separades dels preus del dia.
            if (x > 0 && (x + needed > width || (mark is not null && ReferenceEquals(mark, AverageColors[0])))) (x, row) = (0, row + 1);
            if (g is not null)
            {
                var middle = 12 + row * Line;
                if (mark is not null) g.FillRectangle(mark, new Rect(Left + x, middle - 1, 16, 3));
                g.DrawText(t, new Point(Left + x + (mark is null ? 0 : 22), middle - t.Height / 2));
            }
            x += needed + 14;
        }
        return row + 1;
    }

    private static string Price(double v) => v.ToString("N2", Format.Catalan);

    /// <summary>En milers (K) o milions (M), com a la majoria de gràfiques.</summary>
    internal static string Volume(double v) => v switch
    {
        >= 1e8 => (v / 1e6).ToString("N0", Format.Catalan) + " M",
        >= 1e6 => (v / 1e6).ToString("N1", Format.Catalan) + " M",
        >= 1e3 => (v / 1e3).ToString("N0", Format.Catalan) + " K",
        _ => v.ToString("N0", Format.Catalan),
    };
}
