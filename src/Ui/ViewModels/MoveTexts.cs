using TradingHelper.Core;

namespace TradingHelper.App.ViewModels;

public static class MoveTexts
{
    /// <summary>L'avís per a la llista d'idees. Null si el moviment és normal o si les dades són de fa dies.</summary>
    public static string? Alert(string symbol, IReadOnlyList<Bar> bars, DateOnly today) =>
        DayMove.Last(bars) is { IsUnusual: true } m && today.DayNumber - m.Date.DayNumber <= 4
            ? $"Moviment inusual de {symbol} el {Format.Date(m.Date)}: {Detail(m)}" : null;

    /// <summary>Per a la pantalla de l'empresa: hi surt sempre, també quan el moviment és normal.</summary>
    public static string Describe(IReadOnlyList<Bar> bars) => DayMove.Last(bars) is { } m
        ? $"{(m.IsUnusual ? "Moviment inusual" : "Moviment normal")} el {Format.Date(m.Date)}: {Detail(m)}" : "";

    private static string Detail(DayMove m) =>
        $"{Format.Percent(m.Change)}, {Format.Number(m.Ratio)} vegades el que es mou de mitjana en un dia ({(m.Usual * 100).ToString("N1", Format.Catalan)} %)." +
        (m.VolumeRatio is { } v ? $" Volum: {Format.Number(v)} vegades el normal." : "");
}
