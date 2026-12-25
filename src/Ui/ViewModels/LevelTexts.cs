using TradingHelper.Core;

namespace TradingHelper.App.ViewModels;

public static class LevelTexts
{
    public static string Explanation =>
        "Són zones on el preu ha girat almenys dues vegades l'últim any: a baix ha trobat compradors (suport) i a dalt, venedors (resistència). Són aproximades, es poden trencar i no són senyals de compra o venda.";

    /// <summary>Les zones amb la distància al preu actual i quantes vegades hi ha girat.</summary>
    public static string Describe(IReadOnlyList<PriceLevel> levels, double price)
    {
        return $"{Side(LevelKind.Support, "Suport", "Suports")} {Side(LevelKind.Resistance, "Resistència", "Resistències")}";

        string Side(LevelKind kind, string one, string many)
        {
            var found = levels.Where(l => l.Kind == kind).ToList();
            return found.Count == 0
                ? $"{one}: cap de clara l'últim any."
                : $"{(found.Count == 1 ? one : many)}: {string.Join("; ", found.Select(l => $"{Price(l.Middle)} ({Format.Percent(l.Middle / price - 1)}, {l.Touches} girs)"))}.";
        }
    }

    public static string BandsExplanation =>
        "Les bandes de Bollinger són la mitjana simple de 20 sessions, més i menys dues desviacions estàndard. Quan s'ajunten, el preu es mou poc; quan se separen, molt. Que el preu en toqui una no és un senyal de compra o venda.";

    /// <summary>On és el preu respecte de les bandes de l'últim dia.</summary>
    public static string Describe(BollingerBands bands, double price)
    {
        if (bands.Upper[^1] is not { } up || bands.Lower[^1] is not { } low) return "Bandes de Bollinger: calen 20 sessions.";
        var where = price > up ? "per sobre de la banda de dalt" : price < low ? "per sota de la banda de baix"
            : up > low ? $"entre les dues bandes, al {(price - low) / (up - low) * 100:0} % del camí de baix a dalt" : "entre les dues bandes";
        return $"Bandes de Bollinger: {Price(low)} i {Price(up)}. El preu és {where}.";
    }

    private static string Price(double v) => v.ToString("N2", Format.Catalan);
}
