using Avalonia;

namespace TradingHelper.Desktop;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args) => BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);

    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<TradingHelper.App.App>().UsePlatformDetect().WithInterFont();
}
