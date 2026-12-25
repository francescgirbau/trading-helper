using TradingHelper.Core;
using Xunit;

namespace TradingHelper.Tests;

public class BreakoutTests
{
    private static readonly DateOnly Start = new(2020, 1, 1);

    /// <summary>Puja i baixa entre 100 i 110 cada 20 dies, amb la resistència a 110, i a partir de <paramref name="day"/> tanca a 120.</summary>
    private static List<Bar> Range(int day, double volume, int count = 700) => [.. Enumerable.Range(0, count).Select(i =>
    {
        var close = i >= day ? 120 + (i - day) * 0.01 : 110 - Math.Abs(i % 20 - 10);
        return new Bar(Start.AddDays(i), close, close, Volume: i == day ? volume : 1000);
    })];

    [Fact]
    public void Break_with_volume_is_bought_the_next_day_and_sold_after_the_fixed_time()
    {
        var bars = Range(405, 2000);
        var b = Assert.Single(Breakouts.Find(bars));
        Assert.Equal((405, 110d, 2d), (b.Index, b.Level, b.VolumeRatio));
        var study = Breakouts.Study("X", bars);
        var t = Assert.Single(study.High);
        Assert.Empty(study.Normal);
        Assert.Equal((Start.AddDays(406), Start.AddDays(469)), (t.Entered, t.Exited));
        Assert.Equal(bars[469].Adjusted / bars[406].Adjusted * 0.999 * 0.999 - 1, t.Return, 12);
        Assert.Equal(t.Return - study.AnyDay.Average, t.Edge, 12);
    }

    [Fact]
    public void Break_without_volume_goes_to_the_other_group()
    {
        var study = Breakouts.Study("X", Range(405, 1400));
        Assert.Empty(study.High);
        Assert.Single(study.Normal);
        Assert.Equal(0, study.Strategy.Trades);
    }

    [Fact]
    public void Recent_break_has_no_result_yet()
    {
        Assert.Null(Assert.Single(Breakouts.Study("X", Range(680, 2000)).High).Exited);
        Assert.Empty(Breakouts.Study("X", Range(699, 2000)).High); // l'endemà encara no ha arribat
    }

    [Fact]
    public void Strategy_curve_is_the_product_of_the_listed_trades()
    {
        var bars = Noise(3, 2500);
        var study = Breakouts.Study("X", bars);
        Assert.InRange(study.High.Count, 5, 40);
        var product = study.High.Aggregate(1.0, (v, t) => v * (1 + t.Return));
        // Si l'última compra encara és oberta, la corba no n'ha pagat la venda.
        if (study.High[^1].Exited is null) product /= 0.999;
        Assert.Equal(product, study.Strategy.Curve[^1].Value, 9);
    }

    [Fact]
    public void Future_prices_never_change_past_breaks()
    {
        var a = Noise(5, 1500);
        var b = a.Select((x, i) => i < 1000 ? x : new Bar(x.Date, x.Close * 3, x.Adjusted * 3, Volume: x.Volume * 5)).ToList();
        var before = Breakouts.Find(a).Where(x => x.Index < 1000).ToList();
        Assert.NotEmpty(before);
        Assert.Equal(before, Breakouts.Find(b).Where(x => x.Index < 1000));
    }

    [Fact]
    public void Verdict_needs_enough_cases_and_a_clear_difference()
    {
        static IEnumerable<BreakoutTrade> Trades(int n, Func<int, double> edge, int daysApart = 60) => Enumerable.Range(0, n).Select(i =>
            new BreakoutTrade("X", new(0, Start, 1, 2), Start.AddDays(i * daysApart), Start, 0, edge(i)));
        Assert.Equal(BreakoutVerdict.TooFew, Breakouts.Judge(Trades(19, _ => 0.1)));
        Assert.Equal(BreakoutVerdict.TooFew, Breakouts.Judge(Trades(200, _ => 0.1, 1))); // moltes, però en pocs trimestres
        Assert.Equal(BreakoutVerdict.CouldBeLuck, Breakouts.Judge(Trades(40, i => i % 2 == 0 ? 0.2 : -0.18)));
        Assert.Equal(BreakoutVerdict.Better, Breakouts.Judge(Trades(40, i => i % 2 == 0 ? 0.06 : 0.04)));
        Assert.Equal(BreakoutVerdict.Worse, Breakouts.Judge(Trades(40, i => i % 2 == 0 ? -0.06 : -0.04)));
        Assert.Equal(BreakoutVerdict.TooFew, Breakouts.Judge(Trades(40, _ => 0.1).Select(t => t with { Exited = null })));
    }

    [Fact]
    public void Any_day_of_a_group_matches_the_edge_of_its_trades()
    {
        BreakoutStudy[] studies = [Breakouts.Study("A", Noise(3, 2500)), Breakouts.Study("B", Noise(5, 1500))];
        var closed = studies.SelectMany(s => s.High).Where(t => t.Exited is not null).ToList();
        Assert.Equal(closed.Average(t => t.Edge), closed.Average(t => t.Return) - Breakouts.AnyDay(studies)!.Average, 12);
    }

    private static List<Bar> Noise(int seed, int count)
    {
        var rnd = new Random(seed);
        double p = 100;
        return BacktestTests.Bars(count, _ => p *= 1 + (rnd.NextDouble() - 0.49) * 0.05).Select(b => b with { Volume = 500 + rnd.NextDouble() * 1500 }).ToList();
    }
}
