namespace TradingHelper.Core;

/// <summary>On és el preu respecte de l'últim any i amb quina força s'ha mogut. Només compta sessions tancades: el volum d'un dia a mitges enganyaria.</summary>
/// <param name="FromHigh">Distància del màxim de les últimes 252 sessions, zero o negativa.</param>
/// <param name="FromLow">Distància del mínim, zero o positiva.</param>
/// <param name="Rsi">De 0 a 100: si les últimes 14 sessions han pesat més les pujades o les baixades.</param>
/// <param name="VolumeRatio">Volum de l'última sessió respecte de la mitjana de les 50 anteriors.</param>
public sealed record PriceSignals(double? FromHigh, double? FromLow, double? Rsi, double? VolumeRatio)
{
    private const int Year = 252;

    public static PriceSignals Of(PriceHistory prices)
    {
        var bars = prices.ClosedBars;
        if (bars.Count == 0) return new(null, null, null, null);
        var rsi = RsiOf(bars, 14);
        var volume = Indicators.VolumeRatio(bars, bars.Count - 1);
        if (bars.Count < Year) return new(null, null, rsi, volume);
        var year = bars.TakeLast(Year).ToList();
        var last = bars[^1].Close;
        return new(last / year.Max(b => b.High) - 1, last / year.Min(b => b.Low) - 1, rsi, volume);
    }

    /// <summary>RSI de Wilder, el que ensenyen la majoria de webs de gràfiques. Null si no hi ha prou sessions o si el preu no s'ha mogut.</summary>
    public static double? RsiOf(IReadOnlyList<Bar> bars, int length)
    {
        if (bars.Count <= length) return null;
        double up = 0, down = 0;
        for (var i = 1; i < bars.Count; i++)
        {
            var change = bars[i].Close - bars[i - 1].Close;
            // Les primeres sessions fan una mitjana simple; després, cada dia nou pesa 1/14.
            var weight = 1.0 / Math.Min(i, length);
            up += (Math.Max(change, 0) - up) * weight;
            down += (Math.Max(-change, 0) - down) * weight;
        }
        return up + down > 0 ? 100 * up / (up + down) : null;
    }
}

/// <summary>Un filtre de «Descobrir» sobre el preu.</summary>
public sealed record SignalFilter(string Name, Func<PriceSignals, bool> Matches)
{
    public static readonly IReadOnlyList<SignalFilter> All =
    [
        new("Qualsevol senyal", _ => true),
        new("A prop del màxim de l'any (menys d'un 3 %)", s => s.FromHigh >= -0.03),
        new("A prop del mínim de l'any (menys d'un 5 %)", s => s.FromLow <= 0.05),
        new("Volum inusual (el doble o més)", s => s.VolumeRatio >= 2),
        new("Ha pujat molt de pressa (RSI de 70 o més)", s => s.Rsi >= 70),
        new("Ha baixat molt de pressa (RSI de 30 o menys)", s => s.Rsi <= 30),
    ];

    public override string ToString() => Name;
}

public sealed record KeyFigure(string Title, string Value, string Why);

/// <summary>Les xifres que solen ensenyar les fitxes d'empresa, calculades amb els preus i els comptes que ja tenim.</summary>
public static class KeyFigures
{
    public static IReadOnlyList<KeyFigure> Of(PriceHistory prices, Fundamentals? f)
    {
        var s = PriceSignals.Of(prices);
        // Londres cotitza en penics i els comptes van en lliures.
        var (price, currency) = prices is { Currency: "GBp" } ? (prices.Bars[^1].Close / 100, "GBP") : (prices.Bars[^1].Close, prices.Currency);
        // De vegades Yahoo dona cada compte amb una data de tancament diferent: de cada un, l'últim que hi hagi.
        double? Last(Func<YearFigures, double?> figure) => f?.Years.Select(figure).LastOrDefault(v => v is not null);
        var shares = Last(y => y.DilutedShares > 0 ? y.DilutedShares : null);
        var cap = shares * price;
        // Dividir el valor en una moneda per comptes en una altra no voldria dir res.
        var comparable = f?.Currency == currency ? cap : null;
        return
        [
            new("Valor a la borsa", cap is { } c ? $"{Large(c)} {currency}" : "–", "El que costaria comprar totes les accions."),
            new("Preu / vendes", Ratio(comparable, Last(y => y.Revenue)), "Quantes vegades les vendes de l'últim exercici pagues."),
            new("Preu / valor comptable", Ratio(comparable, Last(y => y.Equity)), "Comparat amb el que tindria si pagués tots els deutes."),
            new("Caixa lliure / valor", comparable > 0 && Last(y => y.FreeCashFlow) is { } cash ? Format.Percent(cash / comparable.Value) : "–", "La caixa que genera en un any per cada 100 del que val."),
            new("Des del màxim de l'any", Format.Percent(s.FromHigh), "Com més a prop de zero, més a prop del màxim."),
            new("Des del mínim de l'any", Format.Percent(s.FromLow), "El que ha pujat des del punt més baix."),
            new("RSI (14 sessions)", s.Rsi is { } r ? r.ToString("0", Format.Catalan) : "–", "Més de 70, ha pujat molt de pressa; menys de 30, ha baixat molt de pressa."),
            new("Volum", s.VolumeRatio is { } v ? $"{Format.Number(v)} vegades" : "–", "L'última sessió tancada, respecte del volum normal."),
        ];
    }

    private static string Ratio(double? value, double? by) => value > 0 && by > 0 ? Format.Number(value.Value / by.Value) : "–";

    /// <summary>En milions, com es fa en català: «mil milions» en lloc de «billions».</summary>
    public static string Large(double v) => v >= 1e10 ? $"{(v / 1e9).ToString("N0", Format.Catalan)} mil milions" : $"{(v / 1e6).ToString("N0", Format.Catalan)} milions";
}
