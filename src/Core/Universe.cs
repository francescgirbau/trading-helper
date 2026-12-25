using System.Text;

namespace TradingHelper.Core;

public sealed record Company(string Symbol, string Name, string Sector)
{
    public bool IsFinancial => Sector == "Financials";
}

public sealed record ScreenResult(Company Company, CompanyReport Report, double? YearChange, double? PriceToEarnings, PriceSignals Signals, DateTimeOffset? SavedAt = null);

/// <summary>Llistes d'empreses incloses al programa.</summary>
public static class Universe
{
    public static readonly IReadOnlyList<Company> SP500 = Load("sp500.csv");
    public static readonly IReadOnlyList<Company> Ibex = Load("ibex.csv");
    private static readonly Dictionary<string, Company> BySymbol = SP500.Concat(Ibex).ToDictionary(c => c.Symbol);

    public static IReadOnlySet<string> KnownSymbols { get; } = SP500.Select(c => c.Symbol).ToHashSet();
    public static Company Find(string symbol) => BySymbol.GetValueOrDefault(symbol) ?? new Company(symbol, symbol, "");

    private static List<Company> Load(string file)
    {
        var asm = typeof(Universe).Assembly;
        using var stream = asm.GetManifestResourceStream(asm.GetManifestResourceNames().Single(n => n.EndsWith("." + file)))!;
        using var reader = new StreamReader(stream);
        reader.ReadLine();
        var list = new List<Company>();
        while (reader.ReadLine() is { } line)
            if (SplitCsv(line) is [var s, var n, var sector]) list.Add(new Company(s, n, sector));
        return list;
    }

    private static List<string> SplitCsv(string line)
    {
        var fields = new List<string>();
        var current = new StringBuilder();
        var quoted = false;
        foreach (var c in line)
        {
            if (c == '"') quoted = !quoted;
            else if (c == ',' && !quoted) { fields.Add(current.ToString()); current.Clear(); }
            else current.Append(c);
        }
        fields.Add(current.ToString());
        return fields;
    }
}

public static class Screener
{
    public static async Task<ScreenResult> ScreenAsync(IMarketData data, Company company, CancellationToken ct)
    {
        var prices = await data.GetPricesAsync(company.Symbol, ct);
        var fundamentals = await data.GetFundamentalsAsync(company.Symbol, ct);
        return new(company, CompanyAnalyzer.Analyze(prices, fundamentals, company.IsFinancial),
            Indicators.Change(prices.Bars, 252), fundamentals.PriceToEarnings(prices), PriceSignals.Of(prices),
            new[] { prices.SavedAt, fundamentals.SavedAt }.Min());
    }
}
