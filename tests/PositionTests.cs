using TradingHelper.App.ViewModels;
using TradingHelper.Core;
using Xunit;

namespace TradingHelper.Tests;

public class PositionTests
{
    private static readonly DateOnly Day = new(2026, 12, 23);

    private static PriceHistory Prices(string currency, params double[] closes) =>
        new("X", "X", currency, [.. closes.Select((c, i) => new Bar(Day.AddDays(i - closes.Length + 1), c, c))]);

    private static PositionViewModel Filled(PriceHistory prices, double? rate, string entry, string exit, string loss)
    {
        var p = new PositionViewModel();
        p.Show(prices, [], rate is { } r ? Prices("EUR", r) : null);
        (p.Entry, p.Exit, p.MaxLoss) = (entry, exit, loss);
        return p;
    }

    [Theory]
    [InlineData(180, 165, 150, 10)]
    [InlineData(180, 165, 149.99, 9)] // sempre cap avall: mai més pèrdua de la que s'ha dit
    [InlineData(1.10, 1.00, 0.30, 3)] // els decimals binaris donarien 2
    [InlineData(180, 165, 10, 0)]
    public void Shares_never_risk_more_than_asked(double entry, double exit, double loss, double shares)
    {
        var size = PositionSize.Calculate(entry, exit, loss);
        Assert.Equal(shares, size.Shares);
        Assert.Equal(shares * entry, size.Cost, 6);
        Assert.True(size.Loss <= loss + 1e-6);
    }

    [Fact]
    public void A_gap_loses_more() => Assert.Equal(315, PositionSize.Calculate(180, 165, 150).LossAt(148.5), 6);

    [Fact]
    public void Euros_are_converted_for_a_stock_in_dollars()
    {
        var p = Filled(Prices("USD", 180), 0.9, "180", "165", "135 €"); // 135 EUR = 150 USD
        Assert.Equal("Com a molt, 10 accions", p.Shares);
        Assert.Equal("Hi has de posar 1.620,00 EUR (1.800,00 USD). Si vens a 165,00, perds 135,00 EUR (150,00 USD).", p.Detail);
        Assert.Contains("a 148,50, perds 283,50 EUR (315,00 USD)", p.GapText);
        Assert.Contains("1 USD = 0,9000 EUR", p.RateText);
    }

    [Fact]
    public void Stock_in_euros_needs_no_rate()
    {
        var p = Filled(Prices("EUR", 10), null, "10", "9", "50");
        Assert.Equal("Hi has de posar 500,00 EUR. Si vens a 9,00, perds 50,00 EUR.", p.Detail);
        Assert.Equal("", p.RateText);
    }

    [Fact]
    public void London_prices_are_in_pence()
    {
        var p = Filled(Prices("GBp", 500), 1.2, "500", "450", "60"); // 60 EUR = 50 GBP, i cada acció arrisca 0,50 GBP
        Assert.Equal("Com a molt, 100 accions", p.Shares);
        Assert.StartsWith("Hi has de posar 600,00 EUR (500,00 GBP).", p.Detail);
        Assert.Equal("GBPEUR=X", Money.Of("GBp").EuroRateSymbol);
    }

    [Fact]
    public void Without_a_rate_the_loss_is_asked_in_the_stock_currency()
    {
        var p = Filled(Prices("USD", 180), 0.9, "180", "165", "150");
        p.Show(Prices("USD", 180), [], null);
        Assert.Equal(("Pèrdua màxima (USD)", ""), (p.LossLabel, p.MaxLoss)); // 150 euros no són 150 dòlars
        (p.Exit, p.MaxLoss) = ("165", "150");
        Assert.Equal("Hi has de posar 1.800,00 USD. Si vens a 165,00, perds 150,00 USD.", p.Detail);
    }

    [Theory]
    [InlineData("165", "180", "150", "per sota")]
    [InlineData("180", "180", "150", "per sota")]
    [InlineData("180", "un", "150", "números")]
    [InlineData("180", "165", "0", "números")]
    public void Wrong_numbers_are_explained(string entry, string exit, string loss, string error)
    {
        var p = Filled(Prices("EUR", 180), null, entry, exit, loss);
        Assert.Contains(error, p.Error);
        Assert.Equal("", p.Shares + p.Detail);
    }

    [Fact]
    public void One_share_can_be_too_much()
    {
        var p = Filled(Prices("EUR", 180), null, "180", "165", "10");
        Assert.Equal("Cap acció", p.Shares);
        Assert.Contains("15,00 EUR", p.Detail);
    }

    [Fact]
    public void Prices_come_from_the_plan_and_the_loss_is_kept()
    {
        var idea = new Idea { Symbol = "X", Author = "Pau", Date = Day.AddDays(-1), Entry = 90, Stop = 85 };
        var p = new PositionViewModel { MaxLoss = "100" };
        Show(100, 101, 102); // encara no ha baixat a 90
        Assert.Equal(("90", "85", "100"), (p.Entry, p.Exit, p.MaxLoss));
        Assert.Contains("del pla de Pau", p.Source);
        Show(100, 101, 89); // ja s'hi ha entrat: ara es compraria a l'últim preu
        Assert.Equal(("89", "85"), (p.Entry, p.Exit));
        Show(100, 101, 80); // el pla ja s'ha acabat
        Assert.Equal(("80", ""), (p.Entry, p.Exit));
        idea.StoppedOn = Day;
        Show(100, 101, 102);
        Assert.Equal(("102", ""), (p.Entry, p.Exit));
        idea.StoppedOn = null;
        (idea.Direction, idea.Stop) = (Direction.Bearish, 95);
        Show(100, 101, 102);
        Assert.Equal(("102", ""), (p.Entry, p.Exit));

        void Show(params double[] closes)
        {
            var prices = Prices("EUR", closes);
            p.Show(prices, [new(new(idea, null, "", TradePlan.Follow(idea, prices.Bars), prices.Bars), null)], null);
        }
    }
}
