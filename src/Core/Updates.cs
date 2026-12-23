using System.Net;
using System.Text.Json;

namespace TradingHelper.Core;

/// <summary>Busca i instal·la versions noves. Cada sistema ho fa a la seva manera.</summary>
public interface IUpdater
{
    /// <summary>La versió nova, o null si ja es té l'última.</summary>
    Task<string?> CheckAsync();

    /// <summary>Descarrega i instal·la la versió trobada. <paramref name="progress"/> va de 0 a 100.</summary>
    Task InstallAsync(IProgress<int> progress);
}

/// <summary>L'error porta un missatge que es pot ensenyar tal qual.</summary>
public sealed class UpdateException(string message) : Exception(message);

/// <summary>El que diu <c>android.json</c>, que es publica al costat de cada APK.</summary>
public sealed record AndroidRelease(string Version, long Code, string File);

/// <summary>Les versions es publiquen a GitHub amb cada canvi que arriba a main (vegeu .github/workflows/publica.yml).</summary>
public sealed class UpdateFeed(HttpClient http)
{
    public const string Repository = "https://github.com/francescgirbau/trading-helper";

    /// <summary>L'última versió per a Android si és més nova que <paramref name="installedCode"/>.</summary>
    public async Task<AndroidRelease?> LatestAndroidAsync(long installedCode)
    {
        using var response = await http.GetAsync($"{Repository}/releases/latest/download/android.json");
        if (response.StatusCode == HttpStatusCode.NotFound) return null; // encara no s'ha publicat cap versió
        response.EnsureSuccessStatusCode();
        var release = JsonSerializer.Deserialize(await response.Content.ReadAsStringAsync(), SyncJson.Default.AndroidRelease);
        return release is { Version.Length: > 0, File.Length: > 0 } && release.Code > installedCode ? release : null;
    }

    /// <summary>L'adreça porta la versió, perquè no canviï de fitxer si se'n publica una altra mentre es descarrega.</summary>
    public static Uri DownloadUri(AndroidRelease release) =>
        new($"{Repository}/releases/download/v{Uri.EscapeDataString(release.Version)}/{Uri.EscapeDataString(release.File)}");
}
