using Avalonia;
using Velopack;

namespace TradingHelper.Desktop;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        // Ha d'anar primer: l'instal·lador obre el programa un moment per acabar d'instal·lar, actualitzar o desinstal·lar.
        VelopackApp.Build().Run();
        TradingHelper.App.App.Updater = WindowsUpdater.Create();
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<TradingHelper.App.App>().UsePlatformDetect().WithInterFont();
}
