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

    private static string Price(double v) => v.ToString("N2", Format.Catalan);
}
