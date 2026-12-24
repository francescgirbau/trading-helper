using Avalonia;
using Avalonia.Input;

namespace TradingHelper.App.Views;

/// <summary>Converteix el ratolí i els dits en dos moviments: arrossegar i apropar. Serveix per a les gràfiques i per a les imatges.</summary>
internal sealed class PanZoom(Action<Vector> pan, Action<Point, double> zoom)
{
    private readonly Dictionary<int, Point> _down = [];

    /// <summary>S'ha mogut prou perquè sigui un arrossegament i no un toc.</summary>
    public bool Dragging { get; private set; }

    public void Pressed(int id, Point p)
    {
        if (_down.Count == 0) Dragging = false;
        _down[id] = p;
    }

    public void Released(int id) => _down.Remove(id);

    public void Moved(int id, Point p)
    {
        if (!_down.TryGetValue(id, out var before)) return;
        if (_down.Count == 1)
        {
            if (!Dragging && Distance(before, p) < 6) return;
            Dragging = true;
            _down[id] = p;
            pan(p - before);
        }
        else if (_down.Count == 2)
        {
            Dragging = true;
            var other = _down.First(d => d.Key != id).Value;
            _down[id] = p;
            pan((p - before) / 2);
            // Amb els dits gairebé junts, un moviment petit faria un salt molt gran.
            if (Distance(before, other) > 20 && Distance(p, other) > 20) zoom((p + other) / 2, Distance(p, other) / Distance(before, other));
        }
    }

    public void Wheel(PointerWheelEventArgs e, Visual over)
    {
        zoom(e.GetPosition(over), Math.Pow(1.2, e.Delta.Y));
        e.Handled = true;
    }

    private static double Distance(Point a, Point b) => ((Vector)(a - b)).Length;
}

/// <summary>Quines veles es veuen: <paramref name="Count"/> veles, deixant-ne <paramref name="Back"/> de més noves fora per la dreta.</summary>
internal readonly record struct CandleWindow(double Back, double Count)
{
    private const double Fewest = 15;

    /// <param name="at">Punt que ha de quedar quiet, de 0 (esquerra) a 1 (dreta).</param>
    public CandleWindow Zoom(double at, double factor, int total)
    {
        var count = Math.Clamp(Count / factor, Math.Min(Fewest, total), total);
        return new CandleWindow(Back + (1 - at) * (Count - count), count).Fit(total);
    }

    /// <param name="share">Part de l'amplada que s'ha arrossegat. Cap a la dreta es veuen dies més antics.</param>
    public CandleWindow Pan(double share, int total) => (this with { Back = Back + share * Count }).Fit(total);

    private CandleWindow Fit(int total) => this with { Back = Math.Clamp(Back, 0, total - Count) };
}
