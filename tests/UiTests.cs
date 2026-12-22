using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using TradingHelper.App.ViewModels;
using TradingHelper.App.Views;
using TradingHelper.Core;
using Xunit;

namespace TradingHelper.Tests;

/// <summary>Preus inventats però repetibles: les proves de pantalla no depenen d'internet.</summary>
internal sealed class FakeData : IMarketData
{
    public Task<PriceHistory> GetPricesAsync(string symbol, CancellationToken ct = default)
    {
        if (symbol == "ZZZZ") throw new DataException("No he trobat cap acció amb el símbol «ZZZZ».");
        var rnd = new Random(symbol.Sum(c => c * 31));
        double p = 100, drift = 0.0002 + rnd.NextDouble() * 0.0006;
        var bars = new List<Bar>();
        for (var d = DateOnly.FromDateTime(DateTime.Today).AddYears(-10); d <= DateOnly.FromDateTime(DateTime.Today); d = d.AddDays(1))
            if (d.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday))
                bars.Add(new(d, p *= 1 + drift + (rnd.NextDouble() - 0.5) * 0.035, p));
        return Task.FromResult(new PriceHistory(symbol, Universe.Find(symbol).Name, "USD", bars));
    }

    public Task<Fundamentals> GetFundamentalsAsync(string symbol, CancellationToken ct = default)
    {
        var r = new Random(symbol.Sum(c => c * 17));
        double g = r.NextDouble() * 0.2 - 0.03, m = r.NextDouble() * 0.3 - 0.03;
        var years = Enumerable.Range(0, 4).Select(i => new YearFigures(new DateOnly(2022 + i, 12, 31))
        {
            Revenue = 100 * Math.Pow(1 + g, i), NetIncome = 100 * m * Math.Pow(1 + g, i), FreeCashFlow = 100 * m, Ebitda = 30, TotalDebt = 60, Cash = 20, Equity = 90, DilutedShares = 100 - i,
        }).ToList();
        return Task.FromResult(new Fundamentals(symbol, "USD", years, m > 0 ? 5 + r.NextDouble() * 20 : -1, "USD"));
    }
}

public class UiTests
{
    [Fact]
    public async Task Whole_flow_on_screen()
    {
        var shots = Environment.GetEnvironmentVariable("SCREENSHOTS");
        using var session = HeadlessUnitTestSession.StartNew(typeof(TestApp));
        await session.Dispatch(async () =>
        {
            var file = Path.Combine(Directory.CreateTempSubdirectory().FullName, "idees.json");
            var main = new MainViewModel(new FakeData(), new IdeaStore(file), new InvestingNotes(Path.Combine(Path.GetDirectoryName(file)!, "investing.json")));
            var window = new MainWindow { DataContext = main };
            window.Show();
            Assert.Matches(@"^Trading Helper \d+\.\d+\.\d+$", window.Title);
            Shot("0-buit");
            main.SelectedTab = 1;
            Shot("6-empresa-buida");
            main.SelectedTab = 0;
            var t = DateTime.Today;
            string When(int days) => t.AddDays(-days).ToString("dd'/'MM'/'yyyy", null) + " 15:41";
            main.Ideas.Pasted = $"Marc — {When(200)}\nCompro $NVDA i $AMD, crec que pujaran\nPau — {When(120)}\nPosaria un short a $TSLA\nMarc — {When(60)}\nSAN.MC sembla barata\nAnna — {When(40)}\n$ZZZZ to the moon, i també KO";
            main.Ideas.SearchCommand.Execute(null);
            Assert.Equal(6, main.Ideas.Found.Count);
            Assert.Equal(DateOnly.FromDateTime(t.AddDays(-200)), main.Ideas.Found[0].ToIdea().Date);
            Shot("1-trobades");
            await main.Ideas.SaveCommand.ExecuteAsync(null);
            Assert.Equal(5, main.Ideas.Rows.Count); // KO era dubtosa i no estava marcada
            Assert.Equal(5, new IdeaStore(file).Load().Count);
            Shot("2-idees");

            // Una idea que espera preu, amb la seva gràfica i el pla
            main.Ideas.DefaultAuthor = "Pau";
            main.Ideas.Pasted = "$AVGO acercamiento a la EMAS 10/21 semanal daría una posibilidad de entrada con STOP ajustado.";
            main.Ideas.SearchCommand.Execute(null);
            await main.Ideas.SaveCommand.ExecuteAsync(null);
            main.Ideas.SelectedRow = main.Ideas.Rows.First(r => r.Symbol == "AVGO");
            Assert.Equal("Pau", main.Ideas.SelectedRow.Author);
            Assert.Equal("Falta l'entrada", main.Ideas.SelectedRow.PlanText);
            main.Ideas.Detail!.UseEmaCommand.Execute("21");
            Assert.True(IdeaDetailViewModel.TryRead(main.Ideas.Detail.Entry, out var entry));
            main.Ideas.Detail.Stop = "un";
            await main.Ideas.Detail.SaveCommand.ExecuteAsync(null);
            Assert.NotEmpty(main.Ideas.Detail.Error);
            main.Ideas.Detail.Stop = (entry!.Value * 0.95).ToString("0.00", Format.Catalan);
            main.Ideas.Detail.Target = (entry.Value * 1.2).ToString("0.00", Format.Catalan);
            await main.Ideas.Detail.SaveCommand.ExecuteAsync(null);
            await main.Ideas.Detail!.SetChart(window.CaptureRenderedFrame()!);
            Assert.NotNull(main.Ideas.Detail!.Chart);
            Assert.Equal("Esperant preu", main.Ideas.SelectedRow!.PlanText);
            var saved = new IdeaStore(file).Load().Single(i => i.Symbol == "AVGO");
            Assert.Equal(entry, saved.Entry);
            Assert.True(File.Exists(new IdeaStore(file).ChartPath(saved)));
            Shot("5-pla");
            main.Ideas.CloseDetailCommand.Execute(null);
            Assert.Null(main.Ideas.Detail);

            main.Ideas.SelectedRow = main.Ideas.Rows.First(r => r.Symbol == "NVDA");
            main.Ideas.OpenCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(1, main.SelectedTab);
            Assert.True(main.Company.HasResult);
            Assert.Equal(5, main.Company.Backtests.Count);
            var investing = main.Company.Investing!;
            investing.FairValue = "x";
            investing.SaveCommand.Execute(null);
            Assert.NotEmpty(investing.Error);
            investing.FairValue = "600";
            investing.Health = "Excel·lent";
            investing.SaveCommand.Execute(null);
            Assert.Contains("600,00", investing.Comparison);
            main.Ideas.SelectedRow = null;
            main.Ideas.SelectedRow = main.Ideas.Rows.First(r => r.Symbol == "NVDA");
            Assert.Equal(investing.Comparison, main.Ideas.Detail!.InvestingText);
            window.MouseMove(new Point(950, 340));
            Shot("3-empresa");
            main.Company.Symbol = "ZZZZ";
            await main.Company.AnalyzeCommand.ExecuteAsync(null);
            Assert.False(main.Company.HasResult);
            Assert.Contains("ZZZZ", main.Company.Message);

            main.SelectedTab = 2;
            await main.Discover.ScanCommand.ExecuteAsync(null);
            Assert.NotEmpty(main.Discover.Rows);
            Shot("4-descobrir");
            main.Discover.MaximumBad = 0;
            Assert.All(main.Discover.Rows, r => Assert.Equal(0, r.Result.Report.Bad));

            void Shot(string name)
            {
                Dispatcher.UIThread.RunJobs();
                var frame = window.CaptureRenderedFrame();
                Assert.NotNull(frame);
                if (shots is not null) { using var f = File.Create(Path.Combine(shots, name + ".png")); frame.Save(f, new PngBitmapEncoderOptions()); }
            }
        }, CancellationToken.None);
    }

    [Theory, InlineData("351,5", 351.5), InlineData("351.5", 351.5), InlineData("1.234,50", 1234.5), InlineData("1,234.50", 1234.5), InlineData("$78", 78)]
    public void Prices_are_read_with_comma_or_dot(string text, double expected)
    {
        Assert.True(IdeaDetailViewModel.TryRead(text, out var v));
        Assert.Equal(expected, v);
    }

    public static class TestApp
    {
        public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App.App>().UseSkia().WithInterFont()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
    }
}
