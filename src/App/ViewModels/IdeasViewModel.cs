using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TradingHelper.Core;

namespace TradingHelper.App.ViewModels;

public partial class FoundIdeaViewModel(FoundIdea found) : ObservableObject
{
    public static string[] Directions { get; } = ["Pujarà", "Baixarà"];

    [ObservableProperty] private bool _selected = found.Certain;
    [ObservableProperty] private int _directionIndex = found.Direction == Direction.Bullish ? 0 : 1;

    public string Symbol => found.Symbol;
    public string Detail => $"{(found.Author.Length > 0 ? found.Author : "Sense autor")} · {Format.LongDate(found.Date)}{(found.Certain ? "" : " · potser no és una acció")}";
    public string Text => found.Text;

    public Idea ToIdea() => new()
    {
        Symbol = found.Symbol, Author = found.Author, Date = found.Date, Text = found.Text,
        Direction = DirectionIndex == 0 ? Direction.Bullish : Direction.Bearish,
    };
}

public sealed record IdeaRow(Idea Idea, IdeaOutcome? Outcome, string Status)
{
    public string Symbol => Idea.Symbol;
    public string Author => Idea.Author;
    public DateOnly Date => Idea.Date;
    public string DateText => Format.Date(Idea.Date);
    public string Direction => Idea.Direction == Core.Direction.Bullish ? "Pujarà" : "Baixarà";
    public double? Stock => Outcome?.Stock;
    public double? Edge => Outcome?.Edge;
    public string StockText => Format.Percent(Outcome?.Stock);
    public string IndexText => Format.Percent(Outcome?.Index);
    public string EdgeText => Format.Percent(Outcome?.Edge);
    public string MonthText => Format.Percent(Outcome?.EdgeAfterMonth);
    public string QuarterText => Format.Percent(Outcome?.EdgeAfterQuarter);
}

public sealed record AuthorRow(AuthorRecord Record)
{
    public string Author => Record.Author;
    public int Ideas => Record.Ideas;
    public string Beat => $"{Record.Beat} de {Record.Ideas}";
    public string Median => Format.Percent(Record.MedianEdge);
    public string Average => Format.Percent(Record.AverageEdge);
    public string Reliability => Record.Reliability;
}

public partial class IdeasViewModel : ObservableObject
{
    private readonly IMarketData _data;
    private readonly IdeaStore _store;
    private readonly Action<string> _open;
    private readonly List<Idea> _ideas;

    [ObservableProperty] private string _pasted = "";
    [ObservableProperty] private DateTime? _defaultDate = DateTime.Today;
    [ObservableProperty] private string _message = "";
    [ObservableProperty] private bool _hasFound;
    [ObservableProperty] private bool _isEmpty;
    [ObservableProperty] private IdeaRow? _selectedRow;

    public IdeasViewModel(IMarketData data, IdeaStore store, Action<string> open)
    {
        (_data, _store, _open) = (data, store, open);
        _ideas = store.Load();
        IsEmpty = _ideas.Count == 0;
    }

    public ObservableCollection<FoundIdeaViewModel> Found { get; } = [];
    public ObservableCollection<IdeaRow> Rows { get; } = [];
    public ObservableCollection<AuthorRow> Authors { get; } = [];

    [RelayCommand]
    private void Search()
    {
        Found.Clear();
        var today = DateOnly.FromDateTime(DateTime.Today);
        var date = DefaultDate is { } d ? DateOnly.FromDateTime(d) : today;
        var monthFirst = CultureInfo.CurrentCulture.DateTimeFormat.ShortDatePattern.StartsWith('M');
        foreach (var f in MessageParser.Parse(Pasted, date, today, Universe.KnownSymbols, monthFirst)) Found.Add(new(f));
        HasFound = Found.Count > 0;
        Message = HasFound ? "" : "No hi he trobat cap acció. Escriu els símbols amb $ al davant (per exemple $AAPL) o amb la borsa (SAN.MC).";
    }

    [RelayCommand]
    private async Task Save()
    {
        var added = 0;
        foreach (var idea in Found.Where(f => f.Selected).Select(f => f.ToIdea()))
        {
            if (_ideas.Any(i => i.Symbol == idea.Symbol && i.Author == idea.Author && i.Date == idea.Date)) continue;
            _ideas.Add(idea);
            added++;
        }
        _store.Save(_ideas);
        Found.Clear();
        HasFound = false;
        Pasted = "";
        await RefreshCommand.ExecuteAsync(null);
        if (Message.Length == 0) Message = added == 1 ? "He desat 1 idea nova." : $"He desat {added} idees noves.";
    }

    [RelayCommand]
    private async Task Refresh()
    {
        IsEmpty = _ideas.Count == 0;
        Message = IsEmpty ? "" : "Actualitzant preus…";
        var rows = await Task.WhenAll(_ideas.ToList().Select(EvaluateAsync));
        Rows.Clear();
        foreach (var row in rows.OrderByDescending(r => r.Date)) Rows.Add(row);
        Authors.Clear();
        foreach (var a in IdeaTracker.ByAuthor(rows.Select(r => r.Outcome).OfType<IdeaOutcome>())) Authors.Add(new(a));
        Message = "";
    }

    /// <summary>En triar una idea s'ensenya el missatge original i, si no s'ha pogut avaluar, per què.</summary>
    partial void OnSelectedRowChanged(IdeaRow? value)
    {
        if (value is not null) Message = value.Outcome is null ? $"{value.Status} «{value.Idea.Text}»" : $"«{value.Idea.Text}»";
    }

    private async Task<IdeaRow> EvaluateAsync(Idea idea)
    {
        try
        {
            var stock = await _data.GetPricesAsync(idea.Symbol);
            var index = await _data.GetPricesAsync(Benchmarks.For(idea.Symbol));
            var outcome = IdeaTracker.Evaluate(idea, stock.Bars, index.Bars);
            return new(idea, outcome, outcome is null ? "Massa recent" : outcome.Beat ? "✓ Sí" : "✗ No");
        }
        catch (DataException e) { return new(idea, null, e.Message); }
    }

    [RelayCommand]
    private void Open() { if (SelectedRow is { } r) _open(r.Symbol); }

    [RelayCommand]
    private async Task Delete()
    {
        if (SelectedRow is not { } r) return;
        _ideas.RemoveAll(i => i.Id == r.Idea.Id);
        _store.Save(_ideas);
        await RefreshCommand.ExecuteAsync(null);
    }
}
