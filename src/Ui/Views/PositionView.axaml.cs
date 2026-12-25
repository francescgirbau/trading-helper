using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace TradingHelper.App.Views;

/// <summary>«Quant comprar». La fan servir les pantalles de PC i de mòbil.</summary>
public partial class PositionView : UserControl
{
    public PositionView() => AvaloniaXamlLoader.Load(this);
}
