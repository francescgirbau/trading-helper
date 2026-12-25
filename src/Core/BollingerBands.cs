namespace TradingHelper.Core;

/// <summary>
/// Bandes de Bollinger amb els valors habituals: la mitjana simple de 20 sessions, més i menys dues desviacions estàndard.
/// Aquí la mitjana no és exponencial perquè la definició és aquesta, i així coincideixen amb les d'altres gràfiques.
/// </summary>
public sealed record BollingerBands(IReadOnlyList<double?> Upper, IReadOnlyList<double?> Lower)
{
    public const int Sessions = 20;
    private const double Width = 2;

    /// <summary>Un valor per dia, amb els tancaments sense ajustar per dividends; null els primers dies.</summary>
    public static BollingerBands Daily(IReadOnlyList<Bar> bars)
    {
        double?[] upper = new double?[bars.Count], lower = new double?[bars.Count];
        for (var i = Sessions - 1; i < bars.Count; i++)
        {
            double sum = 0, squares = 0;
            for (var j = i - Sessions + 1; j <= i; j++) sum += bars[j].Close;
            var average = sum / Sessions;
            for (var j = i - Sessions + 1; j <= i; j++) squares += Math.Pow(bars[j].Close - average, 2);
            var deviation = Math.Sqrt(squares / Sessions);
            (upper[i], lower[i]) = (average + Width * deviation, average - Width * deviation);
        }
        return new(upper, lower);
    }

    /// <summary>Només els dies d'aquestes posicions.</summary>
    public BollingerBands At(IEnumerable<int> days) => new([.. days.Select(i => Upper[i])], [.. days.Select(i => Lower[i])]);
}
