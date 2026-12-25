namespace TradingHelper.Core;

/// <summary>
/// Si una acció manté la força en la direcció que espera la idea. En una idea alcista es perd quan el preu tanca per sota
/// de l'EMA 50 i l'EMA 21 també hi és per sota, i es recupera quan totes dues hi tornen a ser per sobre. Mentre només es
/// compleix una cosa es manté l'estat anterior, perquè un sol dia dolent no la faci canviar.
/// </summary>
/// <param name="Up">La idea espera que el preu pugi.</param>
/// <param name="LostOn">Dia que va perdre la força. Null si la manté.</param>
public sealed record Momentum(bool Up, DateOnly? LostOn, double Fast, double Slow)
{
    /// <param name="bars">Només sessions tancades.</param>
    /// <returns>Null si no hi ha prou sessions o si encara no ha marcat mai cap direcció.</returns>
    public static Momentum? For(Idea idea, IReadOnlyList<Bar> bars)
    {
        var up = idea.Direction == Direction.Bullish || idea is { Direction: Direction.Watch, WatchBelow: false };
        var closes = bars.Select(b => b.Close).ToList();
        IReadOnlyList<double?> fast = Indicators.Ema(closes, 21), slow = Indicators.Ema(closes, 50);
        bool? strong = null;
        DateOnly? lost = null;
        for (var i = 0; i < bars.Count; i++)
        {
            if (fast[i] is not { } f || slow[i] is not { } s) continue;
            bool? now = closes[i] > s && f > s ? up : closes[i] < s && f < s ? !up : null;
            if (now is null || now == strong) continue;
            strong = now;
            lost = now.Value ? null : bars[i].Date;
        }
        return strong is null ? null : new(up, lost, fast[^1]!.Value, slow[^1]!.Value);
    }

    /// <summary>La força s'ha perdut des que hi ha la idea. Si ja no en tenia el primer dia, no n'ha perdut.</summary>
    public bool LostSince(Idea idea) => LostOn > idea.Date;
}
