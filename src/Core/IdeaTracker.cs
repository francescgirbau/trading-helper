namespace TradingHelper.Core;

/// <param name="Edge">Avantatge respecte de l'índex, ja amb el signe girat si la idea era baixista.</param>
public sealed record IdeaOutcome(Idea Idea, DateOnly Entry, double Stock, double Index, double Edge, double? EdgeAfterMonth, double? EdgeAfterQuarter, int Sessions)
{
    public bool Beat => Edge > 0;
}

public sealed record AuthorRecord(string Author, int Ideas, int Beat, double AverageEdge, double MedianEdge)
{
    public double HitRate => (double)Beat / Ideas;
    public string Reliability => Ideas < 10 ? "massa poques idees" : Ideas < 30 ? "orientatiu" : "mostra raonable";
}

public static class IdeaTracker
{
    /// <summary>Retorna null si encara no hi ha hagut cap sessió completa després de la idea.</summary>
    public static IdeaOutcome? Evaluate(Idea idea, IReadOnlyList<Bar> stock, IReadOnlyList<Bar> index)
    {
        // S'entra al tancament de la sessió següent al missatge: és un preu que realment hauries pogut aconseguir.
        var start = FirstAfter(stock, idea.Date);
        if (start < 0 || start >= stock.Count - 1) return null;
        // Si les dades comencen molt després de la idea, el resultat no seria el de la idea.
        if (stock[start].Date.DayNumber - idea.Date.DayNumber > 10) return null;
        if (EdgeAt(stock.Count - 1) is not { } now) return null;
        return new(idea, stock[start].Date, now.Stock, now.Index, now.Edge, EdgeAt(start + 21)?.Edge, EdgeAt(start + 63)?.Edge, stock.Count - 1 - start);

        (double Stock, double Index, double Edge)? EdgeAt(int end)
        {
            if (end >= stock.Count) return null;
            int a = LastUpTo(index, stock[start].Date), b = LastUpTo(index, stock[end].Date);
            if (a < 0) return null;
            var s = stock[end].Adjusted / stock[start].Adjusted - 1;
            var x = index[b].Adjusted / index[a].Adjusted - 1;
            return (s, x, idea.Direction == Direction.Bullish ? s - x : x - s);
        }
    }

    /// <summary>Historial de cada autor. Repetir la mateixa acció en 30 dies compta com una sola idea.</summary>
    public static IReadOnlyList<AuthorRecord> ByAuthor(IEnumerable<IdeaOutcome> outcomes) =>
        outcomes.GroupBy(o => o.Idea.Author.Length == 0 ? "Sense autor" : o.Idea.Author)
            .Select(g =>
            {
                var edges = Distinct(g).Select(o => o.Edge).Order().ToList();
                var m = edges.Count / 2;
                return new AuthorRecord(g.Key, edges.Count, edges.Count(e => e > 0), edges.Average(),
                    edges.Count % 2 == 1 ? edges[m] : (edges[m - 1] + edges[m]) / 2);
            })
            .OrderByDescending(a => a.Ideas).ThenByDescending(a => a.MedianEdge).ToList();

    private static IEnumerable<IdeaOutcome> Distinct(IEnumerable<IdeaOutcome> outcomes)
    {
        foreach (var same in outcomes.GroupBy(o => (o.Idea.Symbol, o.Idea.Direction)))
        {
            DateOnly? last = null;
            foreach (var o in same.OrderBy(o => o.Idea.Date))
            {
                if (last is { } l && o.Idea.Date.DayNumber - l.DayNumber < 30) continue;
                last = o.Idea.Date;
                yield return o;
            }
        }
    }

    private static int FirstAfter(IReadOnlyList<Bar> bars, DateOnly date)
    {
        for (var i = 0; i < bars.Count; i++) if (bars[i].Date > date) return i;
        return -1;
    }

    private static int LastUpTo(IReadOnlyList<Bar> bars, DateOnly date)
    {
        for (var i = bars.Count - 1; i >= 0; i--) if (bars[i].Date <= date) return i;
        return -1;
    }
}
