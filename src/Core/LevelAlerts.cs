using System.Globalization;
using System.Text.Json;

namespace TradingHelper.Core;

/// <summary>Una idea per vigilar que ha tancat a l'altra banda del nivell.</summary>
/// <param name="Price">L'últim tancament.</param>
public sealed record LevelAlert(Idea Idea, LevelCross Cross, double Price)
{
    private string Level => Idea.Entry!.Value.ToString("N2", Format.Catalan);
    public string Title => $"{Idea.Symbol} ha passat {Level}";
    public string Text => $"Va tancar {(Cross.Up ? "per sobre" : "per sota")} del nivell el {Format.Date(Cross.Date)}. " +
        $"Últim tancament: {Price.ToString("N2", Format.Catalan)} ({Format.Percent(Price / Idea.Entry!.Value - 1)} respecte del nivell).";

    /// <summary>Canvia si la persona posa un altre nivell o si el preu torna enrere i el passa un altre dia: aleshores es torna a avisar.</summary>
    internal string Key => string.Create(CultureInfo.InvariantCulture, $"{Idea.Entry}|{Cross.Up}|{Cross.Date:yyyy-MM-dd}");

    /// <summary>Null si no és una idea per vigilar, si ja no se segueix o si l'últim tancament no és a l'altra banda. La sessió en curs no compta.</summary>
    public static LevelAlert? For(Idea idea, PriceHistory prices)
    {
        if (idea is not { Direction: Direction.Watch, StoppedOn: null } || prices.ClosedBars is not { Count: > 0 } bars) return null;
        return TradePlan.Follow(idea, bars).Cross is { Holds: true } cross ? new(idea, cross, bars[^1].Close) : null;
    }
}

/// <summary>Recorda de quins avisos ja s'ha assabentat la persona, perquè cadascun arribi una sola vegada.</summary>
public sealed class SeenAlerts(string path)
{
    // La pantalla i la comprovació en segon pla són al mateix procés i poden coincidir.
    private static readonly Lock Gate = new();

    public bool Contains(LevelAlert alert)
    {
        lock (Gate) return Load().GetValueOrDefault(alert.Idea.Id) == alert.Key;
    }

    public void Add(params IEnumerable<LevelAlert> alerts)
    {
        lock (Gate)
        {
            var seen = Load();
            var changed = false;
            foreach (var a in alerts)
            {
                changed |= seen.GetValueOrDefault(a.Idea.Id) != a.Key;
                seen[a.Idea.Id] = a.Key;
            }
            if (!changed) return;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path + ".tmp", JsonSerializer.Serialize(seen, StoreJson.Default.DictionaryGuidString));
                File.Move(path + ".tmp", path, overwrite: true);
            }
            catch (IOException) { /* sense espai: com a molt, l'avís es repetirà */ }
        }
    }

    private Dictionary<Guid, string> Load()
    {
        try { return File.Exists(path) ? JsonSerializer.Deserialize(File.ReadAllText(path), StoreJson.Default.DictionaryGuidString) ?? [] : []; }
        catch (Exception e) when (e is JsonException or IOException) { return []; }
    }
}

/// <summary>La comprovació que es fa amb el programa tancat.</summary>
public sealed class LevelWatcher(IMarketData data, IdeaStore store, SyncClient sync, SeenAlerts seen)
{
    /// <summary>Els avisos que la persona encara no ha vist. Qui els ensenya els ha d'afegir després a <see cref="SeenAlerts"/>.</summary>
    public async Task<IReadOnlyList<LevelAlert>> CheckAsync(CancellationToken ct = default)
    {
        var ideas = store.Load();
        // Sense servidor, es mira el que hi ha en aquest dispositiu.
        try { ideas = await sync.PreviewAsync(ideas, ct); } catch (DataException) { }

        var alerts = new List<LevelAlert>();
        foreach (var same in ideas.Where(i => i is { Direction: Direction.Watch, Entry: not null, StoppedOn: null }).GroupBy(i => i.Symbol))
        {
            try
            {
                var prices = await data.GetPricesAsync(same.Key, ct);
                alerts.AddRange(same.Select(i => LevelAlert.For(i, prices)).OfType<LevelAlert>().Where(a => !seen.Contains(a)));
            }
            catch (DataException) { /* una acció sense dades no ha de fer perdre els avisos de les altres */ }
        }
        return alerts;
    }
}
