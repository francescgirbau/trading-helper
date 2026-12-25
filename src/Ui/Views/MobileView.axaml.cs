using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using TradingHelper.App.ViewModels;

namespace TradingHelper.App.Views;

/// <summary>Les mateixes dades que a Windows, en llistes d'una columna per a pantalles estretes.</summary>
public partial class MobileView : UserControl
{
    private TopLevel? _top;

    public MobileView()
    {
        AvaloniaXamlLoader.Load(this);
        this.FindControl<TextBlock>("VersionText")!.Text = $"Versió {typeof(MobileView).Assembly.GetName().Version?.ToString(3)}";
    }

    private MainViewModel? Main => DataContext as MainViewModel;

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _top = TopLevel.GetTopLevel(this);
        if (_top is not null) _top.BackRequested += OnBack;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (_top is not null) _top.BackRequested -= OnBack;
        base.OnDetachedFromVisualTree(e);
    }

    /// <summary>El botó «enrere» tanca la gràfica ampliada o el detall, o torna al mercat abans de sortir del programa.</summary>
    private void OnBack(object? sender, RoutedEventArgs e)
    {
        if (Main is not { } main) return;
        if (main.Zoomed is not null) main.CloseZoomCommand.Execute(null);
        else if (main.SelectedTab == Tabs.Ideas && main.Ideas.Detail is not null) main.Ideas.CloseDetailCommand.Execute(null);
        else if (main.SelectedTab != Tabs.Market) main.SelectedTab = Tabs.Market;
        else return;
        e.Handled = true;
    }

    /// <summary>Tocar la targeta obre l'empresa, menys si s'ha tocat el botó «Edita».</summary>
    private void OnIdeaTapped(object? sender, TappedEventArgs e)
    {
        if ((e.Source as Visual)?.FindAncestorOfType<Button>(true) is null && (sender as Control)?.DataContext is IdeaRow row) Main?.Ideas.OpenCommand.Execute(row);
    }

    private void OnScreenTapped(object? sender, TappedEventArgs e)
    {
        if (Main is not { } main || (sender as Control)?.DataContext is not ScreenRow row) return;
        main.Discover.SelectedRow = row;
        main.Discover.OpenCommand.Execute(null);
    }

    private void OnAlertsTapped(object? sender, TappedEventArgs e) => (DataContext as MainViewModel)?.ShowIdeasCommand.Execute(null);
    private void OnSectorTapped(object? sender, TappedEventArgs e) => Main?.Market.OpenCommand.Execute((sender as Control)?.DataContext);

    private void OnZoomCandles(object? sender, TappedEventArgs e) => Main?.ZoomCommand.Execute(null);
    private void OnZoomImage(object? sender, TappedEventArgs e)
    {
        if ((sender as Image)?.Source is Bitmap image) Main?.ZoomCommand.Execute(image);
    }
    private async void OnOpenInvesting(object? sender, RoutedEventArgs e) => await IdeaActions.OpenInvesting(sender);
    private async void OnOpenMap(object? sender, RoutedEventArgs e) => await IdeaActions.OpenMap(sender);
    private async void OnPasteChart(object? sender, RoutedEventArgs e) => await IdeaActions.PasteChart(sender);
    private async void OnPickChart(object? sender, RoutedEventArgs e) => await IdeaActions.PickChart(sender);
}
