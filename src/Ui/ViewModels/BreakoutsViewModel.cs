using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TradingHelper.Core;

namespace TradingHelper.App.ViewModels;

/// <summary>Una línia de la taula: un grup de compres i com van anar.</summary>
public sealed record TradesRow(string Name, TradeStats? Stats, bool ShowCount = true)
{
    public string Count => ShowCount ? $"{Stats?.Count ?? 0}" : "–";
    public string Winners => Stats is null ? "–" : $"{Stats.Winners * 100:0} %";
    public string Average => Format.Percent(Stats?.Average);
}

public sealed record BreakoutRow(BreakoutTrade Trade)
{
    public string Date => Format.Date(Trade.Breakout.Date);
    public string Detail => $"Va passar {Trade.Breakout.Level.ToString("N2", Format.Catalan)} amb {Format.Number(Trade.Breakout.VolumeRatio!.Value)} vegades el volum normal" +
                            (Trade.Exited is null ? ". Encara no han passat els 3 mesos" : "");
    public string Return => Format.Percent(Trade.Return);
}

/// <summary>La prova de ruptures d'una empresa i, si es demana, de totes les accions de l'usuari juntes.</summary>
public partial class BreakoutsViewModel(IMarketData data, Func<IReadOnlyList<string>> mySymbols) : ObservableObject
{
    public static string Explanation { get; } =
        "Una ruptura és un dia que l'acció tanca per sobre d'una resistència que ja es veia el dia abans. Té molt volum si és almenys 1,5 vegades el normal. " +
        "La prova compra al tancament de l'endemà i ven al cap de 63 sessions, uns 3 mesos. Inclou un cost del 0,1 % per cada compra o venda; no inclou impostos.";

    [ObservableProperty] private string _verdict = "";
    [ObservableProperty] private string _holdText = "";
    [ObservableProperty] private IReadOnlyList<TradesRow> _rows = [];
    [ObservableProperty] private IReadOnlyList<BreakoutRow> _cases = [];
    [ObservableProperty] private string _allMessage = "";
    [ObservableProperty] private string _allVerdict = "";
    [ObservableProperty] private string _allHoldText = "";
    [ObservableProperty] private IReadOnlyList<TradesRow> _allRows = [];

    /// <summary>Null si l'empresa no té prou preus.</summary>
    public void Show(BreakoutStudy? study)
    {
        if (study is null)
        {
            (Verdict, HoldText, Rows, Cases) = ("Calen almenys dos anys de preus per fer aquesta prova.", "", [], []);
            return;
        }
        Rows = Table([study]);
        Verdict = Describe([study]);
        HoldText = $"Tenint {study.Symbol} només després d'aquestes ruptures hauries fet {Format.Percent(study.Strategy.Annual)} l'any, amb diners invertits el {study.Strategy.TimeInvested * 100:0} % del temps. " +
                   $"Comprant i mantenint, {Format.Percent(study.Hold.Annual)} l'any.";
        Cases = [.. study.High.Reverse().Select(t => new BreakoutRow(t))];
    }

    [RelayCommand(IncludeCancelCommand = true)]
    private async Task TestAll(CancellationToken ct)
    {
        (AllVerdict, AllHoldText, AllRows) = ("", "", []);
        var symbols = mySymbols();
        if (symbols.Count == 0) { AllMessage = "Encara no tens cap acció desada a «Idees»."; return; }
        var studies = new List<BreakoutStudy>();
        var skipped = new List<string>();
        var saved = new List<DateTimeOffset?>();
        var done = 0;
        AllMessage = $"0 de {symbols.Count} accions provades…";
        try
        {
            await Task.WhenAll(symbols.Select(async symbol =>
            {
                try
                {
                    var prices = await data.GetPricesAsync(symbol, ct);
                    var bars = prices.ClosedBars;
                    if (Backtester.HasEnoughData(bars))
                    {
                        studies.Add(await Task.Run(() => Breakouts.Study(symbol, bars), ct));
                        saved.Add(prices.SavedAt);
                    }
                    else skipped.Add(symbol);
                }
                catch (DataException) { skipped.Add(symbol); }
                AllMessage = $"{++done} de {symbols.Count} accions provades…";
            }));
        }
        catch (OperationCanceledException) { AllMessage = "Prova aturada."; return; }

        AllMessage = $"{(studies.Count == 1 ? "1 acció provada" : $"{studies.Count} accions provades")}.";
        if (skipped.Count > 0) AllMessage += $" Sense prou preus: {string.Join(", ", skipped.Order())}.";
        if (Format.SavedNotice(saved) is { Length: > 0 } notice) AllMessage += $" {notice}";
        if (studies.Count == 0) return;
        AllRows = Table(studies);
        AllVerdict = Describe(studies);
        AllHoldText = $"Comprant només aquestes ruptures hauries guanyat més que comprant i mantenint en {studies.Count(s => s.Strategy.Annual > s.Hold.Annual)} de {studies.Count} accions.";
    }

    private static IReadOnlyList<TradesRow> Table(IReadOnlyList<BreakoutStudy> studies) =>
    [
        new("Ruptures amb molt volum", Closed(studies.SelectMany(s => s.High))),
        new("Ruptures amb menys volum", Closed(studies.SelectMany(s => s.Normal))),
        new("Comprar un dia qualsevol", Breakouts.AnyDay(studies) ?? (studies.Count == 1 ? studies[0].AnyDay : null), ShowCount: false),
    ];

    private static TradeStats? Closed(IEnumerable<BreakoutTrade> trades) => TradeStats.Of([.. trades.Where(t => t.Exited is not null).Select(t => t.Return)]);

    private static string Describe(IReadOnlyList<BreakoutStudy> studies)
    {
        var trades = studies.SelectMany(s => s.High).ToList();
        if (Closed(trades) is not { } stats) return "No hi ha cap ruptura amb molt volum que ja tingui resultat. No es pot treure cap conclusió.";
        var anyDay = Breakouts.AnyDay(studies)!;
        var numbers = $"De mitjana, {Format.Percent(stats.Average)} en 3 mesos. Comprant un dia qualsevol, {Format.Percent(anyDay.Average)}.";
        return Breakouts.Judge(trades) switch
        {
            BreakoutVerdict.TooFew when stats.Count < Breakouts.MinimumTrades =>
                $"Massa pocs casos per treure'n conclusions: {(stats.Count == 1 ? "1 ruptura" : $"{stats.Count} ruptures")} amb molt volum, i en calen almenys {Breakouts.MinimumTrades}. Els números de sota poden ser sort.",
            BreakoutVerdict.TooFew => $"Hi ha {stats.Count} ruptures amb molt volum, però massa juntes en el temps per treure'n conclusions. Els números de sota poden ser sort.",
            BreakoutVerdict.Better => $"Ha anat millor que comprar un dia qualsevol, i costa d'explicar només per sort. {numbers} El passat no garanteix el futur.",
            BreakoutVerdict.Worse => $"Ha anat pitjor que comprar un dia qualsevol, i costa d'explicar només per sort. {numbers}",
            _ => $"Cap avantatge clar: la diferència amb comprar un dia qualsevol pot ser sort. {numbers}",
        };
    }
}
