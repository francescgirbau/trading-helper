using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace TradingHelper.App.Views;

/// <summary>Línia petita, sense eixos, per veure cap a on ha anat un preu. El color diu si acaba més amunt o més avall d'on comença.</summary>
public sealed class Sparkline : Control
{
    public static readonly StyledProperty<IReadOnlyList<double>?> ValuesProperty = AvaloniaProperty.Register<Sparkline, IReadOnlyList<double>?>(nameof(Values));

    static Sparkline() => AffectsRender<Sparkline>(ValuesProperty);

    public IReadOnlyList<double>? Values { get => GetValue(ValuesProperty); set => SetValue(ValuesProperty, value); }

    public override void Render(DrawingContext g)
    {
        if (Values is not { Count: > 1 } v) return;
        const double pad = 2;
        double low = v.Min(), range = v.Max() - low;
        Point At(int i) => new(pad + (Bounds.Width - 2 * pad) * i / (v.Count - 1),
            range > 0 ? pad + (Bounds.Height - 2 * pad) * (1 - (v[i] - low) / range) : Bounds.Height / 2);
        var shape = new StreamGeometry();
        using (var s = shape.Open())
        {
            s.BeginFigure(At(0), false);
            for (var i = 1; i < v.Count; i++) s.LineTo(At(i));
            s.EndFigure(false);
        }
        g.DrawGeometry(null, new Pen(v[^1] >= v[0] ? Tone.Good : Tone.Bad, 1.6), shape);
    }
}
