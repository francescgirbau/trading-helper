namespace TradingHelper.Core;

/// <param name="Key">Nom del sector a la llista del S&amp;P 500.</param>
/// <param name="Fund">ETF que segueix les empreses d'aquest sector dins del S&amp;P 500.</param>
public sealed record Sector(string Key, string Name, string Fund)
{
    public static readonly IReadOnlyList<Sector> All =
    [
        new("Information Technology", "Tecnologia", "XLK"), new("Communication Services", "Comunicacions", "XLC"), new("Health Care", "Salut", "XLV"),
        new("Financials", "Finances", "XLF"), new("Consumer Discretionary", "Consum cíclic", "XLY"), new("Consumer Staples", "Consum bàsic", "XLP"),
        new("Industrials", "Indústria", "XLI"), new("Energy", "Energia", "XLE"), new("Materials", "Materials", "XLB"),
        new("Utilities", "Serveis públics", "XLU"), new("Real Estate", "Immobiliari", "XLRE"),
    ];

    /// <summary>El sector d'una empresa del S&amp;P 500. Null per a les altres: els ETF només segueixen empreses d'aquest índex.</summary>
    public static Sector? Of(string symbol) =>
        Universe.KnownSymbols.Contains(symbol) ? All.FirstOrDefault(s => s.Key == Universe.Find(symbol).Sector) : null;
}

/// <summary>El que ha canviat un preu, amb dividends. Null si no hi ha prou sessions.</summary>
/// <param name="Trend">Distància del preu a la mitjana de les últimes 200 sessions.</param>
public sealed record Moves(double? Day, double? Week, double? Month, double? Year, double? Trend)
{
    public static Moves Of(IReadOnlyList<Bar> bars) => new(
        Indicators.Change(bars, 1), Indicators.Change(bars, 5), Indicators.Change(bars, 21), Indicators.Change(bars, 252),
        // La mateixa mitjana que la comprovació «Tendència» de l'empresa.
        bars.Count >= 200 ? bars[^1].Close / bars.TakeLast(200).Average(b => b.Close) - 1 : null);
}

public static class MarketSummary
{
    /// <summary>Per sota d'aquesta diferència en un mes, diem que dues coses s'han mogut igual. És un criteri nostre.</summary>
    private const double Similar = 0.03;

    /// <summary>Com ha anat el mercat l'últim mes i si puja tot o només una part.</summary>
    public static string Describe(Moves market, IReadOnlyList<(Sector Sector, Moves Moves)> sectors)
    {
        if (market.Month is not { } m) return "";
        var text = $"En un mes, el S&P 500 ha fet {Format.Percent(m)}";
        text += market.Trend is { } t ? $" i és {(t >= 0 ? "per sobre" : "per sota")} de la mitjana de 200 sessions." : ".";
        var known = sectors.Where(s => s.Moves.Month is not null).OrderByDescending(s => s.Moves.Month).ToList();
        if (known.Count < 2) return text;
        return text + $" Pugen {known.Count(s => s.Moves.Month > 0)} dels {known.Count} sectors. " +
            $"El que va millor és {known[0].Sector.Name} ({Format.Percent(known[0].Moves.Month)}) i el que va pitjor, {known[^1].Sector.Name} ({Format.Percent(known[^1].Moves.Month)}).";
    }

    /// <summary>Si l'últim mes l'acció s'ha mogut com la resta del seu sector, o del mercat si no en sabem el sector.</summary>
    public static string Compare(Moves stock, Moves other, bool isSector)
    {
        if (stock.Month is not { } a || other.Month is not { } b) return "";
        var than = isSector ? "el seu sector" : "l'índex";
        var gap = $"{Math.Abs(a - b) * 100:0.0}".Replace('.', ',');
        return Math.Abs(a - b) < Similar
            ? $"En un mes s'ha mogut més o menys com {than}: una bona part del moviment pot no ser cosa de l'empresa."
            : $"En un mes ha anat {gap} punts {(a > b ? "millor" : "pitjor")} que {than}: aquesta diferència és pròpia de l'acció. Mira si hi ha alguna notícia o resultats que ho expliquin.";
    }
}
