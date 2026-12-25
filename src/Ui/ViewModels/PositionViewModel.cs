using CommunityToolkit.Mvvm.ComponentModel;
using TradingHelper.Core;

namespace TradingHelper.App.ViewModels;

/// <summary>«Quant comprar»: a partir de l'entrada, la sortida i la pèrdua màxima, quantes accions. Es recalcula mentre s'escriu.</summary>
public partial class PositionViewModel : ObservableObject
{
    private Money _money = Money.Of("");
    private string _priceCurrency = "";
    /// <summary>Euros per unitat de la divisa de l'acció. Null si no se sap: aleshores la pèrdua es demana en la divisa de l'acció.</summary>
    private double? _rate;
    private string _lossCurrency = "";

    [ObservableProperty] private string _entry = "";
    [ObservableProperty] private string _exit = "";
    [ObservableProperty] private string _maxLoss = "";
    [ObservableProperty] private string _entryLabel = "";
    [ObservableProperty] private string _exitLabel = "";
    [ObservableProperty] private string _lossLabel = "";
    [ObservableProperty] private string _source = "";
    [ObservableProperty] private string _shares = "";
    [ObservableProperty] private string _detail = "";
    [ObservableProperty] private string _gapText = "";
    [ObservableProperty] private string _rateText = "";
    [ObservableProperty] private string _error = "";

    public static string Explanation =>
        "La pèrdua real pot ser més gran: si el preu cau de cop, d'un dia a l'altre o per una mala notícia, vendràs més avall de la sortida. " +
        "Si tens l'acció en una altra divisa, el canvi també es mou. No inclou comissions ni impostos.";

    /// <summary>Omple els preus en obrir una empresa. La pèrdua màxima es conserva d'una empresa a l'altra.</summary>
    public void Show(PriceHistory prices, IReadOnlyList<SharedIdea> ideas, PriceHistory? rate)
    {
        _priceCurrency = prices.Currency;
        _money = Money.Of(prices.Currency);
        _rate = _money.Currency == "EUR" ? 1 : rate?.Bars[^1].Close;
        var lossCurrency = _rate is null ? _money.Currency : "EUR";
        // Si canvia la divisa, el número que hi havia ja no vol dir el mateix.
        if (_lossCurrency.Length > 0 && lossCurrency != _lossCurrency) MaxLoss = "";
        _lossCurrency = lossCurrency;
        EntryLabel = $"Entrada ({_priceCurrency})";
        ExitLabel = $"Sortida si va malament ({_priceCurrency})";
        LossLabel = $"Pèrdua màxima ({_lossCurrency})";
        RateText = _money.Currency == "EUR" ? "" : rate is null
            ? $"No sé a quant va el canvi a euros, i per això tot és en {_money.Currency}."
            : $"Canvi: 1 {_money.Currency} = {rate.Bars[^1].Close.ToString("0.0000", Format.Catalan)} EUR, {Format.Date(rate.Bars[^1].Date)}.";

        var last = prices.Bars[^1].Close;
        var plan = ideas.FirstOrDefault(i => i.Row.Idea is { Direction: Direction.Bullish, StoppedOn: null, Stop: not null } && i.Row.Plan?.State is PlanState.Waiting or PlanState.Open);
        // Si el preu del pla ja s'ha tocat, ara es compraria al preu d'avui.
        var waiting = plan?.Row.Plan?.State == PlanState.Waiting;
        Entry = Text(waiting ? plan!.Row.Idea.Entry!.Value : last);
        Exit = plan is null ? "" : Text(plan.Row.Idea.Stop!.Value);
        var who = plan is { Row.Author.Length: > 0 } ? $" de {plan.Row.Author}" : "";
        Source = plan is null ? "L'entrada és l'últim preu. La pots canviar."
            : waiting ? $"L'entrada i la sortida són les del pla{who}. Les pots canviar."
            : $"L'entrada és l'últim preu i la sortida, l'stop del pla{who}. Les pots canviar.";
        Calculate();
    }

    partial void OnEntryChanged(string value) => Calculate();
    partial void OnExitChanged(string value) => Calculate();
    partial void OnMaxLossChanged(string value) => Calculate();

    private void Calculate()
    {
        Shares = Detail = GapText = Error = "";
        if (!IdeaDetailViewModel.TryRead(Entry, out var entry) || !IdeaDetailViewModel.TryRead(Exit, out var exit)
            || !IdeaDetailViewModel.TryRead(MaxLoss.Replace("€", ""), out var maxLoss))
        {
            Error = "Han de ser números més grans que zero, per exemple 351,50.";
            return;
        }
        if (entry is { } a && exit is { } b && b >= a) { Error = "La sortida ha de ser per sota de l'entrada."; return; }
        if (entry is not { } e || exit is not { } x || maxLoss is not { } loss) { Detail = "Omple els tres camps i et diré quantes accions."; return; }

        // Tot el càlcul es fa en la unitat del preu, i només es converteix per ensenyar-ho.
        var size = PositionSize.Calculate(e, x, loss / (_rate ?? 1) * _money.PerUnit);
        if (size.Shares < 1)
        {
            Shares = "Cap acció";
            Detail = $"Amb una de sola ja podries perdre {Amount(e - x)}, més del que has posat.";
            return;
        }
        Shares = size.Shares == 1 ? "Com a molt, 1 acció" : $"Com a molt, {size.Shares.ToString("N0", Format.Catalan)} accions";
        Detail = $"Hi has de posar {Amount(size.Cost)}. Si vens a {x.ToString("#,0.00##", Format.Catalan)}, perds {Amount(size.Loss)}.";
        var lower = x * (1 - PositionSize.Gap);
        GapText = $"Si el preu cau de cop i vens un {PositionSize.Gap * 100:0} % per sota de la sortida, a {lower.ToString("N2", Format.Catalan)}, perds {Amount(size.LossAt(lower))}.";
    }

    /// <summary>De la unitat del preu a diners, amb els euros al costat si l'acció és en una altra divisa.</summary>
    private string Amount(double inPriceUnits)
    {
        var money = inPriceUnits / _money.PerUnit;
        var own = $"{money.ToString("N2", Format.Catalan)} {_money.Currency}";
        return _money.Currency == "EUR" || _rate is not { } r ? own : $"{(money * r).ToString("N2", Format.Catalan)} EUR ({own})";
    }

    private static string Text(double price) => Math.Round(price, price < 10 ? 4 : 2).ToString("0.####", Format.Catalan);
}
