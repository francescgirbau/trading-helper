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
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TradingHelper");
            var data = new YahooData(YahooData.CreateHttpClient(), Path.Combine(folder, "cache"));
            var main = new MainViewModel(data, new IdeaStore(Path.Combine(folder, "idees.json")), new InvestingNotes(Path.Combine(folder, "investing.json")));
            desktop.MainWindow = new MainWindow { DataContext = main };
            desktop.MainWindow.Opened += (_, _) => main.Ideas.RefreshCommand.Execute(null);
        }
        base.OnFrameworkInitializationCompleted();
    }
}
