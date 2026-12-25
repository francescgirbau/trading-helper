using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace TradingHelper.App.Views;

/// <summary>«En espera». La fan servir les pantalles de PC i de mòbil.</summary>
public partial class WaitingView : UserControl
{
    public WaitingView() => AvaloniaXamlLoader.Load(this);
}
