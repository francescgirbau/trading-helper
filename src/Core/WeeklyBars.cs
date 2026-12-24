namespace TradingHelper.Core;

/// <summary>Ajunta els dies de cada setmana en una sola vela, per veure períodes llargs.</summary>
public static class WeeklyBars
{
    /// <summary>Per a cada setmana, la posició del seu últim dia. Setmanes de dilluns a diumenge: el dia 1 (01/01/0001) era dilluns.</summary>
    public static int[] LastDays(IReadOnlyList<Bar> bars) =>
        [.. Enumerable.Range(0, bars.Count).Where(i => i == bars.Count - 1 || Week(bars[i]) != Week(bars[i + 1]))];

    /// <summary>Obertura del primer dia, tancament i data de l'últim, extrems de la setmana i volum total.</summary>
    public static IReadOnlyList<Bar> From(IReadOnlyList<Bar> bars) =>
        [.. bars.GroupBy(Week).Select(w =>
        {
            var last = w.Last();
            return new Bar(last.Date, last.Close, last.Adjusted, w.Max(b => b.High), w.Min(b => b.Low), w.First().Open, w.Sum(b => b.Volume));
        })];

    private static int Week(Bar b) => b.Date.DayNumber / 7;
}
