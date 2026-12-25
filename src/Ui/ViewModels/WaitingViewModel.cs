using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TradingHelper.Core;

namespace TradingHelper.App.ViewModels;

/// <summary>Una acció en espera: per què crida l'atenció i com ha anat des que es va apuntar.</summary>
public partial class WaitingRow(Idea idea, PriceHistory? prices, string error = "") : ObservableObject
{
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsChanged))] private string _note = idea.Text;

    public Idea Idea => idea;
    public string Symbol => idea.Symbol;
    public string Name => prices is null || prices.Name == Symbol ? "" : prices.Name;
    public string Source => idea.Author.Length > 0 ? $"{idea.Author} · {Format.Date(idea.Date)}" : $"Apuntada el {Format.Date(idea.Date)}";
    /// <summary>La nota s'ha canviat i encara no s'ha desat.</summary>
    public bool IsChanged => Note.Trim() != idea.Text;
    public DateTimeOffset? SavedAt => prices?.SavedAt;

    public string PriceText
    {
        get
        {
            if (prices?.Bars is not { Count: > 0 } bars) return error;
            var text = $"Ara: {bars[^1].Close.ToString("N2", Format.Catalan)} {prices.Currency}.";
            // Sense cap sessió després d'apuntar-la, encara no hi ha res per comparar.
            if (bars[^1].Date > idea.Date && bars.LastOrDefault(b => b.Date <= idea.Date) is { Adjusted: > 0 } start)
                text += $" Des del {Format.Date(idea.Date)}: {Format.Percent(bars[^1].Adjusted / start.Adjusted - 1)}.";
            return text;
        }
    }

    public string TrendText => prices is not null && Indicators.Trend(prices.Bars) is { } t
        ? $"Tendència {(t >= 0 ? "alcista" : "baixista")}: {Format.Percent(t)} respecte de l'EMA de 200 sessions." : "";
}

/// <summary>
/// «En espera»: accions que criden l'atenció però en què encara no és el moment d'entrar. No avisen ni compten als resultats.
/// Comparteix les idees amb <see cref="IdeasViewModel"/>, que les desa i les sincronitza.
/// </summary>
/// <param name="changed">Desa les idees i actualitza les dues llistes.</param>
/// <param name="edit">Ensenya a «Idees» la idea que hi acaba de passar.</param>
public partial class WaitingViewModel(IMarketData data, List<Idea> ideas, IdeaStore store, Func<Task> changed, Func<Task> refresh, Action<Idea> edit, Action<string> open) : ObservableObject
{
    /// <summary>Qui signa les idees que surten d'aquesta llista: el moment d'entrar l'ha triat la persona, no qui en va parlar.</summary>
    internal const string Me = "Jo";

    [ObservableProperty] private string _symbol = "";
    [ObservableProperty] private string _note = "";
    [ObservableProperty] private string _message = "";
    [ObservableProperty] private bool _isEmpty = !ideas.Any(i => i.IsWaiting);

    public ObservableCollection<WaitingRow> Rows { get; } = [];

    /// <summary>Apunta una acció sense desar encara. Fals si ja hi era.</summary>
    internal bool Put(string symbol, string author, DateOnly date, Direction direction, string note)
    {
        if (ideas.Any(i => i.IsWaiting && i.Symbol == symbol)) return false;
        var idea = new Idea { Symbol = symbol, Author = author, Date = date, Direction = direction, Text = note.Trim(), OnHold = true, StoppedOn = DateOnly.FromDateTime(DateTime.Today) };
        idea.Touch();
        ideas.Add(idea);
        return true;
    }

    internal async Task ShowAsync()
    {
        var rows = await Task.WhenAll(ideas.Where(i => i.IsWaiting).OrderByDescending(i => i.Date).ToList().Select(async i =>
        {
            try { return new WaitingRow(i, await data.GetPricesAsync(i.Symbol)); }
            catch (DataException e) { return new WaitingRow(i, null, e.Message); }
        }));
        // Actualitzar no ha de fer perdre una nota a mig escriure.
        foreach (var draft in Rows.Where(r => r.IsChanged))
            if (rows.FirstOrDefault(r => r.Idea.Id == draft.Idea.Id) is { } row) row.Note = draft.Note;
        Rows.Clear();
        foreach (var row in rows) Rows.Add(row);
        IsEmpty = rows.Length == 0;
        Message = Format.SavedNotice(rows.Select(r => r.SavedAt));
    }

    [RelayCommand]
    private Task Refresh() => refresh();

    [RelayCommand]
    private async Task Add()
    {
        var symbol = Symbol.Trim().TrimStart('$').ToUpperInvariant();
        if (symbol.Length == 0) { Message = "Escriu el símbol de l'acció, per exemple AAPL o SAN.MC."; return; }
        if (!Put(symbol, "", DateOnly.FromDateTime(DateTime.Today), Direction.Watch, Note)) { Message = $"{symbol} ja és en espera. Pots canviar-ne la nota a la llista."; return; }
        (Symbol, Note) = ("", "");
        await changed();
    }

    [RelayCommand]
    private async Task SaveNote(WaitingRow row)
    {
        if (Find(row) is not { } idea) return;
        idea.Text = row.Note = row.Note.Trim();
        idea.Touch();
        await changed();
    }

    /// <summary>Ara sí que és el moment: passa a «Idees» i compta des d'avui, no des que es va apuntar.</summary>
    [RelayCommand]
    private async Task Follow(WaitingRow row)
    {
        if (Find(row) is not { } idea) return;
        var note = row.Note.Trim();
        idea.Text = idea.Author.Length > 0 && idea.Author != Me ? $"Idea de {idea.Author}: {note}" : note;
        (idea.Author, idea.Date, idea.OnHold, idea.StoppedOn) = (Me, DateOnly.FromDateTime(DateTime.Today), false, null);
        idea.Touch();
        await changed();
        edit(idea);
    }

    [RelayCommand]
    private async Task Remove(WaitingRow row)
    {
        if (ideas.RemoveAll(i => i.Id == row.Idea.Id) == 0) return;
        store.MarkDeleted(row.Idea.Id);
        await changed();
    }

    [RelayCommand]
    private void Open(WaitingRow row) => open(row.Symbol);

    // La sincronització pot haver canviat l'objecte per la versió d'un altre aparell.
    private Idea? Find(WaitingRow row) => ideas.FirstOrDefault(i => i.Id == row.Idea.Id);
}
