using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TradingHelper.Core;

namespace TradingHelper.App.ViewModels;

public sealed record ZoomedChart(string Title, Bitmap? Image)
{
    public bool IsOurs => Image is null;
}

/// <summary>Posició de cada pestanya, al PC i al mòbil. La primera és la que es veu en obrir el programa.</summary>
public static class Tabs
{
    public const int Market = 0, Ideas = 1, Waiting = 2, Company = 3, Discover = 4;
}

public partial class MainViewModel : ObservableObject
{
    [ObservableProperty] private int _selectedTab;
    /// <summary>La gràfica que es veu a tota la finestra, o null.</summary>
    [ObservableProperty] private ZoomedChart? _zoomed;

    public MainViewModel(IMarketData data, IdeaStore store, InvestingNotes notes, SyncClient sync, SeenAlerts seen, IUpdater? updater = null)
    {
        Update = new UpdateViewModel(updater);
        Ideas = new IdeasViewModel(data, store, notes, sync, seen, OpenCompany, ShowIdeas);
        Company = new CompanyViewModel(data, notes, Ideas.About, () => Ideas.Symbols);
        Discover = new DiscoverViewModel(data, OpenCompany);
        Market = new MarketViewModel(data, OpenSector);
    }

    public UpdateViewModel Update { get; }
    public IdeasViewModel Ideas { get; }
    public CompanyViewModel Company { get; }
    public DiscoverViewModel Discover { get; }
    public MarketViewModel Market { get; }

    partial void OnSelectedTabChanged(int value) { if (value == Tabs.Market) Market.RefreshCommand.Execute(null); }

    private void OpenSector(Sector sector)
    {
        SelectedTab = Tabs.Discover;
        _ = Discover.ShowAsync(sector);
    }

    [RelayCommand]
    private void ShowIdeas() => SelectedTab = Tabs.Ideas;

    /// <summary>Des de l'empresa, porta a «En espera» amb el símbol posat: només falta escriure per què.</summary>
    [RelayCommand]
    private void HoldCompany()
    {
        Ideas.Waiting.Symbol = Company.Symbol.Trim().TrimStart('$').ToUpperInvariant();
        SelectedTab = Tabs.Waiting;
    }

    /// <summary>Amplia la imatge que ha adjuntat l'usuari o, sense imatge, la nostra gràfica de l'empresa.</summary>
    [RelayCommand]
    private void Zoom(Bitmap? image) => Zoomed = new(image is null ? Company.Title : "Gràfica de la idea", image);

    [RelayCommand]
    private void CloseZoom() => Zoomed = null;

    /// <summary>Des de l'anàlisi, torna a «Idees» amb la idea oberta per canviar-la.</summary>
    [RelayCommand]
    private void EditIdea(SharedIdea idea)
    {
        SelectedTab = Tabs.Ideas;
        Ideas.EditCommand.Execute(idea.Row);
    }

    private void OpenCompany(string symbol)
    {
        SelectedTab = Tabs.Company;
        Company.Symbol = symbol;
        Company.AnalyzeCommand.Execute(null);
    }
}
