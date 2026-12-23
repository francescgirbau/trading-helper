using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace TradingHelper.App.Views;

/// <summary>Pinta els resultats: verd si el text és positiu o «✓», vermell si és negatiu o «✗». El signe hi és sempre, i no cal distingir els colors.</summary>
public sealed class Tone : AvaloniaObject
{
    public static readonly AttachedProperty<bool> AutoProperty = AvaloniaProperty.RegisterAttached<Tone, TextBlock, bool>("Auto");

    public static readonly IBrush Good = Brush.Parse("#137A3F"), Bad = Brush.Parse("#B3261E");

    static Tone()
    {
        AutoProperty.Changed.AddClassHandler<TextBlock>((t, _) => Paint(t));
        TextBlock.TextProperty.Changed.AddClassHandler<TextBlock>((t, _) => { if (GetAuto(t)) Paint(t); });
    }

    public static bool GetAuto(TextBlock text) => text.GetValue(AutoProperty);
    public static void SetAuto(TextBlock text, bool value) => text.SetValue(AutoProperty, value);

    private static void Paint(TextBlock text)
    {
        var brush = GetAuto(text) ? Of(text.Text) : null;
        if (brush is null) text.ClearValue(TextBlock.ForegroundProperty);
        else text.Foreground = brush;
    }

    /// <summary>Mira la marca del principi o el primer número amb signe, com a «Oberta +3,2 %».</summary>
    public static IBrush? Of(string? text)
    {
        if (string.IsNullOrEmpty(text)) return null;
        if (text[0] == '✓') return Good;
        if (text[0] == '✗') return Bad;
        for (var i = 0; i < text.Length - 1; i++)
            if (text[i] is '+' or '-' && char.IsDigit(text[i + 1]) && (i == 0 || text[i - 1] == ' '))
                return text[i] == '+' ? Good : Bad;
        return null;
    }
}

/// <summary>Columna de text que pinta els resultats amb <see cref="Tone"/>.</summary>
public sealed class ToneColumn : DataGridTextColumn
{
    protected override Control GenerateElement(DataGridCell cell, object dataItem)
    {
        var element = base.GenerateElement(cell, dataItem);
        if (element is TextBlock text) Tone.SetAuto(text, true);
        return element;
    }
}
