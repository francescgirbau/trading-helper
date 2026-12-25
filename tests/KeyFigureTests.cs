using TradingHelper.Core;
using Xunit;

namespace TradingHelper.Tests;

public class KeyFigureTests
{
    private static PriceHistory Prices(IEnumerable<double> closes, string currency = "USD", double lastVolume = 100)
    {
        var c = closes.ToList();
        return new("X", "X", currency, [.. c.Select((p, i) => new Bar(new DateOnly(2025, 1, 1).AddDays(i), p, p, Volume: i == c.Count - 1 ? lastVolume : 100))]);
    }

    private static SignalFilter Filter(string start) => SignalFilter.All.Single(f => f.Name.StartsWith(start));

    [Fact]
    public void Rsi_matches_the_published_example()
    {
        // L'exemple de StockCharts per a RSI(14): 70,46 el primer dia i 66,25 el segon.
        double[] c = [44.34, 44.09, 44.15, 43.61, 44.33, 44.83, 45.10, 45.42, 45.84, 46.08, 45.89, 46.03, 45.61, 46.28, 46.28, 46.00];
        Assert.Equal(70.46, PriceSignals.RsiOf(Prices(c.Take(15)).Bars, 14)!.Value, 1);
        Assert.Equal(66.25, PriceSignals.RsiOf(Prices(c).Bars, 14)!.Value, 1);
        Assert.Null(PriceSignals.RsiOf(Prices(c.Take(14)).Bars, 14));
        Assert.Null(PriceSignals.RsiOf(Prices(Enumerable.Repeat(5d, 40)).Bars, 14));
    }

    [Fact]
    public void Signals_find_highs_lows_and_volume()
    {
        var rising = PriceSignals.Of(Prices(Enumerable.Range(100, 300).Select(i => (double)i), lastVolume: 250));
        Assert.Equal(0, rising.FromHigh!.Value, 9);
        Assert.Equal(399.0 / 148 - 1, rising.FromLow!.Value, 9); // només compten les últimes 252 sessions
        Assert.Equal(2.5, rising.VolumeRatio!.Value, 9);
        Assert.True(Filter("A prop del màxim").Matches(rising) && Filter("Volum").Matches(rising) && Filter("Ha pujat").Matches(rising));
        Assert.False(Filter("A prop del mínim").Matches(rising) || Filter("Ha baixat").Matches(rising));
        // Sense prou historial no se sap, i no passa cap filtre de l'any.
        var recent = PriceSignals.Of(Prices(Enumerable.Range(100, 60).Select(i => (double)i)));
        Assert.False(Filter("A prop del màxim").Matches(recent) || Filter("A prop del mínim").Matches(recent));
    }

    [Fact]
    public void An_open_session_does_not_count()
    {
        var prices = Prices(Enumerable.Range(100, 300).Select(i => (double)i), lastVolume: 1) with { LastBarMayChange = true };
        Assert.Equal(1, PriceSignals.Of(prices).VolumeRatio!.Value, 9);
    }

    [Theory]
    [InlineData("USD", "USD", "1.000 milions USD", "4,0", "+5,0 %")]
    [InlineData("GBp", "GBP", "10 milions GBP", "0,0", "+500,0 %")]
    [InlineData("USD", "CNY", "1.000 milions USD", "–", "–")]
    public void Figures_only_mix_the_same_currency(string price, string accounts, string cap, string sales, string cash)
    {
        var f = new Fundamentals("X", accounts, [new(new DateOnly(2025, 12, 31)) { DilutedShares = 1e7, Revenue = 2.5e8, FreeCashFlow = 5e7, Equity = -1 }, new(new DateOnly(2026, 1, 3))], null, accounts);
        var figures = KeyFigures.Of(Prices(Enumerable.Repeat(100d, 300), price), f).ToDictionary(k => k.Title, k => k.Value);
        Assert.Equal((cap, sales, cash), (figures["Valor a la borsa"], figures["Preu / vendes"], figures["Caixa lliure / valor"]));
        Assert.Equal("–", figures["Preu / valor comptable"]);
        Assert.All(KeyFigures.Of(Prices([5d]), null), k => Assert.Equal("–", k.Value));
    }
}
