using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using TradingHelper.App.ViewModels;
using TradingHelper.App.Views;
using TradingHelper.Core;

namespace TradingHelper.App;

public class App : Application
{
    /// <summary>Com s'actualitza el programa en aquest sistema. Null si no s'ha instal·lat amb l'instal·lador.</summary>
    public static IUpdater? Updater { get; set; }

    /// <summary>Es crida quan hi ha idees per vigilar, perquè el sistema demani permís per avisar. Null si no pot avisar amb el programa tancat.</summary>
    public static Action? Watching { get; set; }

    private static MainViewModel? _shared;
    private static bool _startAtIdeas;

    /// <summary>Ensenya les idees amb els preus d'ara. Es crida en tocar una notificació; si el programa s'acaba d'obrir, ja ho fa <see cref="Start"/>.</summary>
    public static void ShowIdeas()
    {
        if (_shared is not { } main) { _startAtIdeas = true; return; }
        main.SelectedTab = Tabs.Ideas;
        if (main.Ideas.RefreshCommand.CanExecute(null)) main.Ideas.RefreshCommand.Execute(null);
    }

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        switch (ApplicationLifetime)
        {
            case IClassicDesktopStyleApplicationLifetime desktop:
                var main = CreateMain();
                desktop.MainWindow = new MainWindow { DataContext = main };
                desktop.MainWindow.Opened += (_, _) => Start(main);
                break;
            case IActivityApplicationLifetime android:
                // Android pot tornar a crear la pantalla (en girar-la, per exemple): les dades són sempre les mateixes.
                android.MainViewFactory = () =>
                {
                    if (_shared is null)
                    {
                        _shared = CreateMain();
                        _shared.Company.RangeIndex = 0; // en una pantalla estreta, amb més mesos les veles queden massa primes
                        if (_startAtIdeas) _shared.SelectedTab = Tabs.Ideas;
                        Start(_shared);
                    }
                    return new MobileView { DataContext = _shared };
                };
                break;
        }
        base.OnFrameworkInitializationCompleted();
    }

    private static void Start(MainViewModel main)
    {
        main.Ideas.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(IdeasViewModel.IsWatching) && main.Ideas.IsWatching) Watching?.Invoke(); };
        main.Market.RefreshCommand.Execute(null);
        main.Ideas.RefreshCommand.Execute(null);
        main.Update.CheckCommand.Execute(null);
        // El programa pot quedar-se obert molts dies.
        DispatcherTimer.Run(() => { main.Update.CheckCommand.Execute(null); return true; }, TimeSpan.FromHours(6));
    }

    private static MainViewModel CreateMain()
    {
        var s = Services.Open();
        return new(s.Data, s.Store, s.Notes, s.Sync, s.Seen, Updater);
    }
}

/// <summary>Les dades de la persona en aquest dispositiu. Les obre la pantalla i, a Android, també la comprovació en segon pla.</summary>
public sealed record Services(IMarketData Data, IdeaStore Store, InvestingNotes Notes, SyncClient Sync, SeenAlerts Seen)
{
    public static Services Open()
    {
        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TradingHelper");
        var store = new IdeaStore(Path.Combine(folder, "idees.json"));
        var notes = new InvestingNotes(Path.Combine(folder, "investing.json"));
        var sync = new SyncClient(new HttpClient { Timeout = TimeSpan.FromSeconds(20) }, store, notes, Path.Combine(folder, "sincronitzacio.txt"));
        return new(new YahooData(YahooData.CreateHttpClient(), Path.Combine(folder, "cache")), store, notes, sync, new(Path.Combine(folder, "avisos.json")));
    }
}
