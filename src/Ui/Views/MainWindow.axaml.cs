using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using TradingHelper.App.ViewModels;

namespace TradingHelper.App.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        AvaloniaXamlLoader.Load(this);
        // La versió a la vista, per saber d'un cop d'ull si la finestra oberta és l'última.
        Title = $"Trading Helper {typeof(MainWindow).Assembly.GetName().Version?.ToString(3)}";
    }

    /// <summary>Clicar una fila obre l'empresa. Les capçaleres, que ordenen, i el botó «Edita» fan la seva feina.</summary>
    private void OnIdeaTapped(object? sender, TappedEventArgs e)
    {
        if (e.Source is Visual v && v.FindAncestorOfType<Button>(true) is null && v.FindAncestorOfType<DataGridRow>(true)?.DataContext is IdeaRow row)
            (DataContext as MainViewModel)?.Ideas.OpenCommand.Execute(row);
    }
    private void OnAlertsTapped(object? sender, TappedEventArgs e) => (DataContext as MainViewModel)?.ShowIdeasCommand.Execute(null);
    private void OnSectorTapped(object? sender, TappedEventArgs e)
    {
        if ((e.Source as Visual)?.FindAncestorOfType<DataGridRow>(true)?.DataContext is MovesRow row) (DataContext as MainViewModel)?.Market.OpenCommand.Execute(row);
    }
    private void OnScreenDoubleTapped(object? sender, TappedEventArgs e) => (DataContext as MainViewModel)?.Discover.OpenCommand.Execute(null);
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape && DataContext is MainViewModel { Zoomed: not null } main) { main.CloseZoomCommand.Execute(null); e.Handled = true; }
        base.OnKeyDown(e);
    }

    private void OnZoomCandles(object? sender, TappedEventArgs e) => (DataContext as MainViewModel)?.ZoomCommand.Execute(null);
    private void OnZoomImage(object? sender, TappedEventArgs e)
    {
        if ((sender as Image)?.Source is Bitmap image) (DataContext as MainViewModel)?.ZoomCommand.Execute(image);
    }
    private async void OnOpenInvesting(object? sender, RoutedEventArgs e) => await IdeaActions.OpenInvesting(sender);
    private async void OnOpenMap(object? sender, RoutedEventArgs e) => await IdeaActions.OpenMap(sender);
    private async void OnPasteChart(object? sender, RoutedEventArgs e) => await IdeaActions.PasteChart(sender);
    private async void OnPickChart(object? sender, RoutedEventArgs e) => await IdeaActions.PickChart(sender);
}
