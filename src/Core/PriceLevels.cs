namespace TradingHelper.Core;

public enum LevelKind { Support, Resistance }

/// <summary>Una zona de preus on l'acció ha girat més d'una vegada.</summary>
/// <param name="Touches">Quantes vegades hi ha girat.</param>
/// <param name="LastTouch">L'últim dia que hi va girar.</param>
public sealed record PriceLevel(LevelKind Kind, double Low, double High, int Touches, DateOnly LastTouch)
{
    public double Middle => (Low + High) / 2;
}

/// <summary>
/// Suports i resistències aproximats. Busca els dies en què el preu fa un màxim o un mínim respecte dels del voltant
/// i ajunta els que són gairebé al mateix preu. Una zona val si el preu hi ha girat almenys dues vegades.
/// </summary>
public static class PriceLevels
{
    /// <summary>Sessions a cada banda que han de quedar per sota (màxim) o per sobre (mínim). També vol dir que un gir no es coneix fins 5 sessions després.</summary>
    private const int Side = 5;
    private const int MinimumTouches = 2;

    /// <summary>Les zones més properes al preu actual, fins a <paramref name="perSide"/> per sota i per sobre, de la més propera a la més llunyana.</summary>
    public static IReadOnlyList<PriceLevel> Find(IReadOnlyList<Bar> bars, int perSide = 2)
    {
        if (bars.Count == 0) return [];
        var from = bars[^1].Date.AddYears(-1);
        var recent = bars.Where(b => b.Date >= from).ToList();
        if (recent.Count < 4 * Side) return [];

        var price = recent[^1].Close;
        // Com més es mou l'acció cada dia, més amples són les zones.
        var tolerance = Math.Clamp(recent.TakeLast(60).Average(b => (Top(b) - Bottom(b)) / b.Close), 0.01, 0.04) * price;

        var zones = new List<List<(double Price, DateOnly Date)>>();
        foreach (var turn in Turns(recent).OrderBy(t => t.Price))
        {
            // Es compara amb el primer de la zona, perquè la zona no es pugui anar allargant.
            if (zones.Count > 0 && turn.Price - zones[^1][0].Price <= tolerance) zones[^1].Add(turn);
            else zones.Add([turn]);
        }

        var levels = zones.Where(z => z.Count >= MinimumTouches).Select(z =>
        {
            double low = z[0].Price, high = z[^1].Price;
            return new PriceLevel((low + high) / 2 <= price ? LevelKind.Support : LevelKind.Resistance, low, high, z.Count, z.Max(t => t.Date));
        }).ToList();
        return levels.Where(l => l.Kind == LevelKind.Support).OrderByDescending(l => l.Middle).Take(perSide)
            .Concat(levels.Where(l => l.Kind == LevelKind.Resistance).OrderBy(l => l.Middle).Take(perSide)).ToList();
    }

    private static IEnumerable<(double Price, DateOnly Date)> Turns(List<Bar> bars)
    {
        for (var i = Side; i < bars.Count - Side; i++)
        {
            bool isTop = true, isBottom = true;
            for (var j = i - Side; j <= i + Side; j++)
            {
                if (j == i) continue;
                // Si dos dies tenen el mateix extrem, només compta el primer.
                if (j < i ? Top(bars[j]) >= Top(bars[i]) : Top(bars[j]) > Top(bars[i])) isTop = false;
                if (j < i ? Bottom(bars[j]) <= Bottom(bars[i]) : Bottom(bars[j]) < Bottom(bars[i])) isBottom = false;
            }
            if (isTop) yield return (Top(bars[i]), bars[i].Date);
            if (isBottom) yield return (Bottom(bars[i]), bars[i].Date);
        }
    }

    private static double Top(Bar b) => b.High > 0 ? b.High : b.Close;
    private static double Bottom(Bar b) => b.Low > 0 ? b.Low : b.Close;
}
