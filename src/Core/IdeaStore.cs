using System.Text.Json;

namespace TradingHelper.Core;

/// <summary>Desa les idees en un fitxer de l'ordinador de l'usuari.</summary>
public sealed class IdeaStore(string path)
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    /// <summary>Carpeta on es guarden les gràfiques de les idees.</summary>
    public string ChartFolder { get; } = Path.Combine(Path.GetDirectoryName(path)!, "grafiques");

    public string? ChartPath(Idea idea) => idea.Chart is { } c ? Path.Combine(ChartFolder, Path.GetFileName(c)) : null;

    public List<Idea> Load()
    {
        if (!File.Exists(path)) return [];
        try { return JsonSerializer.Deserialize<List<Idea>>(File.ReadAllText(path)) ?? []; }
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
        File.WriteAllText(path + ".tmp", JsonSerializer.Serialize(ideas.ToList(), Options));
        File.Move(path + ".tmp", path, overwrite: true);
    }
}
