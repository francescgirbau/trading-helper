using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TradingHelper.Core;

namespace TradingHelper.App.ViewModels;

/// <summary>L'avís de versió nova. No surt mai si el programa no s'ha instal·lat amb l'instal·lador.</summary>
public partial class UpdateViewModel(IUpdater? updater) : ObservableObject
{
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsAvailable))] private string? _version;
    [ObservableProperty] private string _message = "";

    public bool IsAvailable => Version is not null;

    [RelayCommand]
    private async Task Check()
    {
        if (updater is null || InstallCommand.IsRunning) return;
        try
        {
            if (await updater.CheckAsync() is not { } version || version == Version) return;
            Version = version;
            Message = $"Hi ha una versió nova, la {version}. Les teves idees es conserven.";
        }
        catch (Exception)
        {
            // Sense connexió no cal molestar: es torna a mirar més tard.
        }
    }

    [RelayCommand]
    private async Task Install()
    {
        if (updater is null) return;
        Message = "Descarregant la versió nova…";
        try
        {
            await updater.InstallAsync(new Progress<int>(p => { if (InstallCommand.IsRunning) Message = $"Descarregant la versió nova: {p} %"; }));
            Message = $"Ja tinc la versió {Version}. Accepta-la quan el sistema t'ho demani.";
        }
        catch (UpdateException e) { Message = e.Message; }
        catch (Exception) { Message = "No s'ha pogut actualitzar. Comprova la connexió i torna-ho a provar."; }
    }
}
