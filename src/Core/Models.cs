using System.Text.Json;
using System.Text.Json.Serialization;

namespace TradingHelper.Core;

/// <summary>Preus d'un dia. <c>Adjusted</c> és el tancament que ja té en compte dividends i splits; els altres, només splits.</summary>
public readonly record struct Bar(DateOnly Date, double Close, double Adjusted, double High = 0, double Low = 0, double Open = 0, double Volume = 0)
{
    // Si falta l'obertura, el màxim o el mínim del dia, val el tancament.
    public double Open { get; init; } = Open > 0 ? Open : Close;
    public double High { get; init; } = High > 0 ? Math.Max(High, Math.Max(Open, Close)) : Math.Max(Open, Close);
    public double Low { get; init; } = Low > 0 ? Math.Min(Low, Open > 0 ? Math.Min(Open, Close) : Close) : Open > 0 ? Math.Min(Open, Close) : Close;
}

public sealed record PriceHistory(string Symbol, string Name, string Currency, IReadOnlyList<Bar> Bars)
{
    /// <summary>Quan es van baixar, si ara no s'han pogut actualitzar. Null si estan al dia.</summary>
    public DateTimeOffset? SavedAt { get; init; }

    /// <summary>L'última sessió encara era oberta, o acabava de tancar, quan es van baixar els preus: l'últim preu pot canviar.</summary>
    public bool LastBarMayChange { get; init; }

    /// <summary>Només les sessions que ja han tancat del tot.</summary>
    public IReadOnlyList<Bar> ClosedBars => LastBarMayChange ? [.. Bars.SkipLast(1)] : Bars;
}

public sealed record YearFigures(DateOnly PeriodEnd)
{
    public double? Revenue { get; set; }
    public double? NetIncome { get; set; }
    public double? FreeCashFlow { get; set; }
    public double? Ebitda { get; set; }
    public double? TotalDebt { get; set; }
    public double? Cash { get; set; }
    public double? Equity { get; set; }
    public double? DilutedShares { get; set; }
}

public sealed record Fundamentals(
    string Symbol, string Currency, IReadOnlyList<YearFigures> Years, double? EarningsPerShare, string EarningsCurrency)
{
    /// <summary>Quan es van baixar, si ara no s'han pogut actualitzar. Null si estan al dia.</summary>
    public DateTimeOffset? SavedAt { get; init; }

    /// <summary>PER amb el benefici per acció dels últims dotze mesos. Null si les divises no coincideixen.</summary>
    public double? PriceToEarnings(PriceHistory prices)
    {
        if (EarningsPerShare is not { } eps || eps <= 0) return null;
        var price = prices.Bars[^1].Close;
        // Londres cotitza en penics (GBp) i els comptes van en lliures.
        if (prices.Currency == "GBp" && EarningsCurrency == "GBP") return price / 100 / eps;
        return prices.Currency == EarningsCurrency ? price / eps : null;
    }
}

/// <summary><c>Watch</c>: encara no diu si pujarà o baixarà, sinó que cal vigilar si el preu passa un nivell.</summary>
public enum Direction { Bullish, Bearish, Watch }

public sealed class Idea
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Symbol { get; set; } = "";
    public string Author { get; set; } = "";
    public DateOnly Date { get; set; }
    public Direction Direction { get; set; }
    public string Text { get; set; } = "";
    /// <summary>Preu d'entrada o, si la idea és per vigilar, el nivell que ha de passar.</summary>
    public double? Entry { get; set; }
    /// <summary>En una idea per vigilar, si el nivell s'ha de passar cap avall. Normalment s'espera que el superi.</summary>
    public bool WatchBelow { get; set; }
    public double? Stop { get; set; }
    public double? Target { get; set; }
    /// <summary>Nom del fitxer de la gràfica, dins de la carpeta de gràfiques.</summary>
    public string? Chart { get; set; }
    /// <summary>Dia que la persona va deixar de seguir la idea. Es conserva amb tot, però ja no avisa. Null si la segueix.</summary>
    public DateOnly? StoppedOn { get; set; }
    /// <summary>
    /// És de la llista «En espera», no d'«Idees». També porta <see cref="StoppedOn"/>: així les versions antigues del programa
    /// i l'anàlisi setmanal, que no coneixen aquest camp, tampoc no la segueixen.
    /// </summary>
    public bool OnHold { get; set; }
    [JsonIgnore] public bool IsWaiting => OnHold && StoppedOn is not null;
    /// <summary>Moment de l'últim canvi (mil·lisegons Unix), per saber quina versió és la bona en sincronitzar.</summary>
    public long Updated { get; set; }
    public void Touch() => Updated = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
    /// <summary>Camps d'una versió més nova del programa: es conserven en desar encara que aquesta no els entengui.</summary>
    [JsonExtensionData] public Dictionary<string, JsonElement>? Extra { get; set; }
}

/// <summary>Error amb un missatge pensat per ensenyar-lo tal qual a l'usuari.</summary>
public sealed class DataException(string message, Exception? inner = null) : Exception(message, inner);

public interface IMarketData
{
    Task<PriceHistory> GetPricesAsync(string symbol, CancellationToken ct = default);
    Task<Fundamentals> GetFundamentalsAsync(string symbol, CancellationToken ct = default);
}

public static class Benchmarks
{
    /// <summary>ETF que reinverteix o ajusta dividends, perquè la comparació amb l'acció sigui justa.</summary>
    public static string For(string symbol) => symbol.Contains('.') ? "EXSA.DE" : "SPY";

    public static string NameOf(string benchmark) => benchmark == "SPY" ? "S&P 500" : "STOXX Europe 600";
}
