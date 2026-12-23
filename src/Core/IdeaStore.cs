using System.Text.Json;

namespace TradingHelper.Core;

/// <summary>Desa les idees en un fitxer de l'ordinador de l'usuari.</summary>
public sealed class IdeaStore(string path)
{
    /// <summary>Carpeta on es guarden les gràfiques de les idees.</summary>
    public string ChartFolder { get; } = Path.Combine(Path.GetDirectoryName(path)!, "grafiques");

    public string? ChartPath(Idea idea) => idea.Chart is { } c ? Path.Combine(ChartFolder, Path.GetFileName(c)) : null;

    public List<Idea> Load()
    {
        if (!File.Exists(path)) return [];
        try { return JsonSerializer.Deserialize(File.ReadAllText(path), StoreJson.Default.ListIdea) ?? []; }
        catch (JsonException)
        {
            // No es perd res: el fitxer malmès queda guardat al costat.
            File.Copy(path, path + ".malmes", overwrite: true);
            return [];
        }
    }

    public void Save(IEnumerable<Idea> ideas)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path + ".tmp", JsonSerializer.Serialize(ideas.ToList(), StoreJson.Default.ListIdea));
        File.Move(path + ".tmp", path, overwrite: true);
    }

    private string DeletedPath => Path.Combine(Path.GetDirectoryName(path)!, "esborrades.json");

    /// <summary>Idees esborrades i quan: cal recordar-ho perquè un altre dispositiu no les torni a portar.</summary>
    public Dictionary<Guid, long> LoadDeleted()
    {
        if (!File.Exists(DeletedPath)) return [];
        try { return JsonSerializer.Deserialize(File.ReadAllText(DeletedPath), StoreJson.Default.DictionaryGuidInt64) ?? []; }
        catch (JsonException) { return []; }
    }

    public void SaveDeleted(Dictionary<Guid, long> deleted)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(DeletedPath + ".tmp", JsonSerializer.Serialize(deleted, StoreJson.Default.DictionaryGuidInt64));
        File.Move(DeletedPath + ".tmp", DeletedPath, overwrite: true);
    }

    public void MarkDeleted(Guid id)
    {
        var deleted = LoadDeleted();
        deleted[id] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        SaveDeleted(deleted);
    }
}
