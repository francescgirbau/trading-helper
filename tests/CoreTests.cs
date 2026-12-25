using System.Net;
using TradingHelper.Core;
using Xunit;

namespace TradingHelper.Tests;

public class ParserTests
{
    private static readonly DateOnly Today = new(2026, 12, 22);
    private static IReadOnlyList<FoundIdea> Parse(string t) =>
        MessageParser.Parse(t, Today, Today, Universe.KnownSymbols);

    [Fact]
    public void Reads_author_date_and_symbol()
    {
        var r = Parse("Marc — 10/11/2026 15:41\nCompro $NVDA avui\nPau — Ayer a las 9:05\nPosaria un short a $tsla\nAnna — 08:12\nSAN.MC barata");
        Assert.Equal(3, r.Count);
        Assert.Equal(("NVDA", "Marc", new DateOnly(2026, 11, 10), Direction.Bullish), (r[0].Symbol, r[0].Author, r[0].Date, r[0].Direction));
        Assert.Equal(("TSLA", "Pau", new DateOnly(2026, 12, 21), Direction.Bearish), (r[1].Symbol, r[1].Author, r[1].Date, r[1].Direction));
        Assert.Equal(("SAN.MC", "Anna", Today), (r[2].Symbol, r[2].Author, r[2].Date));
    }

    [Fact] public void American_dates() => Assert.Equal(new DateOnly(2026, 11, 10), Parse("Marc — 11/10/2026 3:41 PM\n$NVDA")[0].Date);
    [Fact] public void Impossible_order_is_swapped() => Assert.Equal(new DateOnly(2026, 11, 20), Parse("Marc — 11/20/26, 3:41 PM\n$NVDA")[0].Date);
    [Theory]
    [InlineData("Domingo, 20 de septiembre de 2026 15:41")]
    [InlineData("diumenge, 20 de setembre del 2026 a les 15:41")]
    [InlineData("20 set. 2026 15:41")]
    [InlineData("Sunday, September 20, 2026 3:41 PM")]
    [InlineData("2026-09-20 15:41")]
    [InlineData("20/9/26, 15:41")]
    public void Dates_in_other_formats(string when) => Assert.Equal(new DateOnly(2026, 9, 20), Parse($"Marc — {when}\n$NVDA")[0].Date);

    [Fact]
    public void Date_order_comes_from_the_text()
    {
        Assert.Equal(new DateOnly(2026, 6, 5), Parse("A — 05/06/2026 15:41\n$NVDA\nB — 24/08/2026 15:41\n$AMD")[0].Date);
        Assert.Equal(new DateOnly(2026, 11, 5), Parse("A — 05/11/2026 15:41\n$NVDA")[0].Date);
        Assert.Equal(new DateOnly(2026, 5, 6), Parse("A — 05/06/2026 3:41 PM\n$NVDA")[0].Date);
        Assert.Equal(new DateOnly(2026, 11, 12), Parse("A — 11/12/2026 15:41\n$NVDA\nB — 11/13/2026 15:41\n$AMD")[0].Date);
    }

    [Fact] public void Dollar_amounts_and_unknown_words_are_ignored() => Assert.Empty(Parse("HOLA, val $150 i puja, WOW"));

    [Fact]
    public void Bare_known_word_is_uncertain()
    {
        var f = Assert.Single(Parse("Crec que AMD pot pujar"));
        Assert.Equal("AMD", f.Symbol);
        Assert.False(f.Certain);
    }

    [Theory, InlineData("$BRK.B", "BRK-B"), InlineData("miro $AAPL.", "AAPL"), InlineData("($MSFT)", "MSFT"), InlineData("$SAN.MC", "SAN.MC")]
    public void Symbol_forms(string text, string expected) => Assert.Equal(expected, Assert.Single(Parse(text)).Symbol);

    [Fact] public void Dash_in_a_sentence_is_not_a_header() => Assert.Equal("", Parse("Mireu això — $AAPL obre a bon preu")[0].Author);
}

public class BacktestTests
{
    internal static List<Bar> Bars(int n, Func<int, double> price, DateOnly? start = null)
    {
        var d = start ?? new DateOnly(2020, 1, 1);
        return Enumerable.Range(0, n).Select(i => new Bar(d.AddDays(i), price(i), price(i))).ToList();
    }

    [Fact]
    public void Buy_and_hold_equals_price_change_less_one_cost()
    {
        var bars = Bars(800, i => 100 + i);
        var r = Backtester.Run(bars, Backtester.Strategies[0]);
        Assert.Equal(bars[^1].Adjusted / bars[Backtester.Warmup].Adjusted * 0.999, r.Curve[^1].Value, 9);
        Assert.Equal(1, r.Trades);
        Assert.Equal(1, r.TimeInvested);
    }

    [Fact]
    public void Signal_is_acted_on_one_session_later()
    {
        // Senyal només al tancament de 400: es compra al tancament de 401 i es ven al de 402.
        var bars = Bars(800, i => i <= 400 ? 100 : i == 401 ? 200 : i == 402 ? 220 : 500);
        var s = new Strategy("", "", b => Enumerable.Range(0, b.Count).Select(i => i == 400).ToArray());
        var r = Backtester.Run(bars, s);
        Assert.Equal(1.1 * 0.999 * 0.999, r.Curve[^1].Value, 9);
        Assert.Equal(2, r.Trades);
    }

    [Fact]
    public void Changing_the_future_never_changes_the_past()
    {
        var rnd = new Random(7);
        double p = 100;
        var a = Bars(1200, _ => p *= 1 + (rnd.NextDouble() - 0.49) * 0.05);
        var b = a.Select((x, i) => i < 900 ? x : new Bar(x.Date, x.Close * 3, x.Adjusted * 3)).ToList();
        foreach (var s in Backtester.Strategies)
        {
            var ca = Backtester.Run(a, s).Curve; var cb = Backtester.Run(b, s).Curve;
            for (var i = 0; i < 900 - Backtester.Warmup; i++) Assert.Equal(ca[i].Value, cb[i].Value, 12);
        }
    }

    [Fact] public void Drawdown() => Assert.Equal(-0.5, Indicators.MaxDrawdown([100, 200, 100, 150]), 12);
    [Fact] public void Annualized_doubles_in_two_years() => Assert.Equal(Math.Sqrt(2) - 1, Indicators.Annualized(1, new(2020, 1, 1), new(2022, 1, 1)), 3);
    [Fact] public void Dip_buyer_waits_for_the_fall_and_sells_at_recovery()
    {
        var bars = Bars(700, i => i < 400 ? 100 : i < 500 ? 75 : 110);
        var r = Backtester.Run(bars, Backtester.Strategies[4]);
        Assert.Equal(2, r.Trades);
        Assert.Equal(110 / 75.0 * 0.999 * 0.999, r.Curve[^1].Value, 9);
    }
}

public class TrackerTests
{
    private static readonly DateOnly D = new(2020, 1, 1);
    private static Idea Idea(Direction d = Direction.Bullish, int day = 9, string who = "A", string s = "X") => new() { Symbol = s, Author = who, Date = D.AddDays(day), Direction = d };

    [Fact]
    public void Entry_is_the_close_after_the_message()
    {
        // El dia del missatge (9) ja havia pujat a 200; s'entra el dia 10 a 200, no a 100.
        var stock = BacktestTests.Bars(50, i => i < 9 ? 100 : i < 49 ? 200 : 260);
        var index = BacktestTests.Bars(50, i => i < 49 ? 100 : 110);
        var o = IdeaTracker.Evaluate(Idea(), stock, index)!;
        Assert.Equal(D.AddDays(10), o.Entry);
        Assert.Equal(0.3, o.Stock, 9); Assert.Equal(0.1, o.Index, 9); Assert.Equal(0.2, o.Edge, 9);
        Assert.Equal(0, o.EdgeAfterMonth!.Value, 9);
        Assert.Null(o.EdgeAfterQuarter);
        Assert.Equal(-0.2, IdeaTracker.Evaluate(Idea(Direction.Bearish), stock, index)!.Edge, 9);
    }

    [Fact]
    public void Too_recent_or_missing_history_gives_nothing()
    {
        var bars = BacktestTests.Bars(11, _ => 100);
        Assert.Null(IdeaTracker.Evaluate(Idea(), bars, bars));
        Assert.Null(IdeaTracker.Evaluate(Idea(day: -400), bars, bars));
    }

    [Fact]
    public void Repeating_an_idea_counts_once()
    {
        IdeaOutcome O(int day, double edge, string s = "X") => new(Idea(day: day, s: s), D, 0, 0, edge, null, null, 5);
        var a = Assert.Single(IdeaTracker.ByAuthor([O(0, .1), O(5, .3), O(29, .3), O(31, -.2), O(3, .4, "Y")]));
        Assert.Equal((3, 2), (a.Ideas, a.Beat));
        Assert.Equal(0.1, a.MedianEdge, 12);
    }
}

public class YahooTests
{
    internal const string Prices = """
    {"chart":{"result":[{"meta":{"currency":"USD","symbol":"AAPL","gmtoffset":-18000,"longName":"Apple Inc."},
    "timestamp":[1767364200,1767623400,1767709800,1767733200],"indicators":{"quote":[{"open":[98.0,null,112.0,112.0],"close":[100.0,null,110.0,111.0],"volume":[1500,null,1000,2000]}],"adjclose":[{"adjclose":[99.0,null,109.0,110.0]}]}}],"error":null}}
    """;

    [Fact]
    public void Parses_prices_skipping_gaps_and_repeated_day()
    {
        var p = YahooData.ParsePrices("AAPL", Prices);
        Assert.Equal("Apple Inc.", p.Name);
        Assert.Equal([new Bar(new(2026, 1, 2), 100, 99, 100, 98, 98, 1500), new Bar(new(2026, 1, 6), 111, 110, 112, 111, 112, 2000)], p.Bars);
    }

    [Fact]
    public void Parses_fundamentals()
    {
        var f = YahooData.ParseFundamentals("X", """
        {"timeseries":{"result":[
          {"meta":{"type":["annualTotalRevenue"]}},
          {"meta":{"type":["EQ2CG_12M"]},"timestamp":[1,2],"EQ2CG_12M":[null,{"asOfDate":"2024-12-31","currencyCode":"EUR","restatedValue":{"raw":100}},{"asOfDate":"2025-12-31","currencyCode":"EUR","restatedValue":{"raw":1.2E2}}]},
          {"meta":{"type":["annualNetIncome"]},"timestamp":[2],"annualNetIncome":[{"asOfDate":"2025-12-31","currencyCode":"EUR","reportedValue":{"raw":12}}]},
          {"meta":{"type":["annualEBITDA"]}},
          {"meta":{"type":["EQ4P8_TTM"]},"timestamp":[2],"EQ4P8_TTM":[{"asOfDate":"2026-09-30","currencyCode":"GBP","restatedValue":{"raw":2}},{"asOfDate":"2026-06-30","currencyCode":"GBP","restatedValue":{"raw":1}}]}],"error":null}}
        """);
        Assert.Equal("EUR", f.Currency); Assert.Equal(2, f.EarningsPerShare); Assert.Equal(2, f.Years.Count);
        Assert.Equal((120d, 12d), (f.Years[1].Revenue, f.Years[1].NetIncome));
        PriceHistory At(double price, string currency) => new("X", "X", currency, [new Bar(new(2026, 12, 1), price, price)]);
        Assert.Equal(15, f.PriceToEarnings(At(30, "GBP")));
        Assert.Equal(15, f.PriceToEarnings(At(3000, "GBp")));
        Assert.Null(f.PriceToEarnings(At(30, "USD")));
    }

    private sealed class Handler(Func<HttpResponseMessage> reply) : HttpMessageHandler
    {
        public int Calls;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct) { Calls++; return Task.FromResult(reply()); }
    }

    /// <summary>Un Yahoo fals: serveix els dies que se li donen i apunta què se li ha demanat.</summary>
    private sealed class FakeYahoo : HttpMessageHandler
    {
        public List<Bar> Bars = [];
        public List<string> Ranges { get; } = [];
        public bool Offline;
        // Sessió de dimecres 23/12/2026 a Nova York, de 14:30 a 21:00 UTC.
        public DateTimeOffset Open = new(2026, 12, 23, 14, 30, 0, TimeSpan.Zero);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct)
        {
            if (Offline) throw new HttpRequestException("sense xarxa");
            var range = r.RequestUri!.Query.Contains("range=1mo") ? "1mo" : "10y";
            Ranges.Add(range);
            var bars = range == "1mo" ? Bars.TakeLast(20).ToList() : Bars;
            string Column(Func<Bar, double> f) => "[" + string.Join(',', bars.Select(b => f(b).ToString("R", System.Globalization.CultureInfo.InvariantCulture))) + "]";
            var start = Open.ToUnixTimeSeconds();
            var end = Open.AddHours(6.5).ToUnixTimeSeconds();
            var stamps = Column(b => new DateTimeOffset(b.Date.ToDateTime(new(14, 30)), TimeSpan.Zero).ToUnixTimeSeconds());
            var json = $$"""
            {"chart":{"result":[{"meta":{"currency":"USD","gmtoffset":-18000,"longName":"X","currentTradingPeriod":{"regular":{"start":{{start}},"end":{{end}},"gmtoffset":-18000} } },
            "timestamp":{{stamps}},
            "indicators":{"quote":[{"open":{{Column(b => b.Open)}},"high":{{Column(b => b.High)}},"low":{{Column(b => b.Low)}},"close":{{Column(b => b.Close)}},"volume":{{Column(b => b.Volume)}} }],"adjclose":[{"adjclose":{{Column(b => b.Adjusted)}} }]} }],"error":null} }
            """;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json) });
        }
    }

    private sealed class Clock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now = now;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private static Bar Day(int daysAgo, double close, double adjusted) =>
        new(new DateOnly(2026, 12, 23).AddDays(-daysAgo), close, adjusted, close + 2, close - 2, close - 1, 1000 + daysAgo);

    private static (FakeYahoo, Clock, YahooData) Fake(int hour)
    {
        var web = new FakeYahoo { Bars = Enumerable.Range(0, 100).Select(i => Day(99 - i, 100 + i, 90 + i)).ToList() };
        var clock = new Clock(new(2026, 12, 23, hour, 0, 0, TimeSpan.Zero));
        return (web, clock, new(new HttpClient(web), Directory.CreateTempSubdirectory().FullName, clock));
    }

    [Fact]
    public async Task Closed_app_warns_once_and_only_after_the_close()
    {
        var (web, clock, yahoo) = Fake(hour: 16); // amb la borsa oberta; l'últim preu és 199
        var folder = Directory.CreateTempSubdirectory().FullName;
        var store = new IdeaStore(Path.Combine(folder, "idees.json"));
        var sync = new SyncClient(new HttpClient(), store, new(Path.Combine(folder, "investing.json")), Path.Combine(folder, "codi.txt"));
        var seen = new SeenAlerts(Path.Combine(folder, "avisos.json"));
        var idea = new Idea { Symbol = "SHOP", Date = new(2026, 12, 20), Direction = Direction.Watch, Entry = 198.5 };
        store.Save([idea, new() { Symbol = "AVGO", Date = idea.Date, Direction = Direction.Bullish, Entry = 100 }]);
        Task<IReadOnlyList<LevelAlert>> Check() => new LevelWatcher(yahoo, store, sync, seen).CheckAsync();

        Assert.Empty(await Check());
        clock.Now = new(2026, 12, 23, 21, 10, 0, TimeSpan.Zero); // acaba de tancar i Yahoo encara pot ajustar el preu
        Assert.Empty(await Check());
        clock.Now = new(2026, 12, 23, 22, 15, 0, TimeSpan.Zero);
        var alert = Assert.Single(await Check());
        Assert.Equal("SHOP ha passat 198,50", alert.Title);
        Assert.Equal("Va tancar per sobre del nivell el 23/12/2026. Últim tancament: 199,00 (+0,3 % respecte del nivell).", alert.Text);

        seen.Add(alert);
        Assert.Empty(await Check());
        idea.Entry = 198.25; // un altre nivell és un altre avís
        store.Save([idea]);
        Assert.Single(await Check());

        idea.StoppedOn = new(2026, 12, 23); // si ja no la segueix, no avisa
        store.Save([idea]);
        Assert.Empty(await Check());
        idea.StoppedOn = null;
        store.Save([idea]);

        web.Offline = true; // sense connexió no falla
        clock.Now = clock.Now.AddDays(2);
        Assert.Single(await Check());
    }

    [Fact]
    public void Momentum_is_lost_after_a_real_fall_but_not_after_one_bad_day()
    {
        // Puja 150 sessions, té un sol dia dolent a la 120, i després cau.
        var bars = BacktestTests.Bars(200, i => i == 120 ? 140 : i <= 150 ? 100 + i : 250 - (i - 150) * 2.0);
        Idea Of(Direction d, int day) => new() { Direction = d, Date = bars[day].Date };
        Momentum At(Idea idea, int last) => Momentum.For(idea, [.. bars.Take(last + 1)])!;

        var bullish = Of(Direction.Bullish, 100);
        Assert.Null(At(bullish, 120).LostOn);
        Assert.Null(At(bullish, 150).LostOn);
        var lost = At(bullish, 199);
        Assert.InRange(lost.LostOn!.Value, bars[155].Date, bars[185].Date);
        Assert.True(lost.LostSince(bullish));
        Assert.False(lost.LostSince(Of(Direction.Bullish, 195))); // quan va sortir la idea ja no en tenia
        Assert.True(At(Of(Direction.Watch, 100), 199).LostSince(bullish));

        // Per a una idea baixista és al revés: ara és quan té força.
        Assert.NotNull(At(Of(Direction.Bearish, 100), 150).LostOn);
        Assert.Null(At(Of(Direction.Bearish, 100), 199).LostOn);
        Assert.Null(Momentum.For(bullish, [.. bars.Take(40)]));
    }

    [Fact]
    public void Watch_idea_waits_for_a_close_beyond_the_level()
    {
        var day = new DateOnly(2026, 12, 23);
        Bar B(int i, double high, double close, double volume) => new(day.AddDays(i), close, close, high, close - 1, close, volume);
        var before = Enumerable.Range(-60, 60).Select(i => B(i, 171, 170, 100)).ToList();
        PlanResult Follow(double? level, params Bar[] after) => Side(false, level, after);
        PlanResult Side(bool below, double? level, params Bar[] after) =>
            TradePlan.Follow(new Idea { Symbol = "X", Date = day, Direction = Direction.Watch, Entry = level, WatchBelow = below }, [.. before, .. after]);

        Assert.Equal(PlanState.NeedsLevel, Follow(null, B(0, 180, 178, 100)).State);
        Assert.Equal(PlanState.Watching, Follow(175).State);
        Assert.Equal(PlanState.Watching, Follow(175, B(0, 179, 174, 100)).State); // l'ha tocat, però no hi ha tancat
        Assert.Equal(new LevelCross(day, true, 2, true, true), Follow(175, B(0, 179, 178, 200)).Cross);
        Assert.Equal(new LevelCross(day.AddDays(1), true, 3, false, false), Follow(175, B(0, 174, 173, 100), B(1, 179, 178, 300), B(2, 176, 172, 100)).Cross);
        Assert.Equal(new LevelCross(day, false, 1, true, true), Side(true, 165, B(0, 170, 160, 100)).Cross);
        Assert.Equal(PlanState.Watching, Side(true, 165, B(0, 179, 178, 100)).State);
        // SHOP, 23/12/2026: ja havia passat el nivell el dia abans de la idea.
        before[^1] = B(-1, 177, 176, 200);
        Assert.Equal(new LevelCross(day.AddDays(-1), true, 2, true, false), Follow(175, B(0, 179, 178, 100), B(1, 184, 180, 100)).Cross);
        Assert.Equal(new LevelCross(day.AddDays(-1), true, 2, true, true), Follow(175).Cross);
        Assert.Equal(new LevelCross(day.AddDays(1), true, null, true, true), Follow(175, B(0, 174, 173, 100), B(1, 184, 180, 0)).Cross);
        // Un cop molt anterior a la idea no compta.
        (before[^1], before[20]) = (B(-1, 171, 170, 100), B(-40, 181, 180, 100));
        Assert.Equal(PlanState.Watching, Follow(175, B(0, 171, 170, 100)).State);
        Assert.Null(IdeaTracker.Evaluate(new Idea { Symbol = "X", Date = day.AddDays(-10), Direction = Direction.Watch, Entry = 165 }, before, before));
    }

    [Fact]
    public void Joins_days_into_weeks()
    {
        // Divendres 18/12/2026, i de dilluns a dimecres de la setmana següent.
        Bar B(int d, double open, double high, double low, double close) => new(new(2026, 12, d), close, close / 2, high, low, open, 100);
        List<Bar> days = [B(18, 10, 12, 9, 11), B(21, 11, 13, 10, 12), B(22, 12, 20, 11, 14), B(23, 14, 15, 8, 9)];
        Assert.Equal([B(18, 10, 12, 9, 11), new Bar(new(2026, 12, 23), 9, 4.5, 20, 8, 11, 300)], WeeklyBars.From(days));
        Assert.Equal([0, 3], WeeklyBars.LastDays(days));
    }

    [Fact]
    public void Compares_the_last_day_with_the_usual_move()
    {
        var day = new DateOnly(2026, 12, 24);
        // 60 dies que pugen i baixen un 1 %, i un últim dia que canvia el que es digui.
        List<Bar> With(double change, double volume, double dividend = 0)
        {
            var bars = new List<Bar>();
            double p = 100;
            for (var i = 60; i > 0; i--) bars.Add(new(day.AddDays(-i), p *= i % 2 == 0 ? 1.01 : 0.99, p, Volume: 100));
            bars.Add(new(day, p * (1 + change - dividend), p * (1 + change), Volume: volume));
            return bars;
        }
        var m = DayMove.Last(With(-0.04, 250))!;
        Assert.Equal((-0.04, 0.01, 2.5), (Math.Round(m.Change, 9), Math.Round(m.Usual, 9), m.VolumeRatio));
        Assert.True(m.IsUnusual);
        Assert.False(DayMove.Last(With(0.02, 100))!.IsUnusual);
        Assert.False(DayMove.Last(With(0, 100, dividend: 0.05))!.IsUnusual);
        Assert.Null(DayMove.Last(With(0.02, 100).TakeLast(DayMove.Sessions + 1).ToList()));
        Assert.Null(DayMove.Last(Enumerable.Range(0, 30).Select(i => new Bar(day.AddDays(i), 50, 50)).ToList()));

        Assert.Contains("-4,0 %, 4,0 vegades", TradingHelper.App.ViewModels.MoveTexts.Alert("X", With(-0.04, 250), day.AddDays(3)));
        Assert.Null(TradingHelper.App.ViewModels.MoveTexts.Alert("X", With(-0.04, 250), day.AddDays(5)));
        Assert.Null(TradingHelper.App.ViewModels.MoveTexts.Alert("X", With(0.02, 250), day));
    }

    [Theory]
    [InlineData("$SHOP ¡Interesante punto a vigilar de entrada, pero falta ruptura al alza del nivel para confirmacíon!", Direction.Watch)]
    [InlineData("$SHOP on my watchlist", Direction.Watch)]
    [InlineData("Compro $SHOP, cal vigilar el volum", Direction.Bullish)]
    [InlineData("$SHOP short, a vigilar", Direction.Bearish)]
    public void Recognizes_watch_ideas(string text, Direction expected) =>
        Assert.Equal(expected, MessageParser.Parse(text, new(2026, 12, 23), new(2026, 12, 23), new HashSet<string>()).Single().Direction);

    [Fact]
    public async Task Asks_only_for_recent_days_and_keeps_the_rest()
    {
        var (web, clock, yahoo) = Fake(hour: 16);
        await yahoo.GetPricesAsync("X");
        clock.Now = clock.Now.AddMinutes(59);
        await yahoo.GetPricesAsync("X");
        Assert.Equal(["10y"], web.Ranges);

        // La sessió segueix: canvia l'últim dia i, l'endemà, n'hi ha un de nou.
        web.Bars[^1] = Day(0, 210, 200);
        web.Bars.Add(Day(-1, 211, 201));
        clock.Now = clock.Now.AddHours(24);
        var p = await yahoo.GetPricesAsync("X");
        Assert.Equal(["10y", "1mo"], web.Ranges);
        Assert.Equal(web.Bars, p.Bars);
        Assert.Null(p.SavedAt);
    }

    [Fact]
    public async Task Downloads_everything_again_after_a_dividend_or_a_long_gap()
    {
        var (web, clock, yahoo) = Fake(hour: 16);
        await yahoo.GetPricesAsync("X");
        web.Bars = web.Bars.Select(b => b with { Adjusted = b.Adjusted * 0.9995 }).ToList();
        clock.Now = clock.Now.AddHours(2);
        Assert.Equal(web.Bars, (await yahoo.GetPricesAsync("X")).Bars);
        Assert.Equal(["10y", "1mo", "10y"], web.Ranges);

        web.Bars.AddRange(Enumerable.Range(1, 25).Select(i => Day(-i, 300, 300)));
        clock.Now = clock.Now.AddDays(25);
        Assert.Equal(web.Bars, (await yahoo.GetPricesAsync("X")).Bars);
        Assert.Equal(["10y", "1mo", "10y", "1mo", "10y"], web.Ranges);

        clock.Now = clock.Now.AddDays(31);
        await yahoo.GetPricesAsync("X");
        Assert.Equal("10y", web.Ranges[^1]);
        Assert.Equal(6, web.Ranges.Count);
    }

    [Fact]
    public async Task Without_connection_uses_saved_prices_and_says_so()
    {
        var (web, clock, yahoo) = Fake(hour: 16);
        web.Offline = true;
        await Assert.ThrowsAsync<DataException>(() => yahoo.GetPricesAsync("X"));
        web.Offline = false;
        await yahoo.GetPricesAsync("X");
        var saved = clock.Now;
        web.Offline = true;
        clock.Now = clock.Now.AddDays(2);
        var p = await yahoo.GetPricesAsync("X");
        Assert.Equal(web.Bars, p.Bars);
        Assert.Equal(saved, p.SavedAt);
        Assert.Contains("23 des. 2026", Format.SavedNotice(null, p.SavedAt));
        Assert.Equal("", Format.SavedNotice(null, null));
    }

    [Fact]
    public async Task Many_requests_at_once_download_only_once()
    {
        var (web, _, yahoo) = Fake(hour: 16);
        await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => yahoo.GetPricesAsync("X")));
        Assert.Single(web.Ranges);
    }

    [Theory]
    [InlineData("2026-12-23T16:00Z", "2026-12-23T17:00Z")] // oberta: al cap d'una hora
    [InlineData("2026-12-23T21:10Z", "2026-12-23T22:10Z")] // acaba de tancar: el tancament encara pot canviar
    [InlineData("2026-12-23T22:00Z", "2026-12-24T14:30Z")] // tancada: fins que torni a obrir
    [InlineData("2026-12-23T08:00Z", "2026-12-23T14:30Z")] // encara no ha obert
    [InlineData("2026-12-23T14:00Z", "2026-12-23T15:00Z")]
    [InlineData("2026-12-25T22:00Z", "2026-12-28T14:30Z")] // divendres: fins dilluns
    public void Does_not_ask_again_while_the_market_is_closed(string fetched, string until)
    {
        var now = DateTimeOffset.Parse(fetched, System.Globalization.CultureInfo.InvariantCulture);
        var open = new DateTimeOffset(2026, 12, now.Day, 14, 30, 0, TimeSpan.Zero);
        Assert.Equal(DateTimeOffset.Parse(until, System.Globalization.CultureInfo.InvariantCulture), new Session(open, open.AddHours(6.5), TimeSpan.FromHours(-5)).FreshUntil(now));
    }

    [Fact]
    public async Task Uses_cache_and_explains_unknown_symbols()
    {
        var dir = Directory.CreateTempSubdirectory().FullName;
        var h = new Handler(() => new(HttpStatusCode.OK) { Content = new StringContent(Prices) });
        var y = new YahooData(new HttpClient(h), dir);
        await y.GetPricesAsync("AAPL"); await y.GetPricesAsync("AAPL");
        Assert.Equal(1, h.Calls);
        var missing = new YahooData(new HttpClient(new Handler(() => new(HttpStatusCode.NotFound))), dir);
        Assert.Contains("ZZZZ", (await Assert.ThrowsAsync<DataException>(() => missing.GetPricesAsync("ZZZZ"))).Message);
    }
}

public class AnalyzerTests
{
    private static YearFigures Y(int year, double rev, double ni, double fcf, double ebitda, double debt, double cash, double eq, double sh) =>
        new(new DateOnly(year, 12, 31)) { Revenue = rev, NetIncome = ni, FreeCashFlow = fcf, Ebitda = ebitda, TotalDebt = debt, Cash = cash, Equity = eq, DilutedShares = sh };
    private static PriceHistory P(Func<int, double> f) => new("X", "X", "USD", BacktestTests.Bars(600, f));

    [Fact]
    public void Healthy_company_passes_everything()
    {
        var f = new Fundamentals("X", "USD", [Y(2023, 100, 15, 10, 25, 20, 10, 60, 100), Y(2025, 121, 20, 12, 30, 20, 10, 80, 98)], 40, "USD");
        var r = CompanyAnalyzer.Analyze(P(i => 100 + i), f, false);
        Assert.All(r.Checks, c => Assert.Equal(CheckResult.Good, c.Result));
        Assert.Equal("+10,0 % l'any", r.Checks[0].Value);
    }

    [Fact]
    public void Troubled_company_fails()
    {
        var f = new Fundamentals("X", "USD", [Y(2023, 100, -5, -5, 2, 90, 1, 30, 100), Y(2025, 80, -20, -10, -4, 120, 1, 10, 140)], -3, "USD");
        var r = CompanyAnalyzer.Analyze(P(i => 1000 - i * 1.5), f, false);
        Assert.Equal(9, r.Bad);
    }

    [Fact]
    public void Banks_and_missing_data_are_not_graded()
    {
        var r = CompanyAnalyzer.Analyze(P(_ => 100), null, true);
        Assert.Equal(7, r.Checks.Count(c => c.Result == CheckResult.Unknown));
    }

    [Fact] public void Lists_load() { Assert.Equal(503, Universe.SP500.Count); Assert.Equal(34, Universe.Ibex.Count); Assert.All(Universe.SP500, c => Assert.NotEmpty(c.Sector)); }
}

public class PlanTests
{
    private static readonly DateOnly D = new(2026, 1, 5);
    private static Idea Plan(double entry, double? stop = null, double? target = null, Direction d = Direction.Bullish) =>
        new() { Symbol = "X", Date = D, Entry = entry, Stop = stop, Target = target, Direction = d };
    // (mínim, màxim, tancament) de cada dia; el primer és el del missatge.
    private static List<Bar> Days(params (double Low, double High, double Close)[] days) =>
        days.Select((x, i) => new Bar(D.AddDays(i), x.Close, x.Close, x.High, x.Low)).ToList();

    [Fact] public void Message_day_does_not_count() => Assert.Equal(PlanState.Waiting, TradePlan.Follow(Plan(90), Days((80, 110, 100), (95, 105, 100))).State);

    [Fact]
    public void Pullback_then_target()
    {
        var r = TradePlan.Follow(Plan(90, 85, 100), Days((99, 101, 100), (89, 101, 92), (91, 99, 98), (97, 103, 102)));
        Assert.Equal((PlanState.TargetHit, D.AddDays(1), D.AddDays(3)), (r.State, r.Entered!.Value, r.Exited!.Value));
        Assert.Equal(100 / 90.0 - 1, r.Return!.Value, 12);
    }

    [Fact] public void Same_day_stop_and_target_counts_as_stop() =>
        Assert.Equal(PlanState.StopHit, TradePlan.Follow(Plan(90, 85, 100), Days((99, 101, 100), (89, 95, 92), (84, 101, 95))).State);

    [Fact] public void Jumping_over_the_price_enters() =>
        Assert.Equal(PlanState.Open, TradePlan.Follow(Plan(105), Days((99, 101, 100), (108, 112, 110))).State);

    [Fact]
    public void Bearish_plan_is_mirrored()
    {
        var r = TradePlan.Follow(Plan(100, 105, 80, Direction.Bearish), Days((94, 96, 95), (95, 101, 99), (79, 95, 82)));
        Assert.Equal(PlanState.TargetHit, r.State);
        Assert.Equal(0.2, r.Return!.Value, 12);
    }

    [Fact]
    public void Real_messages_wait_for_a_price()
    {
        Assert.True(TradePlan.LooksConditional("$AVGO ¡Buena predisposición a reanudar la tendencia alcista! Cualquier acercamiento a la EMAS 10/21 semanal daría una posibilidad de entrada con STOP ajustado."));
        Assert.True(TradePlan.LooksConditional("$RBLX ¡Vigilad este valor en retroceso a las EMAS dibujadas para poder entrar con stop indicado!"));
        Assert.False(TradePlan.LooksConditional("Compro $NVDA, crec que pujarà"));
    }

    [Fact]
    public void Outcome_uses_the_plan_and_ignores_ideas_still_waiting()
    {
        var index = Days((100, 100, 100), (100, 100, 100), (100, 100, 100), (110, 110, 110));
        var o = IdeaTracker.Evaluate(Plan(90, 85, 100), Days((99, 101, 100), (89, 101, 92), (91, 99, 98), (97, 103, 102)), index)!;
        Assert.Equal(100 / 90.0 - 1 - 0.1, o.Edge, 12);
        Assert.Null(IdeaTracker.Evaluate(Plan(50), index, index));
    }

    [Fact]
    public void Plans_must_make_sense()
    {
        Assert.Null(TradePlan.Validate(Direction.Bullish, 90, 85, 100));
        Assert.NotNull(TradePlan.Validate(Direction.Bullish, 90, 95, null));
        Assert.NotNull(TradePlan.Validate(Direction.Bearish, 90, 85, null));
        Assert.NotNull(TradePlan.Validate(Direction.Bullish, null, 85, null));
        Assert.Equal(2, TradePlan.RewardToRisk(Plan(90, 85, 100)));
    }

    [Fact]
    public void Weekly_ema_of_a_flat_price_is_the_price_and_uses_weekly_closes()
    {
        var flat = Enumerable.Range(0, 400).Select(i => new Bar(D.AddDays(i), 50, 50)).ToList();
        Assert.Equal(50, TradePlan.WeeklyEma(flat, 10)!.Value, 12);
        // El dilluns 5/1/2026 comença setmana: només canvien els dies que no la tanquen.
        var noisy = flat.Select((b, i) => i % 7 == 6 || i == 399 ? b : new Bar(b.Date, 70, 70)).ToList();
        Assert.Equal(50, TradePlan.WeeklyEma(noisy, 10)!.Value, 12);
        Assert.Null(TradePlan.WeeklyEma(flat.Take(100).ToList(), 10));
    }
}

public class InvestingTests
{
    [Theory, InlineData("AVGO", "AVGO"), InlineData("SAN.MC", "Banco%20Santander"), InlineData("ASML.AS", "ASML")]
    public void Search_page(string symbol, string query) =>
        Assert.Equal("https://es.investing.com/search/?q=" + query, InvestingNotes.SearchPage(symbol).AbsoluteUri);

    [Fact]
    public void Notes_are_kept_and_can_be_removed()
    {
        var path = Path.Combine(Directory.CreateTempSubdirectory().FullName, "investing.json");
        var note = new InvestingNote(440, "Bona", new(2026, 12, 22));
        new InvestingNotes(path).Set("AVGO", note);
        Assert.Equal(note, new InvestingNotes(path).Find("AVGO")! with { Updated = 0 });
        Assert.Equal(0.1, note.Upside(400)!.Value, 12);
        new InvestingNotes(path).Set("AVGO", new(null, "", new(2026, 12, 23)));
        Assert.Null(new InvestingNotes(path).Find("AVGO"));
    }
}

public class StoreTests
{
    [Fact]
    public void Fields_from_a_newer_version_survive_saving()
    {
        var path = Path.Combine(Directory.CreateTempSubdirectory().FullName, "idees.json");
        File.WriteAllText(path, """[{"Id":"7f0c1a52-0000-4000-8000-000000000001","Symbol":"AVGO","Date":"2026-12-22","Entry":352,"Futur":{"a":1}}]""");
        var store = new IdeaStore(path);
        store.Save(store.Load());
        Assert.Equal(352, store.Load()[0].Entry);
        Assert.Contains("Futur", File.ReadAllText(path));
    }

    [Fact]
    public void Daily_averages_match_known_values()
    {
        double[] values = [1, 2, 3, 4, 5, 10];
        // Amb 3 valors el pes de l'últim és 1/2: 2, després 3, 4 i 7.
        Assert.Equal([null, null, 2, 3, 4, 7], Indicators.Ema(values, 3));
        Assert.All(Indicators.Ema(values, 7), v => Assert.Null(v));

        var bars = Enumerable.Range(0, 60).Select(i => new Bar(new DateOnly(2026, 1, 1).AddDays(i), 50, 40)).ToList();
        var daily = MovingAverage.Daily(bars);
        Assert.Equal(["EMA 21", "EMA 50", "EMA 200"], daily.Select(m => m.Name));
        Assert.Equal([50, 50, null], daily.Select(m => m.Last));
    }

    [Fact]
    public void Bollinger_bands_are_two_deviations_away()
    {
        // 19 dies a 100 i un a 120: mitjana 101, desviació √19.
        var bars = Enumerable.Range(0, 20).Select(i => new Bar(new DateOnly(2026, 1, 1).AddDays(i), i == 19 ? 120 : 100, 50)).ToList();
        var bands = BollingerBands.Daily(bars);
        Assert.Equal(20, bands.Upper.Count);
        Assert.All(bands.Upper.Take(19), v => Assert.Null(v));
        Assert.Equal(101 + 2 * Math.Sqrt(19), bands.Upper[19]!.Value, 9);
        Assert.Equal(101 - 2 * Math.Sqrt(19), bands.Lower[19]!.Value, 9);
        Assert.Equal([null, bands.Upper[19]], bands.At([3, 19]).Upper);
        Assert.Equal("Bandes de Bollinger: 92,28 i 109,72. El preu és per sobre de la banda de dalt.", TradingHelper.App.ViewModels.LevelTexts.Describe(bands, 120));
        Assert.Contains("al 50 % del camí", TradingHelper.App.ViewModels.LevelTexts.Describe(bands, 101));
        Assert.Contains("calen 20 sessions", TradingHelper.App.ViewModels.LevelTexts.Describe(BollingerBands.Daily([bars[0]]), 100));
    }

    [Fact]
    public void Support_and_resistance_are_where_the_price_turns()
    {
        // Va i ve entre 90 i 110 cada 20 sessions, i acaba a mig camí.
        var bars = Zigzag(130, i => 100 + 10 * Math.Sin(i * Math.PI / 10));
        var levels = PriceLevels.Find(bars);
        Assert.Equal([LevelKind.Support, LevelKind.Resistance], levels.Select(l => l.Kind));
        Assert.InRange(levels[0].Middle, 89.5, 90.5);
        Assert.InRange(levels[1].Middle, 109.5, 110.5);
        Assert.All(levels, l => Assert.InRange(l.Touches, 5, 7));

        // Quan el preu trenca la resistència, passa a ser un suport.
        var broken = PriceLevels.Find(Zigzag(140, i => i < 126 ? 100 + 10 * Math.Sin(i * Math.PI / 10) : 100 + (i - 120) * 2));
        Assert.Contains(broken, l => l.Kind == LevelKind.Support && Math.Abs(l.Middle - 110) < 0.5);
        Assert.DoesNotContain(broken, l => l.Kind == LevelKind.Resistance);
    }

    [Fact]
    public void A_steady_rise_has_no_levels()
    {
        Assert.Empty(PriceLevels.Find(Zigzag(200, i => 50 + i)));
        Assert.Empty(PriceLevels.Find([]));
        Assert.Empty(PriceLevels.Find(Zigzag(10, _ => 50)));
        Assert.Empty(PriceLevels.Find(Zigzag(200, _ => 50))); // un preu pla no gira
    }

    private static List<Bar> Zigzag(int count, Func<int, double> price) =>
        Enumerable.Range(0, count).Select(i => new Bar(new DateOnly(2026, 1, 1).AddDays(i), price(i), price(i))).ToList();
}
