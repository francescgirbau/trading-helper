using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace TradingHelper.Core;

public sealed record SyncItem(string Kind, string Id, long Updated, bool Deleted, string Json);
public sealed record SyncRequest(List<SyncItem> Items);
public sealed record SyncResponse(List<SyncItem> Items, List<string> Charts);

/// <summary>Adreça i secret del servidor, empaquetats en un sol codi per copiar-lo d'un dispositiu a l'altre.</summary>
public sealed record SyncCode(Uri Server, string Token)
{
    public override string ToString() => "TH1." + Convert.ToBase64String(Encoding.UTF8.GetBytes($"{Server}\n{Token}"));

    public static SyncCode? Parse(string? text)
    {
        // Els missatgers poden partir el codi en línies.
        var t = string.Concat((text ?? "").Where(c => !char.IsWhiteSpace(c)));
        if (!t.StartsWith("TH1.", StringComparison.Ordinal)) return null;
        try
        {
            var parts = Encoding.UTF8.GetString(Convert.FromBase64String(t[4..])).Split('\n');
            return parts.Length == 2 && parts[1].Length >= 20 && Uri.TryCreate(parts[0], UriKind.Absolute, out var uri)
                && (uri.Scheme == Uri.UriSchemeHttps || uri.IsLoopback) ? new(uri, parts[1]) : null;
        }
        catch (FormatException) { return null; }
    }
}

/// <summary>Deixa les mateixes idees i notes a tots els dispositius. De cada element guanya l'últim canvi.</summary>
public sealed class SyncClient(HttpClient http, IdeaStore store, InvestingNotes notes, string codePath)
{
    public SyncCode? Code { get; private set; } = File.Exists(codePath) ? SyncCode.Parse(File.ReadAllText(codePath)) : null;

    public void SetCode(SyncCode? code)
    {
        Code = code;
        if (code is null) { File.Delete(codePath); return; }
        Directory.CreateDirectory(Path.GetDirectoryName(codePath)!);
        File.WriteAllText(codePath, code.ToString());
    }

    /// <summary>Envia el que hi ha en aquest dispositiu i aplica a <paramref name="ideas"/> el que ha canviat en un altre.</summary>
    public async Task SyncAsync(List<Idea> ideas, CancellationToken ct = default)
    {
        if (Code is not { } code) return;
        var remote = await ExchangeAsync(code, ideas, ct);
        Merge(ideas, remote.Items);
        store.Save(ideas);
        await SyncChartsAsync(code, ideas, remote.Charts.ToHashSet(), ct);
    }

    /// <summary>
    /// Les idees tal com quedarien després de sincronitzar, sense desar res en aquest dispositiu. És per a la comprovació
    /// en segon pla: si hi desés, podria trepitjar el que la persona canvia en aquell moment a la pantalla.
    /// </summary>
    public async Task<List<Idea>> PreviewAsync(IEnumerable<Idea> ideas, CancellationToken ct = default)
    {
        var merged = ideas.ToList();
        if (Code is { } code) MergeIdeas(merged, store.LoadDeleted(), (await ExchangeAsync(code, merged, ct)).Items);
        return merged;
    }

    private async Task<SyncResponse> ExchangeAsync(SyncCode code, List<Idea> ideas, CancellationToken ct)
    {
        var items = ideas.Select(i => new SyncItem("idea", i.Id.ToString(), i.Updated, false, JsonSerializer.Serialize(i, StoreJson.Default.Idea)))
            .Concat(store.LoadDeleted().Select(d => new SyncItem("idea", d.Key.ToString(), d.Value, true, "{}")))
            .Concat(notes.All.Select(n => new SyncItem("investing", n.Key, n.Value.Updated, false, JsonSerializer.Serialize(n.Value, StoreJson.Default.InvestingNote))))
            .ToList();

        var body = new StringContent(JsonSerializer.Serialize(new SyncRequest(items), SyncJson.Default.SyncRequest), Encoding.UTF8, "application/json");
        using var response = await SendAsync(HttpMethod.Post, code, "sync", body, ct);
        SyncResponse? remote;
        try { remote = JsonSerializer.Deserialize(await response.Content.ReadAsStringAsync(ct), SyncJson.Default.SyncResponse); }
        catch (JsonException e) { throw new DataException("El servidor de sincronització ha enviat una resposta que no s'entén.", e); }
        if (remote?.Items is null || remote.Charts is null) throw new DataException("El servidor de sincronització ha enviat una resposta que no s'entén.");
        return remote;
    }

    private void Merge(List<Idea> ideas, List<SyncItem> items)
    {
        foreach (var item in items.Where(i => i.Kind == "investing"))
            if (JsonSerializer.Deserialize(item.Json, StoreJson.Default.InvestingNote) is { } note && item.Updated > (notes.All.GetValueOrDefault(item.Id)?.Updated ?? -1))
                notes.Put(item.Id, note);
        var deleted = store.LoadDeleted();
        MergeIdeas(ideas, deleted, items);
        store.SaveDeleted(deleted);
    }

    private static void MergeIdeas(List<Idea> ideas, Dictionary<Guid, long> deleted, List<SyncItem> items)
    {
        foreach (var item in items)
        {
            if (item.Kind != "idea" || !Guid.TryParse(item.Id, out var id)) continue;
            var at = ideas.FindIndex(i => i.Id == id);
            if (item.Deleted)
            {
                if (at >= 0 && item.Updated > ideas[at].Updated) ideas.RemoveAt(at);
                if (at < 0 || !ideas.Any(i => i.Id == id)) deleted[id] = Math.Max(item.Updated, deleted.GetValueOrDefault(id));
            }
            // Una idea esborrada aquí només torna si algú l'ha canviat després.
            else if (item.Updated > (at >= 0 ? ideas[at].Updated : deleted.GetValueOrDefault(id, -1))
                && JsonSerializer.Deserialize(item.Json, StoreJson.Default.Idea) is { } idea)
            {
                if (at >= 0) ideas[at] = idea; else ideas.Add(idea);
                deleted.Remove(id);
            }
        }
    }

    // Cada gràfica nova té un nom nou, i per això n'hi ha prou de mirar quines falten a cada banda.
    private async Task SyncChartsAsync(SyncCode code, List<Idea> ideas, HashSet<string> remote, CancellationToken ct)
    {
        foreach (var idea in ideas)
        {
            if (store.ChartPath(idea) is not { } path) continue;
            var name = Path.GetFileName(path);
            if (File.Exists(path) && !remote.Contains(name))
            {
                var bytes = await File.ReadAllBytesAsync(path, ct);
                // Una gràfica massa gran es queda en aquest dispositiu; la resta de la idea sí que se sincronitza.
                if (bytes.Length <= 1_500_000) (await SendAsync(HttpMethod.Put, code, "charts/" + name, new ByteArrayContent(bytes), ct)).Dispose();
            }
            else if (!File.Exists(path) && remote.Contains(name))
            {
                using var response = await SendAsync(HttpMethod.Get, code, "charts/" + name, null, ct);
                Directory.CreateDirectory(store.ChartFolder);
                await File.WriteAllBytesAsync(path, await response.Content.ReadAsByteArrayAsync(ct), ct);
            }
        }
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, SyncCode code, string path, HttpContent? content, CancellationToken ct)
    {
        var request = new HttpRequestMessage(method, new Uri(code.Server, path)) { Content = content };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", code.Token);
        try
        {
            var response = await http.SendAsync(request, ct);
            if (response.IsSuccessStatusCode) return response;
            var status = response.StatusCode;
            response.Dispose();
            throw new DataException(status == HttpStatusCode.Unauthorized
                ? "El codi de sincronització ja no és vàlid."
                : $"El servidor de sincronització ha respost amb un error ({(int)status}).");
        }
        catch (HttpRequestException e) { throw new DataException("No puc connectar amb el servidor de sincronització.", e); }
        catch (TaskCanceledException e) when (!ct.IsCancellationRequested) { throw new DataException("El servidor de sincronització triga massa a respondre.", e); }
    }
}
