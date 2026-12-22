using System.Text.RegularExpressions;

namespace TradingHelper.Core;

public enum PlanState { None, NeedsEntry, Waiting, Open, TargetHit, StopHit }

/// <param name="Return">Guany de l'operació fins ara o fins que es va tancar, ja amb el signe girat si és baixista.</param>
public sealed record PlanResult(PlanState State, DateOnly? Entered = null, DateOnly? Exited = null, double? Return = null);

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

    /// <summary>Mitjana exponencial setmanal amb els tancaments sense ajustar, com la solen dibuixar les gràfiques. Inclou la setmana en curs.</summary>
    public static double? WeeklyEma(IReadOnlyList<Bar> bars, int weeks)
    {
        // Setmanes de dilluns a diumenge: el dia 1 (01/01/0001) era dilluns.
        var closes = bars.GroupBy(b => b.Date.DayNumber / 7).Select(g => g.Last().Close).ToList();
        if (closes.Count < weeks * 3) return null;
        var ema = closes.Take(weeks).Average();
        foreach (var c in closes.Skip(weeks)) ema += (c - ema) * 2 / (weeks + 1);
        return ema;
    }
}
