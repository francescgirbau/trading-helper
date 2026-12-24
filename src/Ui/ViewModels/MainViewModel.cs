using CommunityToolkit.Mvvm.ComponentModel;
using TradingHelper.Core;

namespace TradingHelper.App.ViewModels;

public partial class MainViewModel : ObservableObject
{
    [ObservableProperty] private int _selectedTab;

    public MainViewModel(IMarketData data, IdeaStore store, InvestingNotes notes, SyncClient sync, SeenAlerts seen, IUpdater? updater = null)
    {
        Update = new UpdateViewModel(updater);
        Ideas = new IdeasViewModel(data, store, notes, sync, seen, OpenCompany);
        Company = new CompanyViewModel(data, notes, Ideas.About);
        Discover = new DiscoverViewModel(data, OpenCompany);
    }

    public UpdateViewModel Update { get; }
    public IdeasViewModel Ideas { get; }
    public CompanyViewModel Company { get; }
    public DiscoverViewModel Discover { get; }

    private void OpenCompany(string symbol)
    {
        SelectedTab = 1;
        Company.Symbol = symbol;
        Company.AnalyzeCommand.Execute(null);
    }
}
