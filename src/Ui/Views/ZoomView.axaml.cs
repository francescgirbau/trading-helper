using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace TradingHelper.App.Views;

/// <summary>Una gràfica a tota la finestra, per sobre de la resta. La fan servir les pantalles de PC i de mòbil.</summary>
public partial class ZoomView : UserControl
{
    public ZoomView() => AvaloniaXamlLoader.Load(this);
}
