using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Avalonia.Media;
using TradingHelper.App.Views;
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

public sealed record IdeaRow(Idea Idea, IdeaOutcome? Outcome, string Status, PlanResult? Plan = null, IReadOnlyList<Bar>? Bars = null, DateTimeOffset? SavedAt = null)
{
    public string Subtitle => $"{(Idea.Author.Length > 0 ? Idea.Author + " · " : "")}{Direction} · {DateText}";
    public string ResultText => Outcome is null ? Status : $"Acció {StockText}, índex {IndexText}. Avantatge: {EdgeText}";

    /// <summary>El color de la targeta al mòbil: com va la idea o, si té pla, com va el pla.</summary>
    public IBrush Stripe => (Plan is { State: not PlanState.None } ? Plan.State is PlanState.NeedsEntry or PlanState.Waiting ? null : Plan.Return : Outcome?.Edge) switch
    {
        > 0 => Tone.Good,
        < 0 => Tone.Bad,
        _ => Plan?.State is PlanState.NeedsEntry or PlanState.Waiting ? Waiting : Neutral,
    };
    private static readonly IBrush Waiting = Brush.Parse("#E0A100"), Neutral = Brush.Parse("#9DB2D3");

    public string PlanText => Plan?.State switch
    {
        PlanState.NeedsEntry => "Falta l'entrada",
        PlanState.Waiting => "Esperant preu",
        PlanState.Open => $"Oberta {Format.Percent(Plan.Return)}",
        PlanState.TargetHit => $"Objectiu {Format.Percent(Plan.Return)}",
        PlanState.StopHit => $"Stop {Format.Percent(Plan.Return)}",
        _ => "–",
    };

    public string PlanDetail
    {
        get
        {
            var text = Plan?.State switch
            {
                PlanState.NeedsEntry => "El missatge parla d'esperar un preu. Posa-hi l'entrada i, si n'hi ha, l'stop i l'objectiu, i en faré el seguiment.",
                PlanState.Waiting => $"Encara no s'ha tocat l'entrada; ara el preu és a {Format.Percent(Bars![^1].Close / Idea.Entry!.Value - 1)} d'aquest nivell.",
                PlanState.Open => $"Hi hauries entrat el {Format.Date(Plan.Entered!.Value)} i ara tindries {Format.Percent(Plan.Return)}.",
                PlanState.TargetHit => $"Entrada el {Format.Date(Plan.Entered!.Value)} i objectiu el {Format.Date(Plan.Exited!.Value)}: {Format.Percent(Plan.Return)}.",
                PlanState.StopHit => $"Entrada el {Format.Date(Plan.Entered!.Value)} i stop el {Format.Date(Plan.Exited!.Value)}: {Format.Percent(Plan.Return)}.",
                _ => "Sense pla: compto que compres al tancament de l'endemà.",
            };
            return TradePlan.RewardToRisk(Idea) is { } r ? $"{text} Pots guanyar {Format.Number(r)} € per cada euro que arrisques." : text;
        }
    }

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
    private readonly InvestingNotes _notes;
    private readonly SyncClient _sync;
    private readonly Action<string> _open;
    private readonly List<Idea> _ideas;

    [ObservableProperty] private string _pasted = "";
    [ObservableProperty] private string _defaultAuthor = "";
    [ObservableProperty] private IdeaDetailViewModel? _detail;
    [ObservableProperty] private DateTime? _defaultDate = DateTime.Today;
    [ObservableProperty] private string _message = "";
    [ObservableProperty] private bool _hasFound;
    [ObservableProperty] private bool _isEmpty;
    [ObservableProperty] private string _syncCode = "";
    [ObservableProperty] private string _syncStatus = "";
    [ObservableProperty] private bool _isSynced;
    [ObservableProperty] private IdeaRow? _selectedRow;

    public IdeasViewModel(IMarketData data, IdeaStore store, InvestingNotes notes, SyncClient sync, Action<string> open)
    {
        (_data, _store, _notes, _sync, _open) = (data, store, notes, sync, open);
        _syncCode = sync.Code?.ToString() ?? "";
        IsSynced = sync.Code is not null;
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
        foreach (var f in MessageParser.Parse(Pasted, date, today, Universe.KnownSymbols, monthFirst, DefaultAuthor.Trim())) Found.Add(new(f));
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
            idea.Touch();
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
        await SyncAsync();
        IsEmpty = _ideas.Count == 0;
        Message = IsEmpty ? "" : "Actualitzant preus…";
        var rows = await Task.WhenAll(_ideas.ToList().Select(EvaluateAsync));
        var selected = SelectedRow?.Idea.Id;
        Rows.Clear();
        foreach (var row in rows.OrderByDescending(r => r.Date)) Rows.Add(row);
        Authors.Clear();
        foreach (var a in IdeaTracker.ByAuthor(rows.Select(r => r.Outcome).OfType<IdeaOutcome>())) Authors.Add(new(a));
        SelectedRow = Rows.FirstOrDefault(r => r.Idea.Id == selected);
        Message = Format.SavedNotice(rows.Select(r => r.SavedAt));
    }

    /// <summary>Si la sincronització falla, el programa segueix funcionant amb el que hi ha en aquest dispositiu.</summary>
    private async Task SyncAsync()
    {
        if (_sync.Code is null) return;
        SyncStatus = "Sincronitzant…";
        try
        {
            await _sync.SyncAsync(_ideas);
            SyncStatus = $"Sincronitzat a les {DateTime.Now:HH:mm}.";
        }
        catch (DataException e) { SyncStatus = e.Message; }
    }

    [RelayCommand]
    private async Task Connect()
    {
        if (Core.SyncCode.Parse(SyncCode) is not { } code) { SyncStatus = "Aquest codi no és correcte. Comença per TH1."; return; }
        _sync.SetCode(code);
        IsSynced = true;
        await RefreshCommand.ExecuteAsync(null);
    }

    [RelayCommand]
    private void Disconnect()
    {
        _sync.SetCode(null);
        (IsSynced, SyncCode, SyncStatus) = (false, "", "Desconnectat. Les idees d'aquest dispositiu es queden aquí.");
    }

    private async Task SaveAndRefresh()
    {
        _store.Save(_ideas);
        await RefreshCommand.ExecuteAsync(null);
    }

    [RelayCommand]
    private void CloseDetail() => SelectedRow = null;

    /// <summary>En triar una idea s'obre el detall i, si no s'ha pogut avaluar, es diu per què.</summary>
    partial void OnSelectedRowChanged(IdeaRow? value)
    {
        Detail = value is null ? null : new(value, _store, _notes.Find(value.Symbol), SaveAndRefresh);
        if (value is not null) Message = value.Bars is null ? value.Status : "";
    }

    private async Task<IdeaRow> EvaluateAsync(Idea idea)
    {
        try
        {
            var stock = await _data.GetPricesAsync(idea.Symbol);
            var index = await _data.GetPricesAsync(Benchmarks.For(idea.Symbol));
            var outcome = IdeaTracker.Evaluate(idea, stock.Bars, index.Bars);
            var plan = TradePlan.Follow(idea, stock.Bars);
            return new(idea, outcome, outcome is null ? plan.State is PlanState.NeedsEntry or PlanState.Waiting ? "Encara no" : "Massa recent" : outcome.Beat ? "✓ Sí" : "✗ No", plan, stock.Bars,
                new[] { stock.SavedAt, index.SavedAt }.Min());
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
        _store.MarkDeleted(r.Idea.Id);
        _store.Save(_ideas);
        await RefreshCommand.ExecuteAsync(null);
    }
}
