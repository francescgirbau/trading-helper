using System.Text.RegularExpressions;

namespace TradingHelper.Core;

public enum PlanState { None, NeedsEntry, Waiting, Open, TargetHit, StopHit, NeedsLevel, Watching, Crossed }

/// <param name="Return">Guany de l'operació fins ara o fins que es va tancar, ja amb el signe girat si és baixista.</param>
/// <param name="Cross">Només en les idees per vigilar que ja han passat el nivell.</param>
public sealed record PlanResult(PlanState State, DateOnly? Entered = null, DateOnly? Exited = null, double? Return = null, LevelCross? Cross = null);

/// <param name="Up">Cap amunt o cap avall.</param>
/// <param name="VolumeRatio">Volum d'aquell dia respecte de la mitjana de les 50 sessions anteriors.</param>
/// <param name="Holds">L'últim preu encara és a l'altra banda del nivell.</param>
/// <param name="IsLastBar">Va passar a l'última sessió que tenim, que potser encara no ha tancat.</param>
public sealed record LevelCross(DateOnly Date, bool Up, double? VolumeRatio, bool Holds, bool IsLastBar);

/// <summary>Segueix una idea del tipus «entra si torna a tal preu, amb stop a tal altre».</summary>
public static partial class TradePlan
{
    [GeneratedRegex(@"\b(retroc[eé]s\w*|acerc\w+|acost\w+|pullback|ruptura|breakout|entrada|entrar|entry|stop|ema\w*)\b", RegexOptions.IgnoreCase)]
    private static partial Regex ConditionalWords();

    /// <summary>El missatge diu que cal esperar un preu, no comprar ara.</summary>
    public static bool LooksConditional(string text) => ConditionalWords().IsMatch(text);

    /// <summary>Error de coherència entre els preus del pla, o null si és correcte.</summary>
    public static string? Validate(Direction direction, double? entry, double? stop, double? target)
    {
        if (direction == Direction.Watch) return null;
        if (entry is null) return stop is null && target is null ? null : "Per seguir l'stop o l'objectiu cal posar també l'entrada.";
        var up = direction == Direction.Bullish;
        if (stop is { } s && (up ? s >= entry : s <= entry)) return up ? "L'stop ha de ser per sota de l'entrada." : "En una idea baixista, l'stop ha de ser per sobre de l'entrada.";
        if (target is { } t && (up ? t <= entry : t >= entry)) return up ? "L'objectiu ha de ser per sobre de l'entrada." : "En una idea baixista, l'objectiu ha de ser per sota de l'entrada.";
        return null;
    }

    /// <summary>Quants euros pots guanyar per cada euro que arrisques.</summary>
    public static double? RewardToRisk(Idea i) =>
        i is { Entry: { } e, Stop: { } s, Target: { } t } && e != s ? Math.Abs(t - e) / Math.Abs(e - s) : null;

    public static PlanResult Follow(Idea idea, IReadOnlyList<Bar> bars)
    {
        if (idea.Direction == Direction.Watch) return Watch(idea, bars);
        if (idea.Entry is not { } entry)
            return new(LooksConditional(idea.Text) ? PlanState.NeedsEntry : PlanState.None);
        var up = idea.Direction == Direction.Bullish;
        double Gain(double price) => (up ? 1 : -1) * (price / entry - 1);

        DateOnly? entered = null;
        for (var i = 0; i < bars.Count; i++)
        {
            var b = bars[i];
            // El dia del missatge no compta: no sabem si el preu s'hi va tocar abans o després.
            if (b.Date <= idea.Date) continue;
            var entryDay = false;
            if (entered is null)
            {
                // Toca el preu dins del dia, o el salta d'un dia a l'altre.
                var crossed = i > 0 && (bars[i - 1].Close - entry) * (b.Close - entry) < 0;
                if (!(b.Low <= entry && entry <= b.High) && !crossed) continue;
                (entered, entryDay) = (b.Date, true);
            }
            // Si el mateix dia toca stop i objectiu, suposem el pitjor: primer l'stop.
            if (idea.Stop is { } stop && (up ? b.Low <= stop : b.High >= stop)) return new(PlanState.StopHit, entered, b.Date, Gain(stop));
            // El dia d'entrada no sabem si l'objectiu es va tocar abans d'entrar, i no el comptem.
            if (!entryDay && idea.Target is { } target && (up ? b.High >= target : b.Low <= target)) return new(PlanState.TargetHit, entered, b.Date, Gain(target));
        }
        return entered is null ? new(PlanState.Waiting) : new(PlanState.Open, entered, null, Gain(bars[^1].Close));
    }

    /// <summary>
    /// Mira si algun tancament ha passat el nivell. Tocar-lo durant el dia no compta, perquè sovint el preu torna enrere.
    /// El costat de partida és el del tancament anterior a la idea, i per això el dia de la idea sí que compta.
    /// </summary>
    private static PlanResult Watch(Idea idea, IReadOnlyList<Bar> bars)
    {
        if (idea.Entry is not { } level) return new(PlanState.NeedsLevel);
        var first = 0;
        while (first < bars.Count && bars[first].Date < idea.Date) first++;
        if (first == 0 || first == bars.Count) return new(PlanState.Watching);
        var up = bars[first - 1].Close <= level;
        bool Beyond(Bar b) => up ? b.Close > level : b.Close < level;
        for (var i = first; i < bars.Count; i++)
        {
            if (!Beyond(bars[i])) continue;
            var usual = i >= 50 ? bars.Skip(i - 50).Take(50).Average(b => b.Volume) : 0;
            return new(PlanState.Crossed, Cross: new(bars[i].Date, up, usual > 0 ? bars[i].Volume / usual : null, Beyond(bars[^1]), i == bars.Count - 1));
        }
        return new(PlanState.Watching);
    }

    /// <summary>Mitjana exponencial setmanal amb els tancaments sense ajustar, com la solen dibuixar les gràfiques. Inclou la setmana en curs.</summary>
    public static double? WeeklyEma(IReadOnlyList<Bar> bars, int weeks)
    {
        // Setmanes de dilluns a diumenge: el dia 1 (01/01/0001) era dilluns.
        var closes = bars.GroupBy(b => b.Date.DayNumber / 7).Select(g => g.Last().Close).ToList();
        if (closes.Count < weeks * 3) return null;
        return Indicators.Ema(closes, weeks)[^1];
    }
}
