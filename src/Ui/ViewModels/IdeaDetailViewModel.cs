using System.Globalization;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TradingHelper.Core;

namespace TradingHelper.App.ViewModels;

/// <summary>Gràfica i pla (entrada, stop, objectiu) de la idea triada.</summary>
public partial class IdeaDetailViewModel : ObservableObject
{
    private readonly IdeaRow _row;
    private readonly IdeaStore _store;
    private readonly Func<Task> _changed;

    [ObservableProperty] private string _author;
    [ObservableProperty] private DateTime? _date;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsWatch), nameof(EntryLabel))] private int _directionIndex;
    /// <summary>Posició a <see cref="Sides"/>.</summary>
    [ObservableProperty] private int _sideIndex;
    [ObservableProperty] private string _entry;
    [ObservableProperty] private string _stop;
    [ObservableProperty] private string _target;
    [ObservableProperty] private string _error = "";
    [ObservableProperty] private Bitmap? _chart;

    public IdeaDetailViewModel(IdeaRow row, IdeaStore store, InvestingNote? note, Func<Task> changed)
    {
        InvestingText = row.Bars is { Count: > 0 } b ? InvestingViewModel.Compare(note, b[^1].Close) : "";
        (_row, _store, _changed) = (row, store, changed);
        var idea = row.Idea;
        _author = idea.Author;
        _date = idea.Date.ToDateTime(default);
        (_entry, _stop, _target) = (Show(idea.Entry), Show(idea.Stop), Show(idea.Target));
        _directionIndex = (int)idea.Direction;
        _sideIndex = idea.WatchBelow ? 1 : 0;
        _chart = store.LoadChart(idea);
        if (_chart is null && store.ChartPath(idea) is { } path && File.Exists(path)) _error = "No puc obrir la gràfica desada.";
    }

    public static string[] Sides { get; } = ["Per sobre", "Per sota"];
    public bool IsWatch => DirectionIndex == (int)Direction.Watch;
    public string EntryLabel => IsWatch ? "Nivell" : "Entrada";
    public string Symbol => _row.Symbol;
    public string InvestingText { get; }
    public string Title => $"{_row.Symbol} · {_row.Direction.ToLowerInvariant()} · {_row.DateText}";
    public string Text => _row.Idea.Text;
    public string PlanText => _row.PlanDetail;
    public string MomentumText => _row.MomentumText;
    public string FollowText => _row.IsStopped ? "Torna a seguir" : "Deixa de seguir";
    public string EmaText => _row.Bars is { Count: > 0 } bars
        ? $"Ara: {Price(bars[^1].Close)}. EMA de 10 setmanes: {Distance(bars, 10)}. EMA de 21 setmanes: {Distance(bars, 21)}." : "";
    public string DailyText => _row.Bars is { Count: > 0 } bars
        ? $"Per sessions: {string.Join(". ", MovingAverage.Daily(bars).Select(m => $"{m.Name}: {Distance(m.Last, bars)}"))}." : "";

    public string LevelsText => _row.Bars is { Count: > 0 } bars ? LevelTexts.Describe(PriceLevels.Find(bars, 1), bars[^1].Close) : "";

    private static string Distance(IReadOnlyList<Bar> bars, int weeks) => Distance(TradePlan.WeeklyEma(bars, weeks), bars);

    private static string Distance(double? average, IReadOnlyList<Bar> bars) =>
        average is { } a ? $"{Price(a)} ({Format.Percent(a / bars[^1].Close - 1)})" : "sense dades";

    [RelayCommand]
    private void UseEma(string weeks)
    {
        if (_row.Bars is { } bars && TradePlan.WeeklyEma(bars, int.Parse(weeks, CultureInfo.InvariantCulture)) is { } ema) Entry = Show(Math.Round(ema, 2));
    }

    [RelayCommand]
    private async Task Save()
    {
        if (!TryRead(Entry, out var entry) || !TryRead(Stop, out var stop) || !TryRead(Target, out var target))
        {
            Error = "Els preus han de ser números, per exemple 351,50.";
            return;
        }
        if (Date is not { } day) { Error = "Falta la data de la idea."; return; }
        if (day.Date > DateTime.Today) { Error = "La data de la idea no pot ser del futur."; return; }
        if (TradePlan.Validate((Direction)DirectionIndex, entry, stop, target) is { } problem) { Error = problem; return; }
        Error = "";
        var idea = _row.Idea;
        (idea.Author, idea.Direction, idea.Entry, idea.Stop, idea.Target) = (Author.Trim(), (Direction)DirectionIndex, entry, stop, target);
        idea.Date = DateOnly.FromDateTime(day);
        idea.WatchBelow = SideIndex == 1;
        idea.Touch();
        await _changed();
    }

    public async Task SetChart(Bitmap image)
    {
        Directory.CreateDirectory(_store.ChartFolder);
        var previous = _store.ChartPath(_row.Idea);
        _row.Idea.Touch();
        // Cada gràfica té un nom nou: així els altres dispositius saben que ha canviat.
        _row.Idea.Chart = $"{_row.Idea.Id}-{_row.Idea.Updated}.png";
        using (var file = File.Create(_store.ChartPath(_row.Idea)!)) image.Save(file, new PngBitmapEncoderOptions());
        if (previous is not null) File.Delete(previous);
        await _changed();
    }

    private static string Price(double v) => v.ToString("N2", Format.Catalan);
    private static string Show(double? v) => v?.ToString("0.####", Format.Catalan) ?? "";

    /// <summary>Accepta 351,5 i 351.5. Amb els dos signes, l'últim és el decimal.</summary>
    internal static bool TryRead(string? text, out double? value)
    {
        value = null;
        var t = (text ?? "").Trim().TrimStart('$').Replace(" ", "");
        if (t.Length == 0) return true;
        var last = t.LastIndexOfAny([',', '.']);
        if (last >= 0) t = t[..last].Replace(",", "").Replace(".", "") + "." + t[(last + 1)..];
        if (!double.TryParse(t, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var v) || v <= 0) return false;
        value = v;
        return true;
    }
}
