using TradingHelper.Core;
using Xunit;

namespace TradingHelper.Tests;

public class MarketTests
{
    private static Moves Month(double? month, double? trend = null) => new(null, null, month, null, trend);

    [Fact]
    public void Every_company_of_the_index_has_a_sector_fund()
    {
        Assert.Equal(11, Sector.All.Select(s => s.Fund).Distinct().Count());
        Assert.All(Universe.SP500, c => Assert.NotNull(Sector.Of(c.Symbol)));
        Assert.Equal("XLK", Sector.Of("NVDA")!.Fund);
        Assert.Null(Sector.Of("SAN.MC")); // també és de finances, però no del S&P 500
        Assert.Null(Sector.Of("SHOP"));
    }

    [Fact]
    public void Moves_count_sessions_and_dividends()
    {
        var bars = Enumerable.Range(0, 253).Select(i => new Bar(new DateOnly(2025, 1, 1).AddDays(i), 100, i == 252 ? 110 : i == 0 ? 55 : 100)).ToList();
        var m = Moves.Of(bars);
        Assert.Equal(0.10, m.Day!.Value, 9);
        Assert.Equal(0.10, m.Month!.Value, 9);
        Assert.Equal(1.0, m.Year!.Value, 9);
        Assert.Equal(0, m.Trend!.Value, 9);
        Assert.Equal(new Moves(0.10, null, null, null, null).Week, Moves.Of(bars.TakeLast(3).ToList()).Week);
        Assert.Null(Moves.Of(bars.TakeLast(150).ToList()).Trend);
    }

    [Fact]
    public void Summary_says_how_many_sectors_rise()
    {
        var text = MarketSummary.Describe(Month(0.02, -0.01), [(Sector.All[0], Month(-0.03)), (Sector.All[7], Month(0.05)), (Sector.All[2], Month(null))]);
        Assert.Equal("En un mes, el S&P 500 ha fet +2,0 % i és per sota de la mitjana de 200 sessions. Pugen 1 dels 2 sectors. El que va millor és Energia (+5,0 %) i el que va pitjor, Tecnologia (-3,0 %).", text);
        Assert.Equal("", MarketSummary.Describe(Month(null), []));
    }

    [Theory]
    [InlineData(0.08, 0.07, true, "més o menys com el seu sector")]
    [InlineData(0.08, 0.02, true, "6,0 punts millor que el seu sector")]
    [InlineData(-0.08, 0.02, false, "10,0 punts pitjor que l'índex")]
    public void Compares_the_stock_with_its_sector(double stock, double other, bool isSector, string expected) =>
        Assert.Contains(expected, MarketSummary.Compare(Month(stock), Month(other), isSector));
}
