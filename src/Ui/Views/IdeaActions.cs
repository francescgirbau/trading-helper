using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using TradingHelper.App.ViewModels;
using TradingHelper.Core;

namespace TradingHelper.App.Views;

/// <summary>Accions que necessiten el sistema (navegador, porta-retalls, fitxers), iguals a Windows i a Android.</summary>
internal static class IdeaActions
{
    public static async Task OpenInvesting(object? sender)
    {
        if (sender is not Control { Tag: string text } control || TopLevel.GetTopLevel(control) is not { } top) return;
        var symbol = text.Trim().TrimStart('$').ToUpperInvariant();
        await top.Launcher.LaunchUriAsync(symbol.Length == 0 ? new Uri("https://es.investing.com/pro") : InvestingNotes.SearchPage(symbol));
    }

    /// <summary>El mapa d'empreses de Finviz, al navegador: el programa no en llegeix cap dada.</summary>
    public static async Task OpenMap(object? sender)
    {
        if (sender is Control control && TopLevel.GetTopLevel(control) is { } top) await top.Launcher.LaunchUriAsync(new Uri("https://finviz.com/map"));
    }

    public static Task PasteChart(object? sender) => Run(sender, async (top, detail) =>
    {
        using var image = top.Clipboard is { } clipboard ? await clipboard.TryGetBitmapAsync() : null;
        if (image is null) detail.Error = "No hi ha cap imatge copiada. Copia la imatge al Discord o tria-la d'un fitxer.";
        else await detail.SetChart(image);
    });

    public static Task PickChart(object? sender) => Run(sender, async (top, detail) =>
    {
        var files = await top.StorageProvider.OpenFilePickerAsync(new() { Title = "Tria la gràfica", FileTypeFilter = [FilePickerFileTypes.ImageAll] });
        if (files.Count == 0) return;
        await using var stream = await files[0].OpenReadAsync();
        // A Android el fitxer pot venir d'internet i no deixar anar enrere: es copia sencer abans d'obrir-lo.
        using var copy = new MemoryStream();
        await stream.CopyToAsync(copy);
        copy.Position = 0;
        using var image = new Bitmap(copy);
        await detail.SetChart(image);
    });

    private static async Task Run(object? sender, Func<TopLevel, IdeaDetailViewModel, Task> action)
    {
        if (sender is not Control { DataContext: IdeaDetailViewModel detail } control || TopLevel.GetTopLevel(control) is not { } top) return;
        // El porta-retalls i els fitxers poden fallar de moltes maneres; cap no ha de tancar el programa.
        try { await action(top, detail); }
        catch (Exception) { detail.Error = "No he pogut llegir aquesta imatge. Prova-ho amb un fitxer PNG o JPG."; }
    }
}
