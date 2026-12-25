using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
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
        if (symbol == "USDEUR=X") return Task.FromResult(new PriceHistory(symbol, "USD/EUR", "EUR", [new(DateOnly.FromDateTime(DateTime.Today), 0.9, 0.9)]));
        var rnd = new Random(symbol.Sum(c => c * 31));
        var day = new Random(symbol.Length);
        double p = 100, drift = 0.0002 + rnd.NextDouble() * 0.0006;
        var bars = new List<Bar>();
        for (var d = DateOnly.FromDateTime(DateTime.Today).AddYears(-10); d <= DateOnly.FromDateTime(DateTime.Today); d = d.AddDays(1))
            if (d.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday))
            {
                var open = p * (1 + (day.NextDouble() - 0.5) * 0.01);
                p *= 1 + drift + (rnd.NextDouble() - 0.5) * 0.035;
                if (symbol == "PYPL" && d > DateOnly.FromDateTime(DateTime.Today).AddDays(-60)) p *= 0.99; // perd força
                bars.Add(new(d, p, p, Math.Max(open, p) * (1 + day.NextDouble() * 0.01), Math.Min(open, p) * (1 - day.NextDouble() * 0.01), open, 2e7 + day.NextDouble() * 5e7));
            }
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
            var main = CreateMain(Path.GetDirectoryName(file)!);
            var window = new MainWindow { DataContext = main };
            window.Show();
            Assert.Matches(@"^Trading Helper \d+\.\d+\.\d+$", window.Title);
            Assert.False(window.FindControl<Border>("UpdateBar")!.IsVisible);
            Assert.Equal(Tabs.Market, main.SelectedTab); // la primera pantalla en obrir el programa
            main.SelectedTab = Tabs.Ideas;
            Shot("0-buit");
            main.SelectedTab = Tabs.Company;
            Shot("6-empresa-buida");
            main.SelectedTab = Tabs.Ideas;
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

            // Una idea per vigilar: es posa el nivell, el preu el passa i surt l'avís; la gràfica es veu a l'empresa.
            main.Ideas.Pasted = $"Vulcano — {When(30)}\n$SHOP punto a vigilar, falta ruptura del nivel";
            main.Ideas.SearchCommand.Execute(null);
            await main.Ideas.SaveCommand.ExecuteAsync(null);
            main.Ideas.SelectedRow = main.Ideas.Rows.First(r => r.Symbol == "SHOP");
            Assert.Equal(("A vigilar", "Falta el nivell"), (main.Ideas.SelectedRow.Direction, main.Ideas.SelectedRow.PlanText));
            Assert.Equal("Nivell", main.Ideas.Detail!.EntryLabel);
            var bars = main.Ideas.SelectedRow.Bars!;
            var start = bars.Last(b => b.Date < main.Ideas.SelectedRow.Date).Close;
            main.Ideas.Detail.SideIndex = bars[^1].Close < start ? 1 : 0;
            main.Ideas.Detail.Entry = ((start + bars[^1].Close) / 2).ToString("0.00", Format.Catalan);
            await main.Ideas.Detail.SaveCommand.ExecuteAsync(null);
            Assert.Matches("SHOP (és|va)", main.Ideas.Alerts);
            await main.Ideas.Detail!.SetChart(window.CaptureRenderedFrame()!);
            Shot("7-vigilar");
            // Els avisos també es veuen a la pantalla d'inici, i clicar-los porta a les idees.
            main.SelectedTab = Tabs.Market;
            Dispatcher.UIThread.RunJobs();
            Click(window, window.GetVisualDescendants().OfType<TextBlock>().First(b => b.IsEffectivelyVisible && b.Text == main.Ideas.Alerts));
            Assert.Equal(Tabs.Ideas, main.SelectedTab);
            main.Ideas.OpenCommand.Execute(null);
            await main.Company.AnalyzeCommand.ExecutionTask!;
            Dispatcher.UIThread.RunJobs();
            Assert.NotNull(Assert.Single(main.Company.SharedIdeas).Chart);
            Assert.Single(main.Company.Candles!.Watched);
            Shot("8-empresa-vigilar");

            // Clicar la gràfica de l'autor l'amplia; la roda l'apropa i Esc la tanca.
            Click(window, window.GetVisualDescendants().OfType<Image>().First(i => i is { IsEffectivelyVisible: true, Source: Bitmap }));
            var center = new Point(680, 400);
            var image = window.GetVisualDescendants().OfType<ZoomImage>().Single();
            Assert.True(image.IsEffectivelyVisible);
            window.MouseWheel(center, new Vector(0, 2));
            Assert.Equal(1.44, image.Scale, 6);
            Shot("9-zoom-imatge");
            window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            Dispatcher.UIThread.RunJobs();
            Assert.False(image.IsEffectivelyVisible);

            // La nostra: la roda ensenya menys veles i arrossegar va cap enrere en el temps.
            var small = window.GetVisualDescendants().OfType<CandleChart>().First(c => c.IsEffectivelyVisible);
            small.BringIntoView();
            Click(window, small);
            var big = window.GetVisualDescendants().OfType<CandleChart>().Single(c => c.CanZoom);
            Assert.True(big.IsEffectivelyVisible);
            window.MouseWheel(center, new Vector(0, 3));
            Assert.Equal(126 / 1.728, big.Window.Count, 6);
            // Amagar les bandes no fa perdre el zoom.
            Click(window, window.GetVisualDescendants().OfType<CheckBox>().Single(b => b is { Content: "Bandes de Bollinger", IsEffectivelyVisible: true } && b.FindAncestorOfType<ZoomView>() is not null));
            Assert.False(small.ShowBands || big.ShowBands);
            Assert.Equal(126 / 1.728, big.Window.Count, 6);
            main.Company.ShowBands = true;
            var back = big.Window.Back;
            window.MouseDown(center, MouseButton.Left); window.MouseMove(center + new Point(300, 0)); window.MouseUp(center + new Point(300, 0), MouseButton.Left);
            Assert.True(big.Window.Back > back + 10);
            Shot("9-zoom-veles");
            main.Company.RangeIndex = 0;
            Assert.Equal(new CandleWindow(0, 63), big.Window);
            main.Company.RangeIndex = 1;
            Click(window, window.GetVisualDescendants().OfType<Button>().Single(b => b is { Content: "Tanca", IsEffectivelyVisible: true }));
            Assert.Null(main.Zoomed);
            main.EditIdeaCommand.Execute(main.Company.SharedIdeas[0]);
            main.Ideas.Detail!.DirectionIndex = 0;
            await main.Ideas.Detail.SaveCommand.ExecuteAsync(null);
            Assert.DoesNotContain("SHOP és", main.Ideas.Alerts);
            Assert.DoesNotContain("SHOP va", main.Ideas.Alerts);

            main.Ideas.SelectedRow = main.Ideas.Rows.First(r => r.Symbol == "NVDA");
            // Clicar la fila obre l'anàlisi; el botó «Edita», el detall.
            main.Ideas.CloseDetailCommand.Execute(null);
            window.Height = 1200; // hi han de cabre totes les files
            Click(window, window.GetVisualDescendants().OfType<TextBlock>().First(t => t is { Text: "NVDA", IsEffectivelyVisible: true }));
            Assert.Null(main.Ideas.Detail);
            Assert.Equal(Tabs.Company, main.SelectedTab);
            await main.Company.AnalyzeCommand.ExecutionTask!;
            Assert.True(main.Company.HasResult);
            Assert.Contains("vegades el que es mou", main.Company.MoveText);
            Assert.Equal(["S&P 500", "Tecnologia", "NVDA"], main.Company.Comparison.Select(r => r.Name));
            Assert.Contains("el seu sector", main.Company.ComparisonText);
            Assert.Equal(6, main.Company.Backtests.Count);

            // Quant comprar: s'escriu la sortida i la pèrdua, i surt el resultat sense prémer res.
            var position = window.GetVisualDescendants().OfType<PositionView>().Single();
            Box("ExitBox").Text = (main.Company.Candles!.Bars[^1].Close * 0.9).ToString("0.00", Format.Catalan);
            Box("LossBox").Text = "150";
            Assert.StartsWith("Com a molt, ", main.Company.Position.Shares);
            Assert.Contains("USD", main.Company.Position.Detail);
            position.BringIntoView();
            Shot("14-quant-comprar");
            TextBox Box(string name) => position.GetVisualDescendants().OfType<TextBox>().Single(b => b.Name == name);

            // La prova de ruptures: la d'aquesta empresa i la de totes les de «Idees».
            var breakouts = main.Company.Breakouts;
            Assert.NotEmpty(breakouts.Verdict);
            Assert.Equal(3, breakouts.Rows.Count);
            Assert.NotEmpty(breakouts.Cases);
            await breakouts.TestAllCommand.ExecuteAsync(null);
            Assert.StartsWith($"{main.Ideas.Rows.Select(r => r.Symbol).Distinct().Count() - 1} accions provades. Sense prou preus: ZZZZ.", breakouts.AllMessage);
            Assert.NotEmpty(breakouts.AllVerdict);
            var panel = window.GetVisualDescendants().OfType<BreakoutsView>().Single();
            panel.GetVisualDescendants().OfType<Expander>().Single().IsExpanded = true;
            panel.BringIntoView();
            Shot("11-ruptures");
            Assert.Equal(["EMA 21", "EMA 50", "EMA 200"], main.Company.Candles!.Averages.Select(a => a.Name));
            Assert.Equal(126, main.Company.Candles.Sessions);
            main.Company.RangeIndex = 2;
            Assert.Equal(252, main.Company.Candles.Sessions);
            Shot("3-empresa-any");
            main.Company.RangeIndex = 3;
            Assert.True(main.Company.Candles.Weekly);
            Assert.All(main.Company.Candles.Averages, a => Assert.Equal(main.Company.Candles.Bars.Count, a.Values.Count));
            Shot("3-empresa-3anys");
            main.Company.RangeIndex = 1;
            Assert.False(main.Company.Candles.Weekly);
            Click(window, window.GetVisualDescendants().OfType<Button>().First(b => b is { Content: "Edita la idea", IsEffectivelyVisible: true }));
            Assert.Equal((Tabs.Ideas, "NVDA"), (main.SelectedTab, main.Ideas.Detail!.Symbol));
            main.Ideas.CloseDetailCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();
            Click(window, window.GetVisualDescendants().OfType<Button>().First(b => b is { Content: "Edita", IsEffectivelyVisible: true, DataContext: IdeaRow { Symbol: "NVDA" } }));
            window.Height = 820;
            Assert.Equal((Tabs.Ideas, "NVDA"), (main.SelectedTab, main.Ideas.Detail!.Symbol));
            main.SelectedTab = Tabs.Company;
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

            main.SelectedTab = Tabs.Discover;
            await main.Discover.ScanCommand.ExecuteAsync(null);
            Assert.NotEmpty(main.Discover.Rows);
            Shot("4-descobrir");
            main.Discover.MaximumBad = 0;
            Assert.All(main.Discover.Rows, r => Assert.Equal(0, r.Result.Report.Bad));
            main.Discover.MaximumBad = 9;
            main.Discover.Signal = SignalFilter.All[1];
            Assert.All(main.Discover.Rows, r => Assert.True(r.High >= -0.03));
            Assert.Equal(8, main.Company.Figures.Count);
            main.Discover.Signal = SignalFilter.All[0];

            // El mercat es carrega en obrir la pestanya, i clicar un sector el busca a «Descobrir».
            main.SelectedTab = Tabs.Market;
            Assert.Equal((4, 11), (main.Market.Markets.Count, main.Market.Sectors.Count));
            Assert.Equal(main.Market.Sectors.OrderByDescending(r => r.MonthValue), main.Market.Sectors);
            Assert.Contains("dels 11 sectors", main.Market.Summary);
            Shot("10-mercat");
            Click(window, window.GetVisualDescendants().OfType<TextBlock>().First(b => b is { Text: "Energia", IsEffectivelyVisible: true }));
            Assert.Equal((Tabs.Discover, "EUA · Energia"), (main.SelectedTab, main.Discover.Sector.Name));
            Assert.Equal(main.Discover.Sector.Companies.Count, main.Discover.Rows.Count);

            void Shot(string name)
            {
                Dispatcher.UIThread.RunJobs();
                var frame = window.CaptureRenderedFrame();
                Assert.NotNull(frame);
                if (shots is not null) { using var f = File.Create(Path.Combine(shots, name + ".png")); frame.Save(f, new PngBitmapEncoderOptions()); }
            }
            return true; // sense resultat, Dispatch no espera el final i la prova passaria encara que fallés
        }, CancellationToken.None);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Changing_the_date_recalculates_the_idea(bool mobile)
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(TestApp));
        await session.Dispatch(async () =>
        {
            var folder = Directory.CreateTempSubdirectory().FullName;
            var store = new IdeaStore(Path.Combine(folder, "idees.json"));
            var wrong = DateOnly.FromDateTime(DateTime.Today);
            store.Save([new() { Symbol = "NVDA", Author = "Marc", Date = wrong }]);
            var main = CreateMain(folder);
            main.SelectedTab = Tabs.Ideas;
            Window window = mobile ? new Window { Width = 390, Height = 1100, Content = new MobileView { DataContext = main } } : new MainWindow { DataContext = main, Width = 1360, Height = 900 };
            window.Show();
            await main.Ideas.RefreshCommand.ExecuteAsync(null);
            Assert.Null(main.Ideas.Rows[0].Outcome); // amb la data d'avui encara no hi ha res a mesurar
            Assert.Empty(main.Ideas.Authors);
            main.Ideas.EditCommand.Execute(main.Ideas.Rows[0]);
            Dispatcher.UIThread.RunJobs();

            // S'escriu amb el teclat el 5 d'un mes: no s'ha de llegir mai com el mes 5.
            var right = new DateOnly(wrong.Year - 1, 11, 5);
            var picker = window.GetVisualDescendants().OfType<CalendarDatePicker>().Single(p => p.IsEffectivelyVisible && p.DataContext is IdeaDetailViewModel);
            var box = picker.GetVisualDescendants().OfType<TextBox>().Single();
            Assert.Equal(Format.Date(wrong), box.Text);
            box.Focus();
            box.Text = Format.Date(right);
            window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(right.ToDateTime(default), main.Ideas.Detail!.Date);
            if (Environment.GetEnvironmentVariable("SCREENSHOTS") is { } shots) window.CaptureRenderedFrame()!.Save(Path.Combine(shots, $"13-{(mobile ? "mobil" : "pc")}-data.png"), new PngBitmapEncoderOptions());

            await main.Ideas.Detail.SaveCommand.ExecuteAsync(null);
            var saved = store.Load().Single();
            Assert.Equal(right, saved.Date);
            Assert.True(saved.Updated > 0); // així arriba als altres dispositius
            Assert.True(main.Ideas.Rows[0].Outcome!.Entry > right);
            Assert.Equal("Marc", Assert.Single(main.Ideas.Authors).Author);

            main.Ideas.Detail!.Date = DateTime.Today.AddDays(1);
            await main.Ideas.Detail.SaveCommand.ExecuteAsync(null);
            Assert.Contains("futur", main.Ideas.Detail.Error);
            main.Ideas.Detail.Date = null;
            await main.Ideas.Detail.SaveCommand.ExecuteAsync(null);
            Assert.Contains("Falta la data", main.Ideas.Detail.Error);
            Assert.Equal(right, store.Load().Single().Date);
            return true;
        }, default);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Weak_idea_can_be_stopped_and_followed_again(bool mobile)
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(TestApp));
        await session.Dispatch(async () =>
        {
            var folder = Directory.CreateTempSubdirectory().FullName;
            var store = new IdeaStore(Path.Combine(folder, "idees.json"));
            var date = DateOnly.FromDateTime(DateTime.Today).AddDays(-90);
            store.Save([new() { Symbol = "PYPL", Author = "Vulcano", Date = date, Direction = Direction.Watch, Entry = 1 }, new() { Symbol = "NVDA", Author = "Vulcano", Date = date, Direction = Direction.Bearish }]);
            var main = CreateMain(folder);
            main.SelectedTab = Tabs.Ideas;
            Window window = mobile ? new Window { Width = 390, Height = 1500, Content = new MobileView { DataContext = main } } : new MainWindow { DataContext = main, Width = 1360, Height = 900 };
            window.Show();
            await main.Ideas.RefreshCommand.ExecuteAsync(null);
            Assert.StartsWith("PYPL: ha perdut força: el ", main.Ideas.Weak.First(w => w.Rows[0].Symbol == "PYPL").Text);
            Assert.True(main.Ideas.IsWatching);
            Shot("avis");

            await Press("Deixa de seguir");
            Assert.DoesNotContain(main.Ideas.Rows, r => r.Symbol == "PYPL");
            Assert.Contains("PYPL", main.Ideas.Symbols);
            Assert.DoesNotContain(main.Ideas.Weak, w => w.Rows[0].Symbol == "PYPL");
            Assert.False(main.Ideas.IsWatching);
            Assert.DoesNotContain("PYPL", main.Ideas.Alerts);
            Assert.NotNull(store.Load().Single(i => i.Symbol == "PYPL").StoppedOn); // no s'ha esborrat

            main.Ideas.ShowStopped = true;
            var row = main.Ideas.Rows.Single(r => r.Symbol == "PYPL");
            Assert.Equal("Ja no la segueixes", row.PlanText);
            Shot("mostrades");
            main.Ideas.EditCommand.Execute(row);
            Shot("detall");
            await Press("Torna a seguir");
            Assert.Null(store.Load().Single(i => i.Symbol == "PYPL").StoppedOn);
            Assert.Equal("", main.Ideas.StoppedText);
            Assert.Contains(main.Ideas.Weak, w => w.Rows[0].Symbol == "PYPL");
            return true;

            async Task Press(string text)
            {
                Dispatcher.UIThread.RunJobs();
                var button = window.GetVisualDescendants().OfType<Button>().First(b => b.IsEffectivelyVisible && b.Content as string == text);
                button.BringIntoView();
                Dispatcher.UIThread.RunJobs();
                Click(window, button);
                for (var i = 0; i < 100 && (main.Ideas.StopWeakCommand.IsRunning || main.Ideas.ToggleFollowCommand.IsRunning); i++) await Task.Delay(20);
                Dispatcher.UIThread.RunJobs();
            }

            void Shot(string name)
            {
                Dispatcher.UIThread.RunJobs();
                var frame = window.CaptureRenderedFrame()!;
                if (Environment.GetEnvironmentVariable("SCREENSHOTS") is { } shots) frame.Save(Path.Combine(shots, $"12-{(mobile ? "mobil" : "pc")}-{name}.png"), new PngBitmapEncoderOptions());
            }
        }, default);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Waiting_list_is_kept_apart_from_ideas(bool mobile)
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(TestApp));
        await session.Dispatch(async () =>
        {
            var folder = Directory.CreateTempSubdirectory().FullName;
            var store = new IdeaStore(Path.Combine(folder, "idees.json"));
            var today = DateOnly.FromDateTime(DateTime.Today);
            store.Save([new() { Symbol = "PYPL", Author = "Vulcano", Date = today.AddDays(-90), Text = "Compro $PYPL" }]);
            var main = CreateMain(folder);
            var ideas = main.Ideas;
            Window window = mobile ? new Window { Width = 360, Height = 900, Content = new MobileView { DataContext = main } } : new MainWindow { DataContext = main, Width = 1360, Height = 900 };
            window.Show();
            await ideas.RefreshCommand.ExecuteAsync(null);

            // Del Discord, directament a l'altra llista
            ideas.Pasted = $"Marc — {today.AddDays(-40).ToString("dd'/'MM'/'yyyy", null)} 15:41\nCompro $NVDA, però ara és massa cara";
            ideas.SearchCommand.Execute(null);
            main.SelectedTab = Tabs.Ideas;
            Shot("trobades");
            await ideas.SaveWaitingCommand.ExecuteAsync(null);
            Assert.Contains("En espera", ideas.Message);
            Assert.Equal("PYPL", Assert.Single(ideas.Rows).Symbol);
            Assert.DoesNotContain("NVDA", ideas.Symbols);
            Assert.Equal("Vulcano", Assert.Single(ideas.Authors).Author);
            Assert.Equal("", ideas.StoppedText);
            Assert.DoesNotContain("NVDA", ideas.Alerts);
            Assert.Empty(ideas.About("NVDA", []));
            var saved = store.Load().Single(i => i.Symbol == "NVDA");
            Assert.True(saved is { IsWaiting: true, StoppedOn: not null });

            // Des de l'empresa i a mà
            main.Company.Symbol = "$ko";
            main.HoldCompanyCommand.Execute(null);
            Assert.Equal((Tabs.Waiting, "KO"), (main.SelectedTab, ideas.Waiting.Symbol));
            ideas.Waiting.Note = "Esperar resultats";
            await Press("Posa-la en espera", ideas.Waiting.AddCommand);
            Assert.Equal(["KO", "NVDA"], ideas.Waiting.Rows.Select(r => r.Symbol));
            Assert.Contains("Des del", ideas.Waiting.Rows[1].PriceText);
            ideas.Waiting.Symbol = "KO";
            await ideas.Waiting.AddCommand.ExecuteAsync(null);
            Assert.Contains("ja és en espera", ideas.Waiting.Message);
            ideas.Waiting.Symbol = "";
            ideas.Waiting.Rows[0].Note = "Esperar que baixi";
            Shot("llista");
            await ideas.RefreshCommand.ExecuteAsync(null);
            Assert.Equal("Esperar que baixi", ideas.Waiting.Rows[0].Note); // actualitzar no esborra el que s'escriu
            await Press("Desa la nota", ideas.Waiting.SaveNoteCommand);
            Assert.Equal("Esperar que baixi", store.Load().Single(i => i.Symbol == "KO").Text);

            // Una que ja se seguia: es copia, i l'original segueix comptant per a l'autor
            main.SelectedTab = Tabs.Ideas;
            ideas.EditCommand.Execute(ideas.Rows[0]);
            Shot("detall");
            await Press("Passa a «En espera»", ideas.PutOnHoldCommand);
            Assert.Empty(ideas.Rows);
            Assert.Equal("Vulcano", Assert.Single(ideas.Authors).Author);
            Assert.Equal(3, ideas.Waiting.Rows.Count);

            // Ha arribat el moment: compta des d'avui i és una decisió pròpia
            await ideas.Waiting.FollowCommand.ExecuteAsync(ideas.Waiting.Rows.Single(r => r.Symbol == "NVDA"));
            Assert.Equal((Tabs.Ideas, "NVDA"), (main.SelectedTab, ideas.Detail!.Symbol));
            var followed = store.Load().Single(i => i.Symbol == "NVDA");
            Assert.Equal((today, "Jo", false, null), (followed.Date, followed.Author, followed.IsWaiting, followed.StoppedOn));
            Assert.StartsWith("Idea de Marc: ", followed.Text);

            await ideas.Waiting.RemoveCommand.ExecuteAsync(ideas.Waiting.Rows.Single(r => r.Symbol == "KO"));
            Assert.DoesNotContain(store.Load(), i => i.Symbol == "KO");
            Assert.Single(store.LoadDeleted());
            return true;

            async Task Press(string text, CommunityToolkit.Mvvm.Input.IAsyncRelayCommand command)
            {
                Dispatcher.UIThread.RunJobs();
                Click(window, window.GetVisualDescendants().OfType<Button>().First(b => b.IsEffectivelyVisible && b.Content as string == text));
                await command.ExecutionTask!;
                Dispatcher.UIThread.RunJobs();
            }

            void Shot(string name)
            {
                Dispatcher.UIThread.RunJobs();
                var frame = window.CaptureRenderedFrame()!;
                if (Environment.GetEnvironmentVariable("SCREENSHOTS") is { } shots) frame.Save(Path.Combine(shots, $"15-{(mobile ? "mobil" : "pc")}-{name}.png"), new PngBitmapEncoderOptions());
            }
        }, default);
    }

    [Fact]
    public async Task Mobile_flow_on_a_narrow_screen()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(TestApp));
        await session.Dispatch(async () =>
        {
            var folder = Directory.CreateTempSubdirectory().FullName;
            var main = CreateMain(folder, new NewVersion());
            main.Company.RangeIndex = 0;
            var view = new MobileView { DataContext = main };
            var window = new Window { Width = 360, Height = 740, Content = view };
            window.Show();
            main.SelectedTab = Tabs.Ideas;
            Dispatcher.UIThread.RunJobs();
            Expander(view).IsExpanded = true;
            main.Ideas.Pasted = "Marc — 05/06/2026 15:41\nCompro $NVDA\nPau — 24/08/2026 15:41\n$AVGO acercamiento a la EMAS, entrada con STOP ajustado";
            main.Ideas.SearchCommand.Execute(null);
            Shot("m1-afegir");
            await main.Ideas.SaveCommand.ExecuteAsync(null);
            Expander(view).IsExpanded = false;
            Shot("m2-idees");
            main.Ideas.SelectedRow = main.Ideas.Rows.First(r => r.Symbol == "AVGO");
            main.Ideas.Detail!.UseEmaCommand.Execute("21");
            await main.Ideas.Detail.SaveCommand.ExecuteAsync(null);
            Shot("m3-detall");
            // El botó «enrere» del telèfon tanca el detall sense sortir del programa.
            var back = new RoutedEventArgs(TopLevel.BackRequestedEvent);
            window.RaiseEvent(back);
            Assert.True(back.Handled);
            Assert.Null(main.Ideas.Detail);

            Dispatcher.UIThread.RunJobs();
            var name = view.GetVisualDescendants().OfType<TextBlock>().First(t => t is { Text: "NVDA", IsEffectivelyVisible: true });
            name.BringIntoView();
            Click(window, name);
            Assert.Equal((Tabs.Company, "NVDA"), (main.SelectedTab, main.Company.Symbol));
            await main.Company.AnalyzeCommand.ExecutionTask!;
            Assert.Null(main.Ideas.Detail);
            Shot("m4-empresa");
            main.Company.Position.Exit = (main.Company.Candles!.Bars[^1].Close * 0.9).ToString("0.00", Format.Catalan);
            main.Company.Position.MaxLoss = "150";
            Dispatcher.UIThread.RunJobs();
            view.GetVisualDescendants().OfType<PositionView>().Single().BringIntoView();
            Shot("m11-quant-comprar");
            view.FindControl<ScrollViewer>("CompanyScroll")!.Offset = default;
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(0, view.FindControl<ScrollViewer>("CompanyScroll")!.Offset.Y);
            var scroll = view.GetVisualDescendants().OfType<ScrollViewer>().First(s => s.IsEffectivelyVisible && s.Extent.Height > 1500);
            Assert.True(scroll.Extent.Width <= 360);
            scroll.Offset = new Vector(0, scroll.Extent.Height * 0.55);
            Shot("m5-grafics");
            await main.Company.Breakouts.TestAllCommand.ExecuteAsync(null);
            Dispatcher.UIThread.RunJobs();
            scroll.Offset = new Vector(0, scroll.Extent.Height);
            Assert.True(scroll.Extent.Width <= 360);
            Shot("m10-ruptures");
            main.ZoomCommand.Execute(null);
            Shot("m8-zoom");
            var backFromZoom = new RoutedEventArgs(TopLevel.BackRequestedEvent);
            window.RaiseEvent(backFromZoom);
            Assert.Null(main.Zoomed);
            Assert.Equal(Tabs.Company, main.SelectedTab);
            main.SelectedTab = Tabs.Discover;
            await main.Discover.ScanCommand.ExecuteAsync(null);
            Shot("m6-descobrir");
            main.SelectedTab = Tabs.Market;
            Shot("m9-mercat");
            var sector = view.GetVisualDescendants().OfType<TextBlock>().First(b => b is { Text: "Energia", IsEffectivelyVisible: true });
            sector.BringIntoView();
            Click(window, sector);
            Assert.Equal((Tabs.Discover, "EUA · Energia"), (main.SelectedTab, main.Discover.Sector.Name));
            await main.Update.CheckCommand.ExecuteAsync(null);
            Assert.True(view.FindControl<Border>("UpdateBar")!.IsVisible);
            main.SelectedTab = Tabs.Ideas;
            Shot("m7-versio-nova");

            void Shot(string name)
            {
                Dispatcher.UIThread.RunJobs();
                var frame = window.CaptureRenderedFrame()!;
                if (Environment.GetEnvironmentVariable("SCREENSHOTS") is { } shots) { using var f = File.Create(Path.Combine(shots, name + ".png")); frame.Save(f, new PngBitmapEncoderOptions()); }
            }
            return true; // sense resultat, Dispatch no espera el final i la prova passaria encara que fallés
        }, CancellationToken.None);

        static Expander Expander(MobileView view) => view.GetVisualDescendants().OfType<Expander>().First();
    }

    private static void Click(Window window, Control c)
    {
        Dispatcher.UIThread.RunJobs();
        c.BringIntoView();
        Dispatcher.UIThread.RunJobs();
        var p = c.TranslatePoint(new(c.Bounds.Width / 2, c.Bounds.Height / 2), window)!.Value;
        window.MouseDown(p, MouseButton.Left); window.MouseUp(p, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    [Fact]
    public void Two_fingers_zoom_and_one_drags()
    {
        var pans = new List<Vector>();
        var zooms = new List<(Point, double)>();
        var g = new PanZoom(pans.Add, (p, f) => zooms.Add((p, f)));
        g.Pressed(1, new(100, 100));
        g.Moved(1, new(103, 100)); // un toc que tremola no arrossega
        Assert.Empty(pans);
        g.Moved(1, new(120, 100));
        Assert.Equal([new Vector(20, 0)], pans);
        g.Pressed(2, new(220, 100));
        g.Moved(2, new(320, 100));
        Assert.Equal([(new Point(220, 100), 2d)], zooms);
        g.Released(1); g.Released(2);
        g.Moved(1, new(0, 0));
        Assert.Equal(2, pans.Count);
    }

    [Fact]
    public void Candle_window_keeps_the_pointed_day_and_stays_inside()
    {
        Assert.Equal(new CandleWindow(25, 50), new CandleWindow(0, 100).Zoom(0.5, 2, 1000));
        Assert.Equal(new CandleWindow(0, 50), new CandleWindow(0, 100).Zoom(1, 2, 1000));
        Assert.Equal(new CandleWindow(0, 1000), new CandleWindow(300, 100).Zoom(0.5, 0.01, 1000));
        Assert.Equal(15, new CandleWindow(0, 100).Zoom(0.5, 100, 1000).Count);
        Assert.Equal(new CandleWindow(50, 100), new CandleWindow(0, 100).Pan(0.5, 1000));
        Assert.Equal(new CandleWindow(900, 100), new CandleWindow(0, 100).Pan(50, 1000));
        Assert.Equal(new CandleWindow(0, 100), new CandleWindow(0, 100).Pan(-1, 1000));
    }

    [Theory, InlineData(100368800, "100 M"), InlineData(18022823, "18,0 M"), InlineData(42000, "42 K"), InlineData(950, "950")]
    public void Volume_is_short(double volume, string expected) => Assert.Equal(expected, CandleChart.Volume(volume));

    [Theory, InlineData("+3,2 %", true), InlineData("Stop -4,0 %", false), InlineData("✓ Sí", true), InlineData("✗ No", false), InlineData("Esperant preu", null), InlineData("–", null), InlineData("23-12", null), InlineData("", null)]
    public void Results_are_painted_by_their_sign(string text, bool? good) =>
        Assert.Equal(good switch { true => Tone.Good, false => Tone.Bad, null => null }, Tone.Of(text));

    [Theory, InlineData("351,5", 351.5), InlineData("351.5", 351.5), InlineData("1.234,50", 1234.5), InlineData("1,234.50", 1234.5), InlineData("$78", 78)]
    public void Prices_are_read_with_comma_or_dot(string text, double expected)
    {
        Assert.True(IdeaDetailViewModel.TryRead(text, out var v));
        Assert.Equal(expected, v);
    }

    private static MainViewModel CreateMain(string folder, IUpdater? updater = null)
    {
        var store = new IdeaStore(Path.Combine(folder, "idees.json"));
        var notes = new InvestingNotes(Path.Combine(folder, "investing.json"));
        return new(new FakeData(), store, notes, new SyncClient(new HttpClient(), store, notes, Path.Combine(folder, "codi.txt")), new SeenAlerts(Path.Combine(folder, "avisos.json")), updater);
    }

    private sealed class NewVersion : IUpdater
    {
        public Task<string?> CheckAsync() => Task.FromResult<string?>("0.5.7");
        public Task<string> InstallAsync(IProgress<int> progress) => Task.FromResult("");
    }

    public static class TestApp
    {
        public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App.App>().UseSkia().WithInterFont()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
    }
}
