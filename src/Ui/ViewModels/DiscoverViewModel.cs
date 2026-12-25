using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TradingHelper.Core;

namespace TradingHelper.App.ViewModels;

public sealed record SectorChoice(string Name, IReadOnlyList<Company> Companies)
{
    public override string ToString() => $"{Name} ({Companies.Count})";
}

public sealed record ScreenRow(ScreenResult Result)
{
    private string Value(string title) => Result.Report.Checks.First(c => c.Title == title).Value;

    public string Symbol => Result.Company.Symbol;
    public string Name => Result.Company.Name;
    public int Good => Result.Report.Good;
    public string Score => $"{Result.Report.Good} de {Result.Report.Known}";
    public double Year => Result.YearChange ?? double.NegativeInfinity;
    public string YearText => Format.Percent(Result.YearChange);
    public double Pe => Result.PriceToEarnings ?? double.PositiveInfinity;
    public string PeText => Result.PriceToEarnings is { } p ? Format.Number(p) : "–";
    public double High => Result.Signals.FromHigh ?? double.NegativeInfinity;
    public string HighText => Format.Percent(Result.Signals.FromHigh);
    public double Rsi => Result.Signals.Rsi ?? double.NegativeInfinity;
    public string RsiText => Result.Signals.Rsi is { } r ? r.ToString("0", Format.Catalan) : "–";
    public double Volume => Result.Signals.VolumeRatio ?? double.NegativeInfinity;
    public string VolumeText => Result.Signals.VolumeRatio is { } v ? $"{Format.Number(v)}×" : "–";
    public string Growth => Value("Creixement de vendes");
    public string Roe => Value("Rendibilitat (ROE)");
    public string Header => $"{Symbol} · {Name}";
    public string Figures => $"Vendes {Growth} · ROE {Roe} · PER {PeText} · Últim any {YearText}";
    public string SignalFigures => $"Des del màxim {HighText} · RSI {RsiText} · Volum {VolumeText}";
    public string Failed => string.Join(", ", Result.Report.Checks.Where(c => c.Result == CheckResult.Bad).Select(c => c.Title));
}

public partial class DiscoverViewModel : ObservableObject
{
    private readonly IMarketData _data;
    private readonly Action<string> _open;
    private readonly List<ScreenResult> _all = [];

    [ObservableProperty] private SectorChoice _sector;
    [ObservableProperty] private decimal? _maximumBad = 2;
    [ObservableProperty] private bool _onlyUptrend;
    [ObservableProperty] private SignalFilter _signal = SignalFilter.All[0];
    [ObservableProperty] private string _message = "Tria un sector i prem «Busca».";
    [ObservableProperty] private double _progress;
    [ObservableProperty] private ScreenRow? _selectedRow;

    public DiscoverViewModel(IMarketData data, Action<string> open)
    {
        (_data, _open) = (data, open);
        Sectors = [.. Core.Sector.All.Select(s => new SectorChoice("EUA · " + s.Name, Universe.SP500.Where(c => c.Sector == s.Key).ToList())),
            new SectorChoice("Espanya · empreses grans", Universe.Ibex)];
        _sector = Sectors[0];
    }

    public IReadOnlyList<SectorChoice> Sectors { get; }
    public IReadOnlyList<SignalFilter> Signals => SignalFilter.All;
    public ObservableCollection<ScreenRow> Rows { get; } = [];

    [RelayCommand(IncludeCancelCommand = true)]
    private async Task Scan(CancellationToken ct)
    {
        var companies = Sector.Companies;
        _all.Clear();
        Rows.Clear();
        int done = 0, failed = 0;
        string lastError = "";
        Progress = 0;
        try
        {
            await Task.WhenAll(companies.Select(async c =>
            {
                try { _all.Add(await Screener.ScreenAsync(_data, c, ct)); }
                catch (DataException e) { failed++; lastError = e.Message; }
                done++;
                Progress = 100.0 * done / companies.Count;
                Message = $"{done} de {companies.Count} empreses revisades…";
            }));
        }
        catch (OperationCanceledException) { /* mostrem el que ja tenim */ }
        ApplyFilter();
        if (Format.SavedNotice(_all.Select(r => r.SavedAt)) is { Length: > 0 } notice) Message += $" {notice}";
        if (failed > 0) Message += $" {failed} sense dades. {lastError}";
    }

    /// <summary>Tria un sector i en busca les empreses. Si n'hi havia una altra cerca a mitges, l'atura.</summary>
    public async Task ShowAsync(Sector sector)
    {
        while (ScanCommand.IsRunning)
        {
            ScanCommand.Cancel();
            await ScanCommand.ExecutionTask!;
        }
        Sector = Sectors[Core.Sector.All.ToList().IndexOf(sector)];
        await ScanCommand.ExecuteAsync(null);
    }

    partial void OnMaximumBadChanged(decimal? value) => ApplyFilter();
    partial void OnOnlyUptrendChanged(bool value) => ApplyFilter();
    partial void OnSignalChanged(SignalFilter value) => ApplyFilter();

    private void ApplyFilter()
    {
        if (_all.Count == 0) return;
        Rows.Clear();
        foreach (var r in _all
            .Where(r => r.Report.Bad <= (MaximumBad ?? 9))
            .Where(r => !OnlyUptrend || r.Report.Checks.First(c => c.Title == "Tendència").Result == CheckResult.Good)
            .Where(r => Signal.Matches(r.Signals))
            .OrderByDescending(r => r.Report.Good).ThenBy(r => r.Report.Bad)) Rows.Add(new(r));
        Message = $"{Rows.Count} de {_all.Count} empreses compleixen els filtres. Són punts de partida per investigar, no recomanacions.";
    }

    [RelayCommand]
    private void Open() { if (SelectedRow is { } r) _open(r.Symbol); }
}
