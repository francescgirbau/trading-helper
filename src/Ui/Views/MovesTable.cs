using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using TradingHelper.App.ViewModels;

namespace TradingHelper.App.Views;

/// <summary>Taula petita amb els canvis de setmana, mes i any de cada línia. L'última, que és l'acció, va en negreta.</summary>
public sealed class MovesTable : Grid
{
    public static readonly StyledProperty<IReadOnlyList<MovesRow>?> RowsProperty = AvaloniaProperty.Register<MovesTable, IReadOnlyList<MovesRow>?>(nameof(Rows));

    public IReadOnlyList<MovesRow>? Rows { get => GetValue(RowsProperty); set => SetValue(RowsProperty, value); }

    public MovesTable() => ColumnDefinitions = new("*,64,68,68");

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property != RowsProperty) return;
        Children.Clear();
        RowDefinitions.Clear();
        AddRow(true, "", "Setmana", "Mes", "Any");
        foreach (var r in Rows ?? []) AddRow(false, r.Name, r.Week, r.Month, r.Year);
    }

    private void AddRow(bool header, params string[] cells)
    {
        var row = RowDefinitions.Count;
        RowDefinitions.Add(new(GridLength.Auto));
        for (var i = 0; i < cells.Length; i++)
        {
            var text = new TextBlock { Text = cells[i], Margin = new(0, 3), TextWrapping = TextWrapping.Wrap, TextAlignment = i == 0 ? TextAlignment.Left : TextAlignment.Right };
            if (header) text.Classes.Add("muted");
            else if (i > 0) Tone.SetAuto(text, true);
            if (row == Rows?.Count) text.FontWeight = FontWeight.SemiBold;
            SetRow(text, row);
            SetColumn(text, i);
            Children.Add(text);
        }
    }
}
