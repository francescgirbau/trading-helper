using TradingHelper.Core;
using Velopack;
using Velopack.Sources;

namespace TradingHelper.Desktop;

/// <summary>Descarrega la versió nova de GitHub i torna a obrir el programa ja actualitzat.</summary>
internal sealed class WindowsUpdater(UpdateManager manager) : IUpdater
{
    private UpdateInfo? _update;

    /// <summary>Null si el programa s'executa des del codi o des d'un exe solt: no hi ha res per actualitzar.</summary>
    public static WindowsUpdater? Create()
    {
        // TRADING_HELPER_VERSIONS permet provar-ho amb versions d'una carpeta, sense publicar res.
        var folder = Environment.GetEnvironmentVariable("TRADING_HELPER_VERSIONS");
        var manager = string.IsNullOrEmpty(folder)
            ? new UpdateManager(new GithubSource(UpdateFeed.Repository, accessToken: null, prerelease: false))
            : new UpdateManager(folder);
        return manager.IsInstalled ? new(manager) : null;
    }

    public async Task<string?> CheckAsync()
    {
        _update = await manager.CheckForUpdatesAsync();
        return _update?.TargetFullRelease.Version.ToString();
    }

    public async Task<string> InstallAsync(IProgress<int> progress)
    {
        if (_update is not { } update) return "";
        await manager.DownloadUpdatesAsync(update, progress.Report);
        manager.ApplyUpdatesAndRestart(update);
        return "El programa es tornarà a obrir amb la versió nova.";
    }
}
