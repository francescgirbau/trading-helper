using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TradingHelper.Core;

namespace TradingHelper.App.ViewModels;

public sealed record ZoomedChart(string Title, Bitmap? Image)
{
    public bool IsOurs => Image is null;
}

public partial class MainViewModel : ObservableObject
{
    [ObservableProperty] private int _selectedTab;
    /// <summary>La gràfica que es veu a tota la finestra, o null.</summary>
    [ObservableProperty] private ZoomedChart? _zoomed;

    public MainViewModel(IMarketData data, IdeaStore store, InvestingNotes notes, SyncClient sync, SeenAlerts seen, IUpdater? updater = null)
    {
        Update = new UpdateViewModel(updater);
        Ideas = new IdeasViewModel(data, store, notes, sync, seen, OpenCompany);
        Company = new CompanyViewModel(data, notes, Ideas.About);
        Discover = new DiscoverViewModel(data, OpenCompany);
        Market = new MarketViewModel(data, OpenSector);
    }

    public UpdateViewModel Update { get; }
    public IdeasViewModel Ideas { get; }
    public CompanyViewModel Company { get; }
    public DiscoverViewModel Discover { get; }
    public MarketViewModel Market { get; }

    partial void OnSelectedTabChanged(int value) { if (value == 3) Market.RefreshCommand.Execute(null); }

    private void OpenSector(Sector sector)
    {
        SelectedTab = 2;
        _ = Discover.ShowAsync(sector);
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
        SelectedTab = 0;
        Ideas.EditCommand.Execute(idea.Row);
    }

    private void OpenCompany(string symbol)
    {
        SelectedTab = 1;
        Company.Symbol = symbol;
        Company.AnalyzeCommand.Execute(null);
    }
}
