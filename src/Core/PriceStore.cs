using System.Text.Json;

namespace TradingHelper.Core;

/// <summary>Els preus tal com es desen al dispositiu: una columna per dada, que ocupa menys de la meitat que un objecte per dia.</summary>
internal sealed class StoredPrices
{
    public string Name { get; set; } = "";
    public string Currency { get; set; } = "";
    /// <summary>Quan es van baixar els últims preus i fins quan no cal tornar-los a demanar.</summary>
    public DateTimeOffset Fetched { get; set; }
    public DateTimeOffset FreshUntil { get; set; }
    /// <summary>Quan es va baixar la història sencera per última vegada.</summary>
    public DateTimeOffset FullFetched { get; set; }
    public bool LastBarMayChange { get; set; }
    public int[] Day { get; set; } = [];
    public double[] Open { get; set; } = [];
    public double[] High { get; set; } = [];
    public double[] Low { get; set; } = [];
    public double[] Close { get; set; } = [];
    public double[] Adjusted { get; set; } = [];
    public double[] Volume { get; set; } = [];

    public static StoredPrices From(PriceHistory p, DateTimeOffset fetched, DateTimeOffset freshUntil, DateTimeOffset fullFetched) => new()
    {
        Name = p.Name, Currency = p.Currency, Fetched = fetched, FreshUntil = freshUntil, FullFetched = fullFetched, LastBarMayChange = p.LastBarMayChange,
        Day = [.. p.Bars.Select(b => b.Date.DayNumber)],
        Open = [.. p.Bars.Select(b => b.Open)], High = [.. p.Bars.Select(b => b.High)], Low = [.. p.Bars.Select(b => b.Low)],
        Close = [.. p.Bars.Select(b => b.Close)], Adjusted = [.. p.Bars.Select(b => b.Adjusted)], Volume = [.. p.Bars.Select(b => b.Volume)],
    };

    public PriceHistory ToHistory(string symbol) => new(symbol, Name, Currency,
        [.. Day.Select((d, i) => new Bar(DateOnly.FromDayNumber(d), Close[i], Adjusted[i], High[i], Low[i], Open[i], Volume[i]))]) { LastBarMayChange = LastBarMayChange };

    /// <summary>Null si no hi ha res desat o el fitxer està malmès: aleshores es torna a baixar tot.</summary>
    public static async Task<StoredPrices?> LoadAsync(string path, CancellationToken ct)
    {
        if (!File.Exists(path)) return null;
        try
        {
            var s = JsonSerializer.Deserialize(await File.ReadAllTextAsync(path, ct), CacheJson.Default.StoredPrices);
            return s is { Day.Length: > 0 } && new[] { s.Open, s.High, s.Low, s.Close, s.Adjusted, s.Volume }.All(c => c.Length == s.Day.Length) ? s : null;
        }
        catch (Exception e) when (e is JsonException or IOException) { return null; }
    }
}

internal static class PriceMerge
{
    /// <summary>
    /// Afegeix els dies nous als desats. Retorna null si cal tornar a baixar tota la història: quan falten dies pel mig o quan
    /// els preus dels dies repetits ja no coincideixen, que és el que passa després d'un dividend o un split.
    /// </summary>
    public static PriceHistory? Append(PriceHistory stored, PriceHistory recent)
    {
        if (stored.Currency != recent.Currency) return null;
        var old = stored.Bars.ToDictionary(b => b.Date);
        // L'últim dia desat no es compara: potser es va baixar amb la sessió a mitges.
        var last = stored.Bars[^1].Date;
        var repeated = recent.Bars.Where(b => b.Date < last && old.ContainsKey(b.Date)).ToList();
        if (repeated.Count == 0 || repeated.Any(b => !Same(b.Close, old[b.Date].Close) || !Same(b.Adjusted, old[b.Date].Adjusted))) return null;

        foreach (var b in recent.Bars) old[b.Date] = b;
        // La finestra és sempre de deu anys, com quan es baixa sencera.
        var from = recent.Bars[^1].Date.AddYears(-10);
        return recent with { Bars = [.. old.Values.Where(b => b.Date >= from).OrderBy(b => b.Date)] };
    }

    private static bool Same(double a, double b) => Math.Abs(a / b - 1) < 1e-6;
}

/// <param name="Offset">Diferència horària de la borsa amb UTC.</param>
internal readonly record struct Session(DateTimeOffset Start, DateTimeOffset End, TimeSpan Offset)
{
    /// <summary>Yahoo va uns minuts endarrerit i encara ajusta el tancament una estona.</summary>
    private static readonly TimeSpan Settle = TimeSpan.FromMinutes(30);

    /// <summary>Entre l'obertura i una estona després del tancament, l'últim preu encara no és definitiu.</summary>
    public bool IsLive(DateTimeOffset fetched) => fetched >= Start && fetched < End + Settle;

    /// <summary>Amb la borsa tancada els preus no canvien, i no cal tornar-los a demanar fins que obri. Amb la borsa oberta, cada hora.</summary>
    public DateTimeOffset FreshUntil(DateTimeOffset fetched)
    {
        var hour = fetched.AddHours(1);
        var opens = Start;
        if (fetched >= End + Settle)
        {
            opens = Start.AddDays(1);
            // Els mercats que no tanquen mai, com les criptomonedes, tampoc no fan festa el cap de setmana.
            if (End - Start < TimeSpan.FromHours(20))
                while (opens.ToOffset(Offset).DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) opens = opens.AddDays(1);
        }
        return !IsLive(fetched) && opens > hour ? opens : hour;
    }
}
