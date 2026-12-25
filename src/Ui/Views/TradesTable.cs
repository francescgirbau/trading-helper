using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using TradingHelper.App.ViewModels;

namespace TradingHelper.App.Views;

/// <summary>Taula petita que compara grups de compres: quantes n'hi ha, quantes guanyen i el guany mitjà. La primera, que és la que es prova, va en negreta.</summary>
public sealed class TradesTable : Grid
{
    public static readonly StyledProperty<IReadOnlyList<TradesRow>?> RowsProperty = AvaloniaProperty.Register<TradesTable, IReadOnlyList<TradesRow>?>(nameof(Rows));

    public IReadOnlyList<TradesRow>? Rows { get => GetValue(RowsProperty); set => SetValue(RowsProperty, value); }

    public TradesTable() => ColumnDefinitions = new("*,52,72,72");

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property != RowsProperty) return;
        Children.Clear();
        RowDefinitions.Clear();
        if (Rows is not { Count: > 0 } rows) return;
        AddRow("", "Casos", "Guanyen", "Mitjana");
        foreach (var r in rows) AddRow(r.Name, r.Count, r.Winners, r.Average);
    }

    private void AddRow(params string[] cells)
    {
        var row = RowDefinitions.Count;
        RowDefinitions.Add(new(GridLength.Auto));
        for (var i = 0; i < cells.Length; i++)
        {
            var text = new TextBlock { Text = cells[i], Margin = new(0, 3), TextWrapping = TextWrapping.Wrap, TextAlignment = i == 0 ? TextAlignment.Left : TextAlignment.Right };
            if (row == 0) text.Classes.Add("muted");
            else if (i == 3) Tone.SetAuto(text, true);
            if (row == 1) text.FontWeight = FontWeight.SemiBold;
            SetRow(text, row);
            SetColumn(text, i);
            Children.Add(text);
        }
    }
}
