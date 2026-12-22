using System.Text.Json;

namespace TradingHelper.Core;

/// <summary>El que l'usuari ha llegit a InvestingPro i ha apuntat a mà. El programa no llegeix res del seu web.</summary>
public sealed record InvestingNote(double? FairValue, string Health, DateOnly Date, long Updated = 0)
{
    [System.Text.Json.Serialization.JsonIgnore] public bool IsEmpty => FairValue is null && Health.Length == 0;

    /// <summary>Quant hauria de pujar (o baixar, si és negatiu) el preu per arribar al Fair Value.</summary>
    public double? Upside(double price) => FairValue is { } f ? f / price - 1 : null;
}

public sealed class InvestingNotes
{
    private readonly string _path;
    private readonly Dictionary<string, InvestingNote> _notes;

    public InvestingNotes(string path)
    {
        _path = path;
        _notes = Load();
    }

    public InvestingNote? Find(string symbol) => _notes.GetValueOrDefault(symbol) is { IsEmpty: false } note ? note : null;

    /// <summary>Totes, també les buidades: cal recordar-les perquè un altre dispositiu no torni a portar el valor antic.</summary>
    internal IReadOnlyDictionary<string, InvestingNote> All => _notes;

    public void Set(string symbol, InvestingNote note) => Put(symbol, note with { Updated = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() });

    internal void Put(string symbol, InvestingNote note)
    {
        _notes[symbol] = note;
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        File.WriteAllText(_path + ".tmp", JsonSerializer.Serialize(_notes, StoreJson.Default.DictionaryStringInvestingNote));
        File.Move(_path + ".tmp", _path, overwrite: true);
    }

    /// <summary>Cerca de l'empresa a Investing.com. Amb borsa europea es busca pel nom, perquè allà els símbols són diferents.</summary>
    public static Uri SearchPage(string symbol)
    {
        var known = Universe.Find(symbol).Name;
        var query = !symbol.Contains('.') ? symbol : known != symbol ? known : symbol[..symbol.IndexOf('.')];
        return new Uri("https://es.investing.com/search/?q=" + Uri.EscapeDataString(query));
    }

    private Dictionary<string, InvestingNote> Load()
    {
        if (!File.Exists(_path)) return [];
        try { return JsonSerializer.Deserialize(File.ReadAllText(_path), StoreJson.Default.DictionaryStringInvestingNote) ?? []; }
        catch (JsonException)
        {
            File.Copy(_path, _path + ".malmes", overwrite: true);
            return [];
        }
    }
}
