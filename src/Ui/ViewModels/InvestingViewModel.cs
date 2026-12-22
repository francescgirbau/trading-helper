using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TradingHelper.Core;

namespace TradingHelper.App.ViewModels;

/// <summary>Fair Value i nota de salut d'una empresa, copiats a mà d'InvestingPro.</summary>
public partial class InvestingViewModel : ObservableObject
{
    private readonly InvestingNotes _notes;
    private readonly double _price;
    private readonly string _currency;

    [ObservableProperty] private string _fairValue;
    [ObservableProperty] private string _health;
    [ObservableProperty] private string _comparison = "";
    [ObservableProperty] private string _error = "";

    public InvestingViewModel(InvestingNotes notes, PriceHistory prices)
    {
        (_notes, Symbol, _price, _currency) = (notes, prices.Symbol, prices.Bars[^1].Close, prices.Currency);
        var note = notes.Find(Symbol);
        _fairValue = note?.FairValue?.ToString("0.####", Format.Catalan) ?? "";
        _health = note?.Health ?? "";
        _comparison = Compare(note, _price);
    }

    public string Symbol { get; }
    public string FairValueLabel => $"Fair Value ({_currency})";

    [RelayCommand]
    private void Save()
    {
        if (!IdeaDetailViewModel.TryRead(FairValue, out var value)) { Error = "El Fair Value ha de ser un número, per exemple 410,50."; return; }
        Error = "";
        _notes.Set(Symbol, new(value, Health.Trim(), DateOnly.FromDateTime(DateTime.Today)));
        Comparison = Compare(_notes.Find(Symbol), _price);
    }

    public static string Compare(InvestingNote? note, double price)
    {
        if (note is null) return "";
        var parts = new List<string>();
        if (note.Upside(price) is { } up)
            parts.Add($"Fair Value: {note.FairValue!.Value.ToString("N2", Format.Catalan)}, un {Format.Percent(Math.Abs(up)).TrimStart('+')} per {(up >= 0 ? "sobre" : "sota")} del preu actual.");
        if (note.Health.Length > 0) parts.Add($"Salut financera: {note.Health}.");
        return $"{string.Join(' ', parts)} Apuntat el {Format.LongDate(note.Date)}.";
    }
}
