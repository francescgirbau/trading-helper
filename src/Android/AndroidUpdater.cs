using Android.Content;
using Android.Content.PM;
using TradingHelper.Core;

namespace TradingHelper.Mobile;

/// <summary>Avisa de les versions noves i n'obre la descàrrega al navegador. No les instal·la: per fer-ho cal un permís que Play Protect bloqueja.</summary>
internal sealed class AndroidUpdater(Context context) : IUpdater
{
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(20) };
    private AndroidRelease? _release;

    public async Task<string?> CheckAsync()
    {
        var info = context.PackageManager!.GetPackageInfo(context.PackageName!, PackageInfoFlags.MatchDefaultOnly)!;
#pragma warning disable CA1416, CA1422 // LongVersionCode és d'Android 9 en endavant
        var installed = OperatingSystem.IsAndroidVersionAtLeast(28) ? info.LongVersionCode : info.VersionCode;
#pragma warning restore CA1416, CA1422
        _release = await new UpdateFeed(_http).LatestAndroidAsync(installed);
        return _release?.Version;
    }

    public Task<string> InstallAsync(IProgress<int> progress)
    {
        if (_release is not { } release) return Task.FromResult("");
        context.StartActivity(new Intent(Intent.ActionView, Android.Net.Uri.Parse(UpdateFeed.DownloadUri(release).AbsoluteUri)).AddFlags(ActivityFlags.NewTask));
        return Task.FromResult($"Quan s'hagi descarregat la {release.Version}, obre el fitxer per instal·lar-la.");
    }
}
