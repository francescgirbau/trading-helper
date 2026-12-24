namespace TradingHelper.Core;

/// <summary>Com ha estat el moviment de l'última sessió comparat amb el que l'acció es mou normalment.</summary>
/// <param name="Change">Canvi respecte del tancament anterior.</param>
/// <param name="Usual">Mitjana del que s'ha mogut cada dia, amunt o avall, en les sessions anteriors.</param>
/// <param name="VolumeRatio">Volum respecte de la mitjana de les 50 sessions anteriors. Null si no hi ha dades.</param>
public sealed record DayMove(DateOnly Date, double Change, double Usual, double? VolumeRatio)
{
    public const int Sessions = 14;

    /// <summary>Amb vuit accions reals i cinc anys de preus, 3 vegades surt uns 11 dies l'any per acció; 2 vegades, uns 34, massa per ser un avís.</summary>
    private const double Threshold = 3;

    public double Ratio => Math.Abs(Change) / Usual;
    public bool IsUnusual => Ratio >= Threshold;

    /// <summary>Null si no hi ha prou sessions o si el preu no s'ha mogut gens.</summary>
    public static DayMove? Last(IReadOnlyList<Bar> bars)
    {
        var last = bars.Count - 1;
        if (last <= Sessions) return null;
        // Preus ajustats: el dia que es paga un dividend el preu baixa sense que sigui un moviment de debò.
        double Change(int i) => bars[i].Adjusted / bars[i - 1].Adjusted - 1;
        var usual = Enumerable.Range(last - Sessions, Sessions).Average(i => Math.Abs(Change(i)));
        return usual > 0 ? new(bars[last].Date, Change(last), usual, Indicators.VolumeRatio(bars, last)) : null;
    }
}
