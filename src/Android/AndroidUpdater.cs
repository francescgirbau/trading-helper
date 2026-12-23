using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Android.Provider;
using TradingHelper.Core;

namespace TradingHelper.Mobile;

/// <summary>Descarrega l'APK de GitHub i el passa a Android, que demana confirmació i comprova que la signatura sigui la mateixa.</summary>
internal sealed class AndroidUpdater(Context context) : IUpdater
{
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromMinutes(10) };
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

    public async Task InstallAsync(IProgress<int> progress)
    {
        if (_release is not { } release) return;
        if (OperatingSystem.IsAndroidVersionAtLeast(26) && !context.PackageManager!.CanRequestPackageInstalls())
        {
            context.StartActivity(new Intent(Settings.ActionManageUnknownAppSources, Android.Net.Uri.Parse("package:" + context.PackageName)).AddFlags(ActivityFlags.NewTask));
            throw new UpdateException("Activa el permís d'instal·lar aplicacions, torna aquí i prem «Instal·la-la» un altre cop.");
        }
        await Task.Run(() => DownloadAsync(release, progress));
    }

    private async Task DownloadAsync(AndroidRelease release, IProgress<int> progress)
    {
        using var response = await _http.GetAsync(UpdateFeed.DownloadUri(release), HttpCompletionOption.ResponseHeadersRead);
        response.EnsureSuccessStatusCode();
        var total = response.Content.Headers.ContentLength ?? 0;

        var installer = context.PackageManager!.PackageInstaller;
        var parameters = new PackageInstaller.SessionParams(PackageInstallMode.FullInstall);
        parameters.SetAppPackageName(context.PackageName);
        var id = installer.CreateSession(parameters);
        using var session = installer.OpenSession(id);
        try
        {
            await using (var source = await response.Content.ReadAsStreamAsync())
            await using (var target = session.OpenWrite("base.apk", 0, total > 0 ? total : -1))
            {
                var buffer = new byte[1 << 17];
                long done = 0;
                int shown = -1, read;
                while ((read = await source.ReadAsync(buffer)) > 0)
                {
                    await target.WriteAsync(buffer.AsMemory(0, read));
                    done += read;
                    if (total > 0 && (int)(done * 100 / total) is var percent && percent != shown) progress.Report(shown = percent);
                }
                session.Fsync(target);
            }
            // Android respon a InstallReceiver, i ha de poder afegir-hi dades: per això és mutable.
            var flags = PendingIntentFlags.UpdateCurrent | (OperatingSystem.IsAndroidVersionAtLeast(31) ? PendingIntentFlags.Mutable : 0);
            session.Commit(PendingIntent.GetBroadcast(context, id, new Intent(context, typeof(InstallReceiver)), flags)!.IntentSender);
        }
        catch
        {
            session.Abandon();
            throw;
        }
    }
}

/// <summary>Quan Android necessita que la persona confirmi la instal·lació, obre la seva pantalla.</summary>
[BroadcastReceiver(Exported = false)]
public class InstallReceiver : BroadcastReceiver
{
    public override void OnReceive(Context? context, Intent? intent)
    {
        if (context is null || intent is null) return;
        if (intent.GetIntExtra(PackageInstaller.ExtraStatus, -1) != (int)PackageInstallStatus.PendingUserAction) return;
#pragma warning disable CA1422 // la versió amb tipus només existeix des d'Android 13
        var confirm = intent.GetParcelableExtra(Intent.ExtraIntent) as Intent;
#pragma warning restore CA1422
        if (confirm is not null) context.StartActivity(confirm.AddFlags(ActivityFlags.NewTask));
    }
}
