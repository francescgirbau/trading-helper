using System.Globalization;

namespace TradingHelper.Core;

public static class Format
{
    public static readonly CultureInfo Catalan = CreateCulture();

    public static string Percent(double v) => (Math.Round(v * 100, 1) + 0.0).ToString("+0.0;-0.0;0.0", Catalan) + " %";
    public static string Percent(double? v) => v is { } x ? Percent(x) : "–";
    public static string Number(double v) => v.ToString("N1", Catalan);
    public static string Date(DateOnly d) => d.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    private static readonly string[] Months = ["gen.", "febr.", "març", "abr.", "maig", "juny", "jul.", "ag.", "set.", "oct.", "nov.", "des."];
    public static string Month(DateOnly d) => Months[d.Month - 1];
    /// <summary>Amb el mes en lletres, perquè es vegi si el dia i el mes s'han llegit bé.</summary>
    public static string LongDate(DateOnly d) => $"{d.Day} {Month(d)} {d.Year}";

    /// <summary>Avís per quan es fan servir dades desades, amb la data de les més antigues. Buit si totes estan al dia.</summary>
    public static string SavedNotice(params IEnumerable<DateTimeOffset?> saved)
    {
        if (saved.Min() is not { } oldest) return "";
        var t = oldest.ToLocalTime();
        return $"No he pogut actualitzar les dades. Faig servir les desades: les més antigues són del {LongDate(DateOnly.FromDateTime(t.DateTime))} a les {t:HH:mm}.";
    }

    private static CultureInfo CreateCulture()
    {
        // Explícit perquè el resultat no depengui de les dades de cultura de cada Windows.
        var c = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        c.NumberFormat.NumberDecimalSeparator = ",";
        c.NumberFormat.NumberGroupSeparator = ".";
        return CultureInfo.ReadOnly(c);
    }
}
