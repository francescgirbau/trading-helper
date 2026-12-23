using System.Net;
using TradingHelper.App.ViewModels;
using TradingHelper.Core;
using Xunit;

namespace TradingHelper.Tests;

public class UpdateTests
{
    private sealed class Server(HttpStatusCode status, string body = "") : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct) =>
            Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body) });
    }

    private sealed class FakeUpdater(Func<string?> check, Exception? failure = null) : IUpdater
    {
        public int Installed;
        public Task<string?> CheckAsync() => Task.FromResult(check());
        public Task<string> InstallAsync(IProgress<int> progress)
        {
            if (failure is not null) return Task.FromException<string>(failure);
            Installed++;
            return Task.FromResult("Obre el fitxer descarregat");
        }
    }

    [Theory, InlineData(1006, true), InlineData(1007, false), InlineData(1008, false)]
    public async Task Android_only_offers_newer_versions(long installed, bool offered)
    {
        var feed = new UpdateFeed(new HttpClient(new Server(HttpStatusCode.OK, """{"version":"0.5.7","code":1007,"file":"TradingHelper.apk"}""")));
        var release = await feed.LatestAndroidAsync(installed);
        Assert.Equal(offered, release is not null);
        if (release is not null) Assert.Equal(UpdateFeed.Repository + "/releases/download/v0.5.7/TradingHelper.apk", UpdateFeed.DownloadUri(release).ToString());
    }

    [Fact]
    public async Task No_published_version_is_not_an_error() =>
        Assert.Null(await new UpdateFeed(new HttpClient(new Server(HttpStatusCode.NotFound))).LatestAndroidAsync(1));

    [Fact]
    public async Task Notice_shows_only_when_there_is_a_new_version()
    {
        string? latest = null;
        var updater = new FakeUpdater(() => latest);
        var vm = new UpdateViewModel(updater);
        await vm.CheckCommand.ExecuteAsync(null);
        Assert.False(vm.IsAvailable);
        latest = "0.5.7";
        await vm.CheckCommand.ExecuteAsync(null);
        Assert.True(vm.IsAvailable);
        Assert.Contains("0.5.7", vm.Message);
        await vm.InstallCommand.ExecuteAsync(null);
        Assert.Equal(1, updater.Installed);
        Assert.Equal("Obre el fitxer descarregat", vm.Message);
    }

    [Fact]
    public async Task Failures_do_not_break_the_program()
    {
        var offline = new UpdateViewModel(new FakeUpdater(() => throw new HttpRequestException()));
        await offline.CheckCommand.ExecuteAsync(null);
        Assert.False(offline.IsAvailable);

        var blocked = new UpdateViewModel(new FakeUpdater(() => "9.9.9", new HttpRequestException()));
        await blocked.CheckCommand.ExecuteAsync(null);
        await blocked.InstallCommand.ExecuteAsync(null);
        Assert.Contains("torna-ho a provar", blocked.Message);
        Assert.True(blocked.IsAvailable);

        var loose = new UpdateViewModel(null);
        await loose.CheckCommand.ExecuteAsync(null);
        Assert.False(loose.IsAvailable);
    }
}
