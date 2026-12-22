using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Markup.Xaml;
using TradingHelper.App.ViewModels;

namespace TradingHelper.App.Views;

public partial class MainWindow : Window
{
    public MainWindow() => AvaloniaXamlLoader.Load(this);

    private void OnIdeaDoubleTapped(object? sender, TappedEventArgs e) => (DataContext as MainViewModel)?.Ideas.OpenCommand.Execute(null);
    private void OnScreenDoubleTapped(object? sender, TappedEventArgs e) => (DataContext as MainViewModel)?.Discover.OpenCommand.Execute(null);
}
