using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using TradingHelper.App.ViewModels;
using TradingHelper.Core;

namespace TradingHelper.App.Views;

public partial class MainWindow : Window
{
    public MainWindow() => AvaloniaXamlLoader.Load(this);

    private void OnIdeaDoubleTapped(object? sender, TappedEventArgs e) => (DataContext as MainViewModel)?.Ideas.OpenCommand.Execute(null);
    private void OnScreenDoubleTapped(object? sender, TappedEventArgs e) => (DataContext as MainViewModel)?.Discover.OpenCommand.Execute(null);

    private async void OnOpenInvesting(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { Tag: string symbol }) await Launcher.LaunchUriAsync(InvestingNotes.SearchPage(symbol));
    }

    private async void OnPasteChart(object? sender, RoutedEventArgs e)
    {
        if (Detail is not { } detail || Clipboard is not { } clipboard) return;
        await Try(detail, async () =>
        {
            using var image = await clipboard.TryGetBitmapAsync();
            if (image is null) detail.Error = "No hi ha cap imatge copiada. Al Discord, clic dret a la imatge i «Copia la imatge».";
            else await detail.SetChart(image);
        });
    }

    private async void OnPickChart(object? sender, RoutedEventArgs e)
    {
        if (Detail is not { } detail) return;
        await Try(detail, async () =>
        {
            var files = await StorageProvider.OpenFilePickerAsync(new() { Title = "Tria la gràfica", FileTypeFilter = [FilePickerFileTypes.ImageAll] });
            if (files.Count == 0) return;
            await using var stream = await files[0].OpenReadAsync();
            using var image = new Bitmap(stream);
            await detail.SetChart(image);
        });
    }

    private IdeaDetailViewModel? Detail => (DataContext as MainViewModel)?.Ideas.Detail;

    // El porta-retalls i els fitxers poden fallar de moltes maneres; cap no ha de tancar el programa.
    private static async Task Try(IdeaDetailViewModel detail, Func<Task> action)
    {
        try { await action(); }
        catch (Exception) { detail.Error = "No he pogut llegir aquesta imatge. Prova-ho amb un fitxer PNG o JPG."; }
    }
}
