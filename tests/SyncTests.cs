using System.Net;
using System.Text.Json;
using TradingHelper.Core;
using Xunit;

namespace TradingHelper.Tests;

public class SyncTests
{
    /// <summary>Fa el mateix que src/Worker/worker.js, en memòria.</summary>
    private sealed class FakeServer : HttpMessageHandler
    {
        private readonly Dictionary<string, JsonElement> _items = [];
        public readonly Dictionary<string, byte[]> Charts = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct)
        {
            if (r.Headers.Authorization?.Parameter != Token) return new(HttpStatusCode.Unauthorized);
            var path = r.RequestUri!.AbsolutePath;
            if (path == "/sync")
            {
                foreach (var i in JsonDocument.Parse(await r.Content!.ReadAsStringAsync(ct)).RootElement.GetProperty("items").EnumerateArray())
                {
                    var key = i.GetProperty("kind").GetString() + i.GetProperty("id").GetString();
                    if (!_items.TryGetValue(key, out var old) || i.GetProperty("updated").GetInt64() > old.GetProperty("updated").GetInt64()) _items[key] = i;
                }
                return new(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(new { items = _items.Values, charts = Charts.Keys })) };
            }
            var name = path["/charts/".Length..];
            if (r.Method == HttpMethod.Put) { Charts[name] = await r.Content!.ReadAsByteArrayAsync(ct); return new(HttpStatusCode.NoContent); }
            return new(HttpStatusCode.OK) { Content = new ByteArrayContent(Charts[name]) };
        }
    }

    private const string Token = "un-secret-prou-llarg-per-provar";

    private sealed class Device
    {
        public readonly IdeaStore Store;
        public readonly InvestingNotes Notes;
        public readonly SyncClient Client;
        public readonly List<Idea> Ideas = [];

        public Device(HttpMessageHandler server, string token = Token)
        {
            var folder = Directory.CreateTempSubdirectory().FullName;
            Store = new(Path.Combine(folder, "idees.json"));
            Notes = new(Path.Combine(folder, "investing.json"));
            Client = new(new HttpClient(server), Store, Notes, Path.Combine(folder, "codi.txt"));
            Client.SetCode(new(new Uri("https://exemple.test/"), token));
        }

        public Idea Add(string symbol, long updated)
        {
            var idea = new Idea { Symbol = symbol, Date = new(2026, 12, 22), Updated = updated };
            Ideas.Add(idea);
            return idea;
        }

        public Task Sync() => Client.SyncAsync(Ideas);
    }

    [Fact]
    public async Task Ideas_charts_and_notes_reach_the_other_device()
    {
        var server = new FakeServer();
        Device pc = new(server), phone = new(server);
        var idea = pc.Add("AVGO", 0); // idea d'abans que existís la sincronització
        idea.Entry = 352;
        idea.Chart = $"{idea.Id}-5.png";
        Directory.CreateDirectory(pc.Store.ChartFolder);
        File.WriteAllBytes(pc.Store.ChartPath(idea)!, [1, 2, 3]);
        pc.Notes.Set("AVGO", new(410, "Bona", new(2026, 12, 22)));
        phone.Add("RBLX", 10);

        await pc.Sync(); await phone.Sync(); await pc.Sync();

        Assert.Equal(["AVGO", "RBLX"], pc.Ideas.Select(i => i.Symbol).Order());
        Assert.Equal(["AVGO", "RBLX"], phone.Ideas.Select(i => i.Symbol).Order());
        var copy = phone.Ideas.Single(i => i.Symbol == "AVGO");
        Assert.Equal(352, copy.Entry);
        Assert.Equal([1, 2, 3], File.ReadAllBytes(phone.Store.ChartPath(copy)!));
        Assert.Equal(410, phone.Notes.Find("AVGO")!.FairValue);
        Assert.Equal(2, phone.Store.Load().Count);
    }

    [Fact]
    public async Task Last_change_wins_and_deletions_stay_deleted()
    {
        var server = new FakeServer();
        Device pc = new(server), phone = new(server);
        var a = pc.Add("AVGO", 1);
        var b = pc.Add("RBLX", 1);
        await pc.Sync(); await phone.Sync();

        (a.Stop, a.Updated) = (330, 5);
        var onPhone = phone.Ideas.Single(i => i.Symbol == "AVGO");
        (onPhone.Stop, onPhone.StoppedOn, onPhone.Updated) = (335, new(2026, 12, 25), 9);
        phone.Ideas.RemoveAll(i => i.Symbol == "RBLX");
        phone.Store.MarkDeleted(b.Id);
        await phone.Sync(); await pc.Sync(); await phone.Sync(); await pc.Sync();

        Assert.Equal(335, Assert.Single(pc.Ideas).Stop);
        Assert.Equal(new DateOnly(2026, 12, 25), pc.Store.Load().Single().StoppedOn);
        Assert.Equal(335, Assert.Single(phone.Ideas).Stop);
    }

    [Fact]
    public async Task Preview_brings_changes_without_saving_them()
    {
        var server = new FakeServer();
        Device pc = new(server), phone = new(server);
        phone.Add("RBLX", 1);
        await phone.Sync();
        pc.Add("AVGO", 1);
        await pc.Sync();

        Assert.Equal(["AVGO", "RBLX"], (await phone.Client.PreviewAsync(phone.Store.Load())).Select(i => i.Symbol).Order());
        Assert.Equal("RBLX", Assert.Single(phone.Store.Load()).Symbol);
    }

    [Fact]
    public async Task Emptied_note_is_emptied_everywhere()
    {
        var server = new FakeServer();
        Device pc = new(server), phone = new(server);
        pc.Notes.Set("AVGO", new(410, "", new(2026, 12, 22)));
        await pc.Sync(); await phone.Sync();
        await Task.Delay(5);
        phone.Notes.Set("AVGO", new(null, "", new(2026, 12, 23)));
        await phone.Sync(); await pc.Sync();
        Assert.Null(pc.Notes.Find("AVGO"));
    }

    [Fact]
    public async Task Wrong_token_changes_nothing()
    {
        var device = new Device(new FakeServer(), "un-altre-secret-que-no-val");
        device.Add("AVGO", 1);
        Assert.Contains("codi", (await Assert.ThrowsAsync<DataException>(device.Sync)).Message);
        Assert.Single(device.Ideas);
    }

    [Fact]
    public void Code_survives_copy_and_paste()
    {
        var code = new SyncCode(new("https://exemple.test/"), Token);
        Assert.Equal(code, SyncCode.Parse($" {code.ToString()[..20]}\n{code.ToString()[20..]} "));
        Assert.Null(SyncCode.Parse("hola"));
        Assert.Null(SyncCode.Parse("TH1.%%%"));
        Assert.Null(SyncCode.Parse(new SyncCode(new("http://exemple.test/"), Token).ToString())); // sense xifrar, no
    }
}
