using System.Collections.ObjectModel;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TradingHelper.App.Views;
using TradingHelper.Core;

namespace TradingHelper.App.ViewModels;

public sealed record CheckRow(Check Check)
{
    public string Title => Check.Title;
    public string Value => Check.Value;
    public string Why => Check.Why;
    public string Icon => Check.Result switch { CheckResult.Good => "✓", CheckResult.Doubtful => "!", CheckResult.Bad => "✗", _ => "?" };
    public string Label => Check.Result switch { CheckResult.Good => "Bé", CheckResult.Doubtful => "Dubtós", CheckResult.Bad => "Malament", _ => "Sense nota" };
    public IBrush Background => Brush.Parse(Check.Result switch { CheckResult.Good => "#D8F3DC", CheckResult.Doubtful => "#FFEFC2", CheckResult.Bad => "#FBDADA", _ => "#E8EAED" });
}

public sealed record BacktestRow(BacktestResult Result)
{
    public string Name => Result.Strategy.Name;
    public string Explanation => Result.Strategy.Explanation;
    public string Annual => Format.Percent(Result.Annual);
    public string Drawdown => Format.Percent(Result.MaxDrawdown);
    public string First => Format.Percent(Result.AnnualFirstHalf);
    public string Second => Format.Percent(Result.AnnualSecondHalf);
    public string Invested => $"{Result.TimeInvested * 100:0} %";
    public string Halves => $"1a meitat {First}, 2a meitat {Second}. Pitjor caiguda {Drawdown}";
    public int Trades => Result.Trades;
}

public partial class CompanyViewModel(IMarketData data, InvestingNotes notes, Func<string, IReadOnlyList<Bar>, IReadOnlyList<SharedIdea>>? ideasAbout = null, Func<IReadOnlyList<string>>? mySymbols = null) : ObservableObject
{
    private CancellationTokenSource? _running;

    [ObservableProperty] private string _symbol = "";
    [ObservableProperty] private string _message = "Escriu un símbol, per exemple AAPL, o SAN.MC per a la borsa espanyola.";
    [ObservableProperty] private bool _hasResult;
    [ObservableProperty] private string _title = "";
    [ObservableProperty] private string _summary = "";
    [ObservableProperty] private InvestingViewModel? _investing;
    [ObservableProperty] private string _backtestNote = "";
    [ObservableProperty] private IReadOnlyList<ChartSeries> _priceChart = [];
    [ObservableProperty] private CandleData? _candles;
    /// <summary>Les idees desades sobre aquesta empresa.</summary>
    [ObservableProperty] private IReadOnlyList<SharedIdea> _sharedIdeas = [];
    /// <summary>Posició a <see cref="Ranges"/>.</summary>
    [ObservableProperty] private int _rangeIndex = 1;
    [ObservableProperty] private string _levelsText = "";
    [ObservableProperty] private string _moveText = "";
    [ObservableProperty] private bool _showBands = true;
    [ObservableProperty] private string _bandsText = "";
    /// <summary>El mercat, el sector (si és del S&amp;P 500) i l'acció, per veure si puja ella o puja tot.</summary>
    [ObservableProperty] private IReadOnlyList<MovesRow> _comparison = [];
    [ObservableProperty] private string _comparisonText = "";
    [ObservableProperty] private IReadOnlyList<KeyFigure> _figures = [];
    [ObservableProperty] private IReadOnlyList<ChartSeries> _backtestChart = [];
    [ObservableProperty] private BacktestRow? _selectedBacktest;

    public ObservableCollection<CheckRow> Checks { get; } = [];
    public ObservableCollection<BacktestRow> Backtests { get; } = [];
    public PositionViewModel Position { get; } = new();
    public BreakoutsViewModel Breakouts { get; } = new(data, mySymbols ?? (() => []));

    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task Analyze()
    {
        var symbol = Symbol.Trim().TrimStart('$').ToUpperInvariant();
        if (symbol.Length == 0) return;
        _running?.Cancel();
        var cts = _running = new CancellationTokenSource();
        HasResult = false;
        Message = $"Buscant dades de {symbol}…";
        try
        {
            var prices = await data.GetPricesAsync(symbol, cts.Token);
            Fundamentals? fundamentals = null;
            var warning = "";
            try { fundamentals = await data.GetFundamentalsAsync(symbol, cts.Token); }
            catch (DataException e) { warning = $"No he pogut llegir els comptes: {e.Message}"; }

            var benchmark = Benchmarks.For(symbol);
            PriceHistory? index = null;
            try { index = await data.GetPricesAsync(benchmark, cts.Token); }
            catch (DataException e) { warning += $" No he pogut comparar amb l'índex: {e.Message}"; }
            var sector = Sector.Of(symbol);
            PriceHistory? fund = null;
            try { if (sector is not null) fund = await data.GetPricesAsync(sector.Fund, cts.Token); }
            catch (DataException e) { warning += $" No he pogut comparar amb el sector: {e.Message}"; }
            PriceHistory? rate = null;
            try { if (Money.Of(prices.Currency).EuroRateSymbol is { } pair) rate = await data.GetPricesAsync(pair, cts.Token); }
            catch (DataException) { /* «Quant comprar» ja diu que falta el canvi */ }
            // A part, perquè al mòbil les proves històriques poden trigar prou per encallar la pantalla.
            var bars = prices.Bars;
            var closed = prices.ClosedBars;
            var tests = await Task.Run(() => Backtester.HasEnoughData(bars) ? Backtester.Strategies.Select(s => new BacktestRow(Backtester.Run(bars, s))).ToList() : []);
            var breakouts = await Task.Run(() => Backtester.HasEnoughData(closed) ? Core.Breakouts.Study(symbol, closed) : null);
            if (cts.IsCancellationRequested) return;

            Show(prices, fundamentals, index, benchmark, tests);
            Position.Show(prices, SharedIdeas, rate);
            Breakouts.Show(breakouts);
            Compare(prices, index, benchmark, fund, sector);
            Message = $"{Format.SavedNotice(prices.SavedAt, fundamentals?.SavedAt, index?.SavedAt, fund?.SavedAt, rate?.SavedAt)} {warning.Trim()}".Trim();
        }
        catch (DataException e) when (!cts.IsCancellationRequested) { Message = e.Message; }
        catch (OperationCanceledException) { /* s'ha demanat una altra empresa */ }
    }

    private void Compare(PriceHistory prices, PriceHistory? index, string benchmark, PriceHistory? fund, Sector? sector)
    {
        var stock = new MovesRow(prices.Symbol, prices.Symbol, Moves.Of(prices.Bars));
        var rows = new List<MovesRow>();
        if (index is not null) rows.Add(new(Benchmarks.NameOf(benchmark), benchmark, Moves.Of(index.Bars)));
        if (fund is not null) rows.Add(new(sector!.Name, sector.Fund, Moves.Of(fund.Bars), sector));
        ComparisonText = rows.Count > 0 ? MarketSummary.Compare(stock.Moves, rows[^1].Moves, fund is not null) : "";
        Comparison = rows.Count > 0 ? [.. rows, stock] : [];
    }

    private void Show(PriceHistory prices, Fundamentals? fundamentals, PriceHistory? index, string benchmark, List<BacktestRow> tests)
    {
        var bars = prices.Bars;
        var company = Universe.Find(prices.Symbol);
        var report = CompanyAnalyzer.Analyze(prices, fundamentals, company.IsFinancial);
        Title = $"{prices.Name} ({prices.Symbol})";
        Summary = $"Passa {report.Good} de {report.Known} comprovacions i en falla {report.Bad}. " +
                  $"Últim tancament: {bars[^1].Close.ToString("N2", Format.Catalan)} {prices.Currency}, {Format.Date(bars[^1].Date)}.";
        Figures = KeyFigures.Of(prices, fundamentals);
        Investing = new(notes, prices);
        Checks.Clear();
        foreach (var c in report.Checks) Checks.Add(new(c));

        var from = bars[^1].Date.AddYears(-5);
        if (index is not null && index.Bars[0].Date > from) from = index.Bars[0].Date;
        if (bars[0].Date > from) from = bars[0].Date;
        var series = new List<ChartSeries> { Rebased(prices.Symbol, bars, from, 0) };
        if (index is not null) series.Add(Rebased(Benchmarks.NameOf(benchmark), index.Bars, from, 1));
        PriceChart = series;
        var levels = PriceLevels.Find(bars);
        SharedIdeas = ideasAbout?.Invoke(prices.Symbol, bars) ?? [];
        double[] watched = [.. SharedIdeas.Where(i => i.Row.Idea is { Direction: Direction.Watch, StoppedOn: null }).Select(i => i.Row.Idea.Entry).OfType<double>().Distinct()];
        _daily = new(bars, MovingAverage.Daily(bars), levels, 0, watched, BollingerBands.Daily(bars));
        BandsText = LevelTexts.Describe(_daily.Bands, bars[^1].Close);
        ShowRange();
        MoveText = MoveTexts.Describe(bars);
        LevelsText = LevelTexts.Describe(levels, bars[^1].Close);

        Backtests.Clear();
        if (tests.Count > 0)
        {
            foreach (var t in tests) Backtests.Add(t);
            SelectedBacktest = Backtests[1];
            BacktestNote = "Compara cada estratègia amb «Comprar i mantenir». Si només funciona en una de les dues meitats, segurament va ser sort. El passat no garanteix el futur.";
        }
        else
        {
            BacktestChart = [];
            BacktestNote = "Calen almenys dos anys de preus per fer la prova històrica.";
        }
        HasResult = true;
    }

    public static string[] Ranges { get; } = ["3 mesos", "6 mesos", "1 any", "3 anys"];
    private static readonly int[] Sessions = [63, 126, 252];
    private const int WeeksInThreeYears = 157;
    private CandleData? _daily;

    /// <summary>En tres anys hi ha massa dies perquè les veles es distingeixin: aleshores cada vela és una setmana.</summary>
    private void ShowRange()
    {
        if (_daily is not { } d || RangeIndex < 0) return;
        if (RangeIndex < Sessions.Length) { Candles = d with { Sessions = Sessions[RangeIndex] }; return; }
        var weeks = WeeklyBars.LastDays(d.Bars);
        Candles = d with
        {
            Bars = WeeklyBars.From(d.Bars),
            // Són les mateixes mitjanes per sessions, amb el valor que tenien al final de cada setmana.
            Averages = [.. d.Averages.Select(a => a with { Values = [.. weeks.Select(i => a.Values[i])] })],
            Bands = d.Bands.At(weeks),
            Sessions = WeeksInThreeYears, Weekly = true,
        };
    }

    partial void OnRangeIndexChanged(int value) => ShowRange();

    partial void OnSelectedBacktestChanged(BacktestRow? value)
    {
        if (value is null) return;
        var hold = Backtests[0].Result;
        var chart = new List<ChartSeries> { new(hold.Strategy.Name, Curve(hold), 1) };
        if (value != Backtests[0]) chart.Insert(0, new(value.Name, Curve(value.Result), 0));
        BacktestChart = chart;
    }

    private static List<ChartPoint> Curve(BacktestResult r) => r.Curve.Select(p => new ChartPoint(p.Date, p.Value * 100)).ToList();

    private static ChartSeries Rebased(string name, IReadOnlyList<Bar> bars, DateOnly from, int slot)
    {
        var part = bars.Where(b => b.Date >= from).ToList();
        return new(name, part.Select(b => new ChartPoint(b.Date, b.Adjusted / part[0].Adjusted * 100)).ToList(), slot);
    }
}
