using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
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

    private void OnIdeaDoubleTapped(object? sender, TappedEventArgs e) => (DataContext as MainViewModel)?.Ideas.OpenCommand.Execute(null);
    private void OnScreenDoubleTapped(object? sender, TappedEventArgs e) => (DataContext as MainViewModel)?.Discover.OpenCommand.Execute(null);
    private async void OnOpenInvesting(object? sender, RoutedEventArgs e) => await IdeaActions.OpenInvesting(sender);
    private async void OnPasteChart(object? sender, RoutedEventArgs e) => await IdeaActions.PasteChart(sender);
    private async void OnPickChart(object? sender, RoutedEventArgs e) => await IdeaActions.PickChart(sender);
}
