using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using TradingHelper.App.ViewModels;
using TradingHelper.App.Views;
using TradingHelper.Core;

namespace TradingHelper.App;

public class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        switch (ApplicationLifetime)
        {
            case IClassicDesktopStyleApplicationLifetime desktop:
                var main = CreateMain();
                desktop.MainWindow = new MainWindow { DataContext = main };
                desktop.MainWindow.Opened += (_, _) => main.Ideas.RefreshCommand.Execute(null);
                break;
            case IActivityApplicationLifetime android:
                // Android pot tornar a crear la pantalla (en girar-la, per exemple): les dades són sempre les mateixes.
                MainViewModel? shared = null;
                android.MainViewFactory = () =>
                {
                    if (shared is null)
                    {
                        shared = CreateMain();
                        shared.Ideas.RefreshCommand.Execute(null);
                    }
                    return new MobileView { DataContext = shared };
                };
                break;
        }
        base.OnFrameworkInitializationCompleted();
    }

    private static MainViewModel CreateMain()
    {
        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TradingHelper");
        var store = new IdeaStore(Path.Combine(folder, "idees.json"));
        var notes = new InvestingNotes(Path.Combine(folder, "investing.json"));
        var sync = new SyncClient(new HttpClient { Timeout = TimeSpan.FromSeconds(20) }, store, notes, Path.Combine(folder, "sincronitzacio.txt"));
        return new(new YahooData(YahooData.CreateHttpClient(), Path.Combine(folder, "cache")), store, notes, sync);
    }
}
