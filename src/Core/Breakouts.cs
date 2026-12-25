namespace TradingHelper.Core;

/// <summary>Un dia que l'acció tanca per sobre d'una resistència que ja es coneixia el dia abans.</summary>
/// <param name="Index">Posició del dia dins dels preus.</param>
/// <param name="Level">El preu més alt de la zona trencada.</param>
/// <param name="VolumeRatio">Volum del dia respecte de la mitjana de les 50 sessions anteriors. Null si no hi ha dades.</param>
public sealed record Breakout(int Index, DateOnly Date, double Level, double? VolumeRatio)
{
    /// <summary>A partir d'aquí diem que hi ha molt volum: la meitat més del normal.</summary>
    public const double HighVolume = 1.5;

    public bool HasHighVolume => VolumeRatio >= HighVolume;
}

/// <param name="Return">Guany amb els costos de comprar i vendre. Si encara no s'ha venut, fins a l'últim preu.</param>
/// <param name="Exited">Null si encara no han passat prou sessions per vendre.</param>
/// <param name="Edge">Guany de més o de menys respecte de comprar la mateixa acció un dia qualsevol.</param>
public sealed record BreakoutTrade(string Symbol, Breakout Breakout, DateOnly Entered, DateOnly? Exited, double Return, double Edge);

/// <summary>Resum d'un grup d'operacions ja tancades.</summary>
public sealed record TradeStats(int Count, double Winners, double Average)
{
    public static TradeStats? Of(IReadOnlyCollection<double> returns) =>
        returns.Count == 0 ? null : new(returns.Count, (double)returns.Count(r => r > 0) / returns.Count, returns.Average());
}

public enum BreakoutVerdict { TooFew, CouldBeLuck, Better, Worse }

/// <summary>Què va passar en una acció cada vegada que va trencar una resistència.</summary>
/// <param name="AnyDay">Comprar un dia qualsevol i vendre després de les mateixes sessions, amb els mateixos costos.</param>
/// <param name="Strategy">Comprar només les ruptures amb molt volum i no tenir res la resta del temps.</param>
public sealed record BreakoutStudy(
    string Symbol, IReadOnlyList<BreakoutTrade> High, IReadOnlyList<BreakoutTrade> Normal, TradeStats AnyDay, BacktestResult Strategy, BacktestResult Hold);

public static class Breakouts
{
    /// <summary>Sessions que es manté cada compra: uns tres mesos. No s'ha buscat el valor que surt millor.</summary>
    public const int HoldSessions = 63;
    /// <summary>Amb menys operacions no es treu cap conclusió.</summary>
    public const int MinimumTrades = 20;
    /// <summary>Un any de preus, també per als mercats que obren cada dia.</summary>
    private const int LevelWindow = 370;

    public static readonly Strategy Strategy = new("Ruptures amb molt volum",
        "Compres quan tanca per sobre d'una resistència amb almenys 1,5 vegades el volum normal, i vens al cap de 63 sessions (uns 3 mesos).",
        bars => Signals(bars.Count, Find(bars)));

    /// <summary>Totes les ruptures. Els nivells de cada dia es calculen només amb els preus de fins al dia abans.</summary>
    public static IReadOnlyList<Breakout> Find(IReadOnlyList<Bar> bars)
    {
        var all = bars as Bar[] ?? [.. bars];
        var found = new List<Breakout>();
        for (var i = Backtester.Warmup; i < all.Length; i++)
        {
            var close = all[i].Close;
            if (close <= all[i - 1].Close) continue;
            var from = Math.Max(0, i - LevelWindow);
            var broken = PriceLevels.Find(new ArraySegment<Bar>(all, from, i - from), int.MaxValue)
                .Where(l => l.Kind == LevelKind.Resistance && close > l.High).ToList(); // rebotar en un suport no és trencar res
            if (broken.Count > 0) found.Add(new(i, all[i].Date, broken.Max(l => l.High), Indicators.VolumeRatio(all, i)));
        }
        return found;
    }

    public static BreakoutStudy Study(string symbol, IReadOnlyList<Bar> bars)
    {
        var hold = Backtester.Run(bars, Backtester.Strategies[0]); // comprova que hi hagi prou preus
        var anyDay = new List<double>();
        for (var i = Backtester.Warmup; i + HoldSessions < bars.Count; i++) anyDay.Add(Gain(bars, i, i + HoldSessions));
        var usual = TradeStats.Of(anyDay)!;
        var all = Find(bars);
        // Sense dades de volum no se sap de quin grup és.
        return new(symbol, Trades(b => b.HasHighVolume), Trades(b => b.VolumeRatio < Breakout.HighVolume), usual,
            Backtester.Run(bars, Strategy with { Signals = _ => Signals(bars.Count, all) }), hold);

        // Com a la resta de proves: el senyal és al tancament d'un dia i es compra al tancament de l'endemà.
        List<BreakoutTrade> Trades(Func<Breakout, bool> which) =>
            [.. Separate(all, which).Where(b => b.Index + 1 < bars.Count).Select(b =>
            {
                int buy = b.Index + 1, sell = buy + HoldSessions;
                var closed = sell < bars.Count;
                var gain = Gain(bars, buy, closed ? sell : bars.Count - 1);
                return new BreakoutTrade(symbol, b, bars[buy].Date, closed ? bars[sell].Date : null, gain, gain - usual.Average);
            })];
    }

    /// <summary>
    /// Comprar un dia qualsevol en un grup d'accions. Cada acció pesa segons les ruptures amb molt volum que hi té,
    /// i així la diferència amb la mitjana de les ruptures és la mateixa que mira <see cref="Judge"/>.
    /// </summary>
    public static TradeStats? AnyDay(IReadOnlyCollection<BreakoutStudy> studies)
    {
        var weighted = studies.Select(s => (s.AnyDay, Weight: s.High.Count(t => t.Exited is not null))).ToList();
        var total = weighted.Sum(w => w.Weight);
        return total == 0 ? null : new(studies.Sum(s => s.AnyDay.Count),
            weighted.Sum(w => w.AnyDay.Winners * w.Weight) / total, weighted.Sum(w => w.AnyDay.Average * w.Weight) / total);
    }

    /// <summary>
    /// Compara les operacions tancades amb comprar un dia qualsevol. Diu que és millor o pitjor només si la diferència mitjana
    /// és més de dues vegades el seu error. Les operacions del mateix trimestre compten juntes, perquè quan el mercat puja ho fan gairebé totes.
    /// </summary>
    public static BreakoutVerdict Judge(IEnumerable<BreakoutTrade> trades)
    {
        var closed = trades.Where(t => t.Exited is not null).ToList();
        var quarters = closed.GroupBy(t => (t.Entered.Year, (t.Entered.Month - 1) / 3)).ToList();
        if (closed.Count < MinimumTrades || quarters.Count < MinimumTrades / 2) return BreakoutVerdict.TooFew;
        var mean = closed.Average(t => t.Edge);
        var error = Math.Sqrt(quarters.Sum(q => Math.Pow(q.Sum(t => t.Edge - mean), 2)) * quarters.Count / (quarters.Count - 1)) / closed.Count;
        return Math.Abs(mean) <= 2 * error ? BreakoutVerdict.CouldBeLuck : mean > 0 ? BreakoutVerdict.Better : BreakoutVerdict.Worse;
    }

    private static bool[] Signals(int count, IEnumerable<Breakout> all)
    {
        var signal = new bool[count];
        foreach (var b in Separate(all, b => b.HasHighVolume)) Array.Fill(signal, true, b.Index, Math.Min(HoldSessions, count - b.Index));
        return signal;
    }

    /// <summary>Mentre una compra és oberta, no es compten més ruptures: els mateixos dies no poden sortir dues vegades.</summary>
    private static IEnumerable<Breakout> Separate(IEnumerable<Breakout> all, Func<Breakout, bool> which)
    {
        var free = 0;
        foreach (var b in all.Where(which))
        {
            if (b.Index < free) continue;
            free = b.Index + HoldSessions + 1;
            yield return b;
        }
    }

    private static double Gain(IReadOnlyList<Bar> bars, int buy, int sell) =>
        bars[sell].Adjusted / bars[buy].Adjusted * Math.Pow(1 - Backtester.CostPerTrade, 2) - 1;
}
