using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TradingHelper.Core;

namespace TradingHelper.App.ViewModels;

/// <param name="Sector">Null si és un índex o una acció.</param>
/// <param name="Line">Els preus dels últims sis mesos, per dibuixar la tendència.</param>
public sealed record MovesRow(string Name, string Symbol, Moves Moves, Sector? Sector = null, IReadOnlyList<double>? Line = null)
{
    public const int LineSessions = 126;
    /// <summary>Si el preu és per sobre o per sota de la mitjana de 200 sessions, amb lletres.</summary>
    public string TrendText => Moves.Trend is { } t ? $"{(t >= 0 ? "Alcista" : "Baixista")} {Trend}" : "";
    public string Day => Format.Percent(Moves.Day);
    public string Week => Format.Percent(Moves.Week);
    public string Month => Format.Percent(Moves.Month);
    public string Year => Format.Percent(Moves.Year);
    public string Trend => Format.Percent(Moves.Trend);
    // Per ordenar les columnes: el que no se sap queda al final.
    public double DayValue => Moves.Day ?? double.NegativeInfinity;
    public double WeekValue => Moves.Week ?? double.NegativeInfinity;
    public double MonthValue => Moves.Month ?? double.NegativeInfinity;
    public double YearValue => Moves.Year ?? double.NegativeInfinity;
    public double TrendValue => Moves.Trend ?? double.NegativeInfinity;
}

/// <summary>Visió general: com van els índexs i cada sector del S&amp;P 500.</summary>
public partial class MarketViewModel(IMarketData data, Action<Sector> openSector) : ObservableObject
{
    private static readonly (string Name, string Fund)[] Indexes =
        [("S&P 500", "SPY"), ("Nasdaq 100", "QQQ"), ("EUA, empreses petites", "IWM"), ("Europa", "EXSA.DE")];

    [ObservableProperty] private string _summary = "";
    [ObservableProperty] private string _message = "";

    public ObservableCollection<MovesRow> Markets { get; } = [];
    public ObservableCollection<MovesRow> Sectors { get; } = [];

    /// <summary>Els preus ja es desen a cada aparell: tornar a obrir la pantalla no els torna a baixar si estan al dia.</summary>
    [RelayCommand]
    private async Task Refresh()
    {
        if (Sectors.Count == 0) Message = "Buscant dades del mercat…";
        var errors = new List<string>();
        var saved = new List<DateTimeOffset?>();
        DateOnly? last = null;

        var markets = Task.WhenAll(Indexes.Select(i => Row(i.Name, i.Fund, null)));
        var sectors = Task.WhenAll(Sector.All.Select(s => Row(s.Name, s.Fund, s)));
        var marketRows = (await markets).OfType<MovesRow>().ToList();
        var sectorRows = (await sectors).OfType<MovesRow>().OrderByDescending(r => r.MonthValue).ToList();

        Replace(Markets, marketRows);
        Replace(Sectors, sectorRows);
        Summary = marketRows.FirstOrDefault(r => r.Symbol == "SPY") is { } spy
            ? MarketSummary.Describe(spy.Moves, [.. sectorRows.Select(r => (r.Sector!, r.Moves))]) : "";
        var date = last is { } d ? $"Última sessió: {Format.Date(d)}." : "";
        var failed = errors.Count > 0 ? $"{errors.Count} sense dades. {errors[0]}" : "";
        Message = string.Join(" ", new[] { date, Format.SavedNotice(saved), failed }.Where(t => t.Length > 0));

        async Task<MovesRow?> Row(string name, string fund, Sector? sector)
        {
            try
            {
                var prices = await data.GetPricesAsync(fund);
                saved.Add(prices.SavedAt);
                if (last is null || prices.Bars[^1].Date > last) last = prices.Bars[^1].Date;
                return new(name, fund, Moves.Of(prices.Bars), sector, [.. prices.Bars.TakeLast(MovesRow.LineSessions).Select(b => b.Adjusted)]);
            }
            catch (DataException e) { errors.Add(e.Message); return null; }
        }
    }

    [RelayCommand]
    private void Open(MovesRow? row) { if (row?.Sector is { } s) openSector(s); }

    private static void Replace(ObservableCollection<MovesRow> rows, List<MovesRow> fresh)
    {
        rows.Clear();
        foreach (var r in fresh) rows.Add(r);
    }
}
