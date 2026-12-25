namespace TradingHelper.Core;

public sealed record Strategy(string Name, string Explanation, Func<IReadOnlyList<Bar>, bool[]> Signals);

public sealed record BacktestResult(
    Strategy Strategy, IReadOnlyList<(DateOnly Date, double Value)> Curve, double Annual, double MaxDrawdown,
    int Trades, double TimeInvested, double AnnualFirstHalf, double AnnualSecondHalf);

public static class Backtester
{
    /// <summary>Cost de cada compra o venda (comissió i diferencial): 0,1 %.</summary>
    public const double CostPerTrade = 0.001;
    /// <summary>Sessions que calen per calcular el primer senyal; totes les estratègies comencen el mateix dia.</summary>
    public const int Warmup = 253;

    public static readonly IReadOnlyList<Strategy> Strategies =
    [
        new("Comprar i mantenir", "Compres el primer dia i no toques res. És el llistó que han de superar les altres.",
            bars => Enumerable.Repeat(true, bars.Count).ToArray()),
        new("EMA de 200 sessions", "Tens l'acció només mentre el preu és per sobre de la seva mitjana exponencial de 200 sessions.",
            bars => { var slow = Ema(bars, 200); return Each(bars, i => bars[i].Adjusted > slow[i]); }),
        new("Creuament EMA 50/200", "Tens l'acció mentre la mitjana exponencial de 50 sessions és per sobre de la de 200.",
            bars => { var (fast, slow) = (Ema(bars, 50), Ema(bars, 200)); return Each(bars, i => fast[i] > slow[i]); }),
        new("Momentum de 12 mesos", "Tens l'acció només si val més que fa un any.",
            bars => Each(bars, i => i >= 252 && bars[i].Adjusted > bars[i - 252].Adjusted)),
        new("Comprar caigudes", "Compres quan cau un 20 % des del màxim de l'últim any i vens quan el recupera.", BuyDips),
        Breakouts.Strategy,
    ];

    public static bool HasEnoughData(IReadOnlyList<Bar> bars) => bars.Count >= Warmup + 252;

    public static BacktestResult Run(IReadOnlyList<Bar> bars, Strategy strategy)
    {
        if (!HasEnoughData(bars)) throw new DataException("Calen almenys dos anys de preus per fer la prova històrica.");
        var signal = strategy.Signals(bars);
        var curve = new List<(DateOnly, double)>(bars.Count - Warmup + 1) { (bars[Warmup].Date, 1) };
        double value = 1;
        var holding = false;
        int trades = 0, invested = 0;
        for (var i = Warmup + 1; i < bars.Count; i++)
        {
            // El senyal del tancament t es compra al tancament t+1 i guanya a partir de t+2: mai es fa servir informació futura.
            // Comprar i mantenir no depèn de cap senyal i entra el primer dia.
            var want = signal[i - 2];
            if (want != holding)
            {
                value *= 1 - CostPerTrade;
                holding = want;
                trades++;
            }
            if (holding)
            {
                value *= bars[i].Adjusted / bars[i - 1].Adjusted;
                invested++;
            }
            curve.Add((bars[i].Date, value));
        }
        var mid = curve.Count / 2;
        return new(strategy, curve, Annual(0, curve.Count - 1), Indicators.MaxDrawdown(curve.Select(c => c.Item2)),
            trades, (double)invested / (curve.Count - 1), Annual(0, mid), Annual(mid, curve.Count - 1));

        double Annual(int a, int b) => Indicators.Annualized(curve[b].Item2 / curve[a].Item2 - 1, curve[a].Item1, curve[b].Item1);
    }

    private static double?[] Ema(IReadOnlyList<Bar> bars, int length) => Indicators.Ema([.. bars.Select(b => b.Adjusted)], length);

    private static bool[] Each(IReadOnlyList<Bar> bars, Func<int, bool> test) => Enumerable.Range(0, bars.Count).Select(test).ToArray();

    private static bool[] BuyDips(IReadOnlyList<Bar> bars)
    {
        var result = new bool[bars.Count];
        var holding = false;
        double target = 0;
        for (var i = 0; i < bars.Count; i++)
        {
            if (!holding)
            {
                double high = 0;
                for (var j = Math.Max(0, i - 251); j <= i; j++) high = Math.Max(high, bars[j].Adjusted);
                if (bars[i].Adjusted <= high * 0.8) (holding, target) = (true, high);
            }
            else if (bars[i].Adjusted >= target) holding = false;
            result[i] = holding;
        }
        return result;
    }
}
