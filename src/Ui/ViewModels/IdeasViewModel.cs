using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using TradingHelper.App.Views;
using TradingHelper.Core;

namespace TradingHelper.App.ViewModels;

public partial class FoundIdeaViewModel(FoundIdea found) : ObservableObject
{
    public static string[] Directions { get; } = ["Pujarà", "Baixarà", "A vigilar"]; // en el mateix ordre que Direction

    [ObservableProperty] private bool _selected = found.Certain;
    [ObservableProperty] private int _directionIndex = (int)found.Direction;

    public string Symbol => found.Symbol;
    public string Detail => $"{(found.Author.Length > 0 ? found.Author : "Sense autor")} · {Format.LongDate(found.Date)}{(found.Certain ? "" : " · potser no és una acció")}";
    public string Text => found.Text;

    public Idea ToIdea() => new()
    {
        Symbol = found.Symbol, Author = found.Author, Date = found.Date, Text = found.Text,
        Direction = (Direction)DirectionIndex,
    };
}

public sealed record IdeaRow(Idea Idea, IdeaOutcome? Outcome, string Status, PlanResult? Plan = null, IReadOnlyList<Bar>? Bars = null, DateTimeOffset? SavedAt = null, LevelAlert? Crossed = null, Momentum? Momentum = null)
{
    public string Subtitle => $"{(Idea.Author.Length > 0 ? Idea.Author + " · " : "")}{Direction} · {DateText}";
    public bool IsStopped => Idea.StoppedOn is not null;
    public string ResultText => Idea.Direction == Core.Direction.Watch && Bars is not null ? PlanDetail : Outcome is null ? Status : $"Acció {StockText}, índex {IndexText}. Avantatge: {EdgeText}";

    /// <summary>El color de la targeta al mòbil: com va la idea o, si té pla, com va el pla.</summary>
    public IBrush Stripe => IsStopped ? Neutral : (Plan is { State: not PlanState.None } ? Plan.State is PlanState.NeedsEntry or PlanState.Waiting ? null : Plan.Return : Outcome?.Edge) switch
    {
        _ when Plan?.Cross is { } c => c.Holds ? Beyond : Waiting,
        > 0 => Tone.Good,
        < 0 => Tone.Bad,
        _ => Plan?.State is PlanState.NeedsEntry or PlanState.Waiting or PlanState.NeedsLevel or PlanState.Watching ? Waiting : Neutral,
    };
    private static readonly IBrush Waiting = Brush.Parse("#E0A100"), Neutral = Brush.Parse("#9DB2D3"), Beyond = Brush.Parse("#257DE0");

    private string Level => Idea.Entry!.Value.ToString("N2", Format.Catalan);
    /// <summary>Distància de l'últim preu al nivell.</summary>
    private string FromLevel => Format.Percent(Bars![^1].Close / Idea.Entry!.Value - 1);

    /// <summary>L'avís per a la part de dalt de la llista, mentre el preu segueixi a l'altra banda del nivell.</summary>
    public string? Alert => !IsStopped && Plan?.Cross is { Holds: true } c
        ? c.IsLastBar ? $"{Symbol} és {Side(c)} de {Level} amb l'últim preu, del {Format.Date(c.Date)}." : $"{Symbol} va tancar {Side(c)} de {Level} el {Format.Date(c.Date)} i s'hi manté."
        : null;
    private static string Side(LevelCross c) => c.Up ? "per sobre" : "per sota";

    public string PlanText => IsStopped ? "Ja no la segueixes" : Plan?.State switch
    {
        PlanState.NeedsEntry => "Falta l'entrada",
        PlanState.Waiting => "Esperant preu",
        PlanState.NeedsLevel => "Falta el nivell",
        PlanState.Watching => $"Vigilant {Level}",
        PlanState.Crossed => !Plan.Cross!.Holds ? "Ha tornat enrere" : Plan.Cross.Up ? $"▲ Ha passat {Level}" : $"▼ Ha passat {Level}",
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
                PlanState.NeedsLevel => "Posa-hi el nivell que cal vigilar i t'avisaré quan el preu hi tanqui a l'altra banda.",
                PlanState.Watching => $"Encara no ha passat el nivell; ara el preu és a {FromLevel} d'aquest nivell.",
                PlanState.Crossed => CrossDetail(Plan.Cross!),
                PlanState.Open => $"Hi hauries entrat el {Format.Date(Plan.Entered!.Value)} i ara tindries {Format.Percent(Plan.Return)}.",
                PlanState.TargetHit => $"Entrada el {Format.Date(Plan.Entered!.Value)} i objectiu el {Format.Date(Plan.Exited!.Value)}: {Format.Percent(Plan.Return)}.",
                PlanState.StopHit => $"Entrada el {Format.Date(Plan.Entered!.Value)} i stop el {Format.Date(Plan.Exited!.Value)}: {Format.Percent(Plan.Return)}.",
                _ => "Sense pla: compto que compres al tancament de l'endemà.",
            };
            return Idea.Direction != Core.Direction.Watch && TradePlan.RewardToRisk(Idea) is { } r ? $"{text} Pots guanyar {Format.Number(r)} € per cada euro que arrisques." : text;
        }
    }

    private string CrossDetail(LevelCross c)
    {
        var text = c.IsLastBar ? $"L'últim preu, del {Format.Date(c.Date)}, és {Side(c)} del nivell" : $"Va tancar {Side(c)} del nivell el {Format.Date(c.Date)}";
        if (c.VolumeRatio is { } v) text += $", amb {Format.Number(v)} vegades el volum normal";
        text += c.Holds ? $". Ara és a {FromLevel} del nivell." : $", però ha tornat enrere: ara és a {FromLevel} del nivell.";
        return c.IsLastBar ? text + " Si la sessió encara és oberta, el preu i el volum poden canviar." : text;
    }

    /// <summary>Val la pena avisar que ha perdut força. Si el pla ja ha acabat, tant és.</summary>
    public bool IsWeak => !IsStopped && Plan?.State is not (PlanState.TargetHit or PlanState.StopHit) && Momentum?.LostSince(Idea) == true;

    public string MomentumText => Momentum switch
    {
        null => "",
        { LostOn: { } day } m => $"{(m.LostSince(Idea) ? "Ha perdut força" : "No té força")}: el {Format.Date(day)} el preu i l'EMA 21 van quedar {(m.Up ? "per sota de l'EMA 50 i encara no s'han recuperat" : "per sobre de l'EMA 50 i encara no han tornat a baixar")}.",
        var m => $"Manté la força {(m.Up ? "a l'alça" : "a la baixa")}, segons l'EMA 21 i l'EMA 50.",
    };

    public string Symbol => Idea.Symbol;
    public string Author => Idea.Author;
    public DateOnly Date => Idea.Date;
    public string DateText => Format.Date(Idea.Date);
    public string Direction => FoundIdeaViewModel.Directions[(int)Idea.Direction];
    public double? Stock => Outcome?.Stock;
    public double? Edge => Outcome?.Edge;
    public string StockText => Format.Percent(Outcome?.Stock);
    public string IndexText => Format.Percent(Outcome?.Index);
    public string EdgeText => Format.Percent(Outcome?.Edge);
    public string MonthText => Format.Percent(Outcome?.EdgeAfterMonth);
    public string QuarterText => Format.Percent(Outcome?.EdgeAfterQuarter);
}

/// <summary>Una idea tal com es veu a la pantalla de l'empresa.</summary>
public sealed record SharedIdea(IdeaRow Row, Bitmap? Chart)
{
    public string Title => $"{(Row.Author.Length > 0 ? Row.Author : "Sense autor")} · {Row.Direction.ToLowerInvariant()} · {Row.DateText}{(Row.IsStopped ? " · ja no la segueixes" : "")}";
    public string Text => Row.Idea.Text;
    public string PlanDetail => Row.PlanDetail;
}

/// <summary>Una acció que ha perdut força, amb totes les idees seguides que ho noten.</summary>
public sealed record WeakStock(IReadOnlyList<IdeaRow> Rows)
{
    public string Text => $"{Rows[0].Symbol}: {char.ToLowerInvariant(Rows[0].MomentumText[0])}{Rows[0].MomentumText[1..]}";
}

internal static class Charts
{
    /// <summary>Null si no en té o si el fitxer no es pot obrir.</summary>
    public static Bitmap? LoadChart(this IdeaStore store, Idea idea)
    {
        if (store.ChartPath(idea) is not { } path || !File.Exists(path)) return null;
        try { return new Bitmap(path); }
        catch (Exception e) when (e is IOException or ArgumentException or InvalidOperationException) { return null; }
    }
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
    private readonly SeenAlerts _seen;
    private readonly Action<string> _open;
    private readonly List<Idea> _ideas;
    private IReadOnlyList<IdeaRow> _all = [];
    private DateTime _today = DateTime.Today;

    [ObservableProperty] private string _pasted = "";
    [ObservableProperty] private string _defaultAuthor = "";
    [ObservableProperty] private IdeaDetailViewModel? _detail;
    [ObservableProperty] private DateTime? _defaultDate = DateTime.Today;
    [ObservableProperty] private string _message = "";
    /// <summary>Les idees per vigilar que ja han passat el nivell i les accions amb un moviment inusual.</summary>
    [ObservableProperty] private string _alerts = "";
    /// <summary>Hi ha alguna idea amb un nivell per vigilar.</summary>
    [ObservableProperty] private bool _isWatching;
    [ObservableProperty] private IReadOnlyList<WeakStock> _weak = [];
    /// <summary>«Mostra les que ja no segueixes (2)». Buit si no n'hi ha cap.</summary>
    [ObservableProperty] private string _stoppedText = "";
    [ObservableProperty] private bool _showStopped;
    [ObservableProperty] private bool _hasFound;
    [ObservableProperty] private bool _isEmpty;
    [ObservableProperty] private string _syncCode = "";
    [ObservableProperty] private string _syncStatus = "";
    [ObservableProperty] private bool _isSynced;
    [ObservableProperty] private IdeaRow? _selectedRow;

    public IdeasViewModel(IMarketData data, IdeaStore store, InvestingNotes notes, SyncClient sync, SeenAlerts seen, Action<string> open, Action show)
    {
        (_data, _store, _notes, _sync, _seen, _open) = (data, store, notes, sync, seen, open);
        _syncCode = sync.Code?.ToString() ?? "";
        IsSynced = sync.Code is not null;
        _ideas = store.Load();
        IsEmpty = _ideas.All(i => i.IsWaiting);
        Waiting = new(data, _ideas, store, SaveAndRefresh, () => RefreshCommand.ExecuteAsync(null), idea => { show(); SelectedRow = Find(idea.Id); }, open);
    }

    /// <summary>La llista «En espera».</summary>
    public WaitingViewModel Waiting { get; }
    public ObservableCollection<FoundIdeaViewModel> Found { get; } = [];
    public ObservableCollection<IdeaRow> Rows { get; } = [];
    /// <summary>Totes les accions, també les que ja no se segueixen: provar una estratègia només amb les bones enganyaria.</summary>
    public IReadOnlyList<string> Symbols => [.. _all.Select(r => r.Symbol).Distinct()];
    public ObservableCollection<AuthorRow> Authors { get; } = [];

    [RelayCommand]
    private void Search()
    {
        Found.Clear();
        ShowToday();
        var today = DateOnly.FromDateTime(DateTime.Today);
        var date = DefaultDate is { } d ? DateOnly.FromDateTime(d) : today;
        foreach (var f in MessageParser.Parse(Pasted, date, today, Universe.KnownSymbols, DefaultAuthor.Trim())) Found.Add(new(f));
        HasFound = Found.Count > 0;
        Message = HasFound ? "" : "No hi he trobat cap acció. Escriu els símbols amb $ al davant (per exemple $AAPL) o amb la borsa (SAN.MC).";
    }

    [RelayCommand]
    private async Task Save()
    {
        var added = 0;
        foreach (var idea in Found.Where(f => f.Selected).Select(f => f.ToIdea()))
        {
            if (_ideas.Any(i => !i.IsWaiting && i.Symbol == idea.Symbol && i.Author == idea.Author && i.Date == idea.Date)) continue;
            idea.Touch();
            _ideas.Add(idea);
            added++;
        }
        await FinishFound(added == 1 ? "He desat 1 idea nova." : $"He desat {added} idees noves.");
    }

    /// <summary>Criden l'atenció, però no és el moment: van a l'altra llista.</summary>
    [RelayCommand]
    private async Task SaveWaiting()
    {
        var added = Found.Where(f => f.Selected).Select(f => f.ToIdea()).ToList().Count(i => Waiting.Put(i.Symbol, i.Author, i.Date, i.Direction, i.Text));
        await FinishFound(added switch { 0 => "No he afegit res a «En espera»: ja hi eren.", 1 => "He posat 1 acció a «En espera».", _ => $"He posat {added} accions a «En espera»." });
    }

    private async Task FinishFound(string message)
    {
        Found.Clear();
        HasFound = false;
        Pasted = "";
        DefaultDate = _today; // la data triada era per a aquests missatges, no per als pròxims
        await SaveAndRefresh();
        if (Message.Length == 0) Message = message;
    }

    [RelayCommand]
    private async Task Refresh()
    {
        ShowToday();
        await SyncAsync();
        IsEmpty = _ideas.All(i => i.IsWaiting);
        Message = IsEmpty ? "" : "Actualitzant preus…";
        var waiting = Waiting.ShowAsync();
        var rows = await Task.WhenAll(_ideas.Where(i => !i.IsWaiting).ToList().Select(EvaluateAsync));
        await waiting;
        var selected = SelectedRow?.Idea.Id;
        _all = [.. rows.OrderByDescending(r => r.Date)];
        ShowRows();
        Weak = [.. _all.Where(r => r.IsWeak).GroupBy(r => (r.Symbol, r.Momentum!.Up)).Select(g => new WeakStock([.. g]))];
        var stopped = _all.Count(r => r.IsStopped);
        StoppedText = stopped == 0 ? "" : $"Mostra les que ja no segueixes ({stopped})";
        // Les que ja no se segueixen també compten: si no, deixar les dolentes faria semblar que l'autor encerta més.
        Authors.Clear();
        foreach (var a in IdeaTracker.ByAuthor(rows.Select(r => r.Outcome).OfType<IdeaOutcome>())) Authors.Add(new(a));
        SelectedRow = _all.FirstOrDefault(r => r.Idea.Id == selected);
        Alerts = string.Join("\n", rows.Select(r => r.Alert).OfType<string>()
            .Concat(rows.Where(r => r.Bars is not null && !r.IsStopped).DistinctBy(r => r.Symbol).Select(r => MoveTexts.Alert(r.Symbol, r.Bars!, DateOnly.FromDateTime(DateTime.Today))).OfType<string>()));
        _seen.Add(rows.Select(r => r.Crossed).OfType<LevelAlert>()); // ja són a la pantalla: no cal cap notificació
        IsWatching = _ideas.Any(i => i is { Direction: Direction.Watch, Entry: not null, StoppedOn: null });
        Message = Format.SavedNotice(rows.Select(r => r.SavedAt));
    }

    /// <summary>El programa pot estar dies obert, sobretot al mòbil: si ningú ha triat cap data, la que surt ha de ser la d'avui.</summary>
    private void ShowToday()
    {
        if (DefaultDate == _today) DefaultDate = DateTime.Today;
        _today = DateTime.Today;
    }

    private void ShowRows()
    {
        Rows.Clear();
        foreach (var row in _all.Where(r => ShowStopped || !r.IsStopped)) Rows.Add(row);
    }

    partial void OnShowStoppedChanged(bool value) => ShowRows();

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

    /// <summary>Les idees desades sobre una empresa, amb la gràfica i el text de qui les va escriure.</summary>
    public IReadOnlyList<SharedIdea> About(string symbol, IReadOnlyList<Bar> bars) =>
        [.. _ideas.Where(i => !i.IsWaiting && i.Symbol == symbol).OrderByDescending(i => i.Date).Select(i => new SharedIdea(new(i, null, "", TradePlan.Follow(i, bars), bars), _store.LoadChart(i)))];

    [RelayCommand]
    private void CloseDetail() => SelectedRow = null;

    /// <summary>En editar una idea s'obre el detall i, si no s'ha pogut avaluar, es diu per què.</summary>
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
            return new(idea, outcome, outcome is null ? idea.Direction == Direction.Watch ? "–" : plan.State is PlanState.NeedsEntry or PlanState.Waiting ? "Encara no" : "Massa recent" : outcome.Beat ? "✓ Sí" : "✗ No", plan, stock.Bars,
                new[] { stock.SavedAt, index.SavedAt }.Min(), LevelAlert.For(idea, stock), Momentum.For(idea, stock.ClosedBars));
        }
        catch (DataException e) { return new(idea, null, e.Message); }
    }

    /// <summary>Clicar una idea obre l'anàlisi de l'empresa. Sense fila, la de la idea que s'està editant.</summary>
    [RelayCommand]
    private void Open(IdeaRow? row)
    {
        if ((row ?? SelectedRow) is not { } r) return;
        SelectedRow = null;
        _open(r.Symbol);
    }

    [RelayCommand]
    private void Edit(IdeaRow row) => SelectedRow = Find(row.Idea.Id);

    private IdeaRow? Find(Guid id) => _all.FirstOrDefault(r => r.Idea.Id == id);

    /// <summary>Les idees es conserven, però ja no avisen ni surten a la llista.</summary>
    [RelayCommand]
    private Task StopWeak(WeakStock weak) => Follow(weak.Rows, false);

    /// <summary>Deixa de seguir la idea oberta o, si ja no se seguia, la torna a seguir.</summary>
    [RelayCommand]
    private async Task ToggleFollow()
    {
        if (SelectedRow is not { } row) return;
        SelectedRow = null;
        await Follow([row], row.IsStopped);
    }

    /// <summary>
    /// N'apunta una còpia a «En espera» i deixa de seguir la idea. L'original es conserva i segueix comptant per a l'autor:
    /// si no, apartar les que van malament faria semblar que encerta més.
    /// </summary>
    [RelayCommand]
    private async Task PutOnHold()
    {
        if (SelectedRow is not { } row) return;
        SelectedRow = null;
        var added = Waiting.Put(row.Symbol, row.Author, DateOnly.FromDateTime(DateTime.Today), row.Idea.Direction, row.Idea.Text);
        await Follow([row], false);
        Message = added ? $"{row.Symbol} ara és a «En espera» i ja no la segueixes a «Idees»." : $"{row.Symbol} ja era a «En espera». Ja no la segueixes a «Idees».";
    }

    private async Task Follow(IReadOnlyList<IdeaRow> rows, bool follow)
    {
        foreach (var idea in _ideas.Where(i => rows.Any(r => r.Idea.Id == i.Id)))
        {
            idea.StoppedOn = follow ? null : DateOnly.FromDateTime(DateTime.Today);
            idea.Touch();
        }
        await SaveAndRefresh();
        if (Message.Length == 0) Message = follow ? $"Tornes a seguir {rows[0].Symbol}." : $"Ja no segueixes {rows[0].Symbol}. No s'ha esborrat: la pots recuperar amb «Mostra les que ja no segueixes».";
    }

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
