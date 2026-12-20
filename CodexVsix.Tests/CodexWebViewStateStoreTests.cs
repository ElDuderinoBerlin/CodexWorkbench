using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CodexVsix.Services;
using Newtonsoft.Json.Linq;
using Xunit;

namespace CodexVsix.Tests;

public sealed class CodexWebViewStateStoreTests
{
    [Fact]
    public async Task ChatZoomSurvivesReopeningAndInvalidValuesDoNotReplaceIt()
    {
        using var temp = new TemporaryDirectory();
        var path = Path.Combine(temp.Path, "state.json");
        var store = new CodexWebViewStateStore(path);
        Assert.Null(await store.GetChatZoomFactorAsync());
        await store.SetChatZoomFactorAsync(1.25);
        await store.SetChatZoomFactorAsync(double.NaN);
        await store.SetChatZoomFactorAsync(0);
        await store.SetChatZoomFactorAsync(double.PositiveInfinity);
        var reopened = new CodexWebViewStateStore(path);
        Assert.Equal(1.25, await reopened.GetChatZoomFactorAsync());
        await reopened.SetChatZoomFactorAsync(1.0);
        Assert.Equal(1.0, await store.GetChatZoomFactorAsync());
    }

    [Fact]
    public async Task ConcurrentQueueUpdatesPreserveOtherConversations()
    {
        using var temp = new TemporaryDirectory();
        var path = Path.Combine(temp.Path, "state.json");
        var first = new CodexWebViewStateStore(path);
        var second = new CodexWebViewStateStore(path);
        await Task.WhenAll(
            first.SetQueuedFollowUpsAsync(JObject.Parse("{\"A\":[{\"id\":\"a\"}]}"), new[] { "A" }),
            second.SetQueuedFollowUpsAsync(JObject.Parse("{\"B\":[{\"id\":\"b\"}]}"), new[] { "B" }));
        var loaded = new CodexWebViewStateStore(path);
        var queues = Assert.IsType<JObject>(await loaded.GetAsync(CodexWebViewStateStore.QueuedFollowUpsKey));
        Assert.Equal(2, queues.Count);
        await Task.WhenAll(
            first.SetQueuedFollowUpsAsync(new JObject(), new[] { "A" }),
            second.SetQueuedFollowUpsAsync(JObject.Parse("{\"B\":[{\"id\":\"new\"}]}"), new[] { "B" }));
        queues = Assert.IsType<JObject>(await loaded.GetAsync(CodexWebViewStateStore.QueuedFollowUpsKey));
        Assert.Null(queues["A"]);
        Assert.Equal("new", queues["B"]?[0]?["id"]?.Value<string>());
    }

    [Fact]
    public async Task ConcurrentStoresPreserveChangesToDifferentKeys()
    {
        using var temp = new TemporaryDirectory();
        var path = Path.Combine(temp.Path, "state.json");
        var chat = new CodexWebViewStateStore(path);
        var settings = new CodexWebViewStateStore(path);
        Assert.Empty(await chat.GetSnapshotAsync());
        Assert.Empty(await settings.GetSnapshotAsync());

        await Task.WhenAll(
            chat.SetAsync("pinnedThreadIds", new JArray("thread")),
            settings.SetAsync("preferredOpenTarget", new JValue("editor")));

        Assert.Equal("thread", (await settings.GetAsync("pinnedThreadIds"))?[0]?.Value<string>());
        Assert.Equal("editor", (await chat.GetAsync("preferredOpenTarget"))?.Value<string>());
    }

    [Fact]
    public async Task FailedReplacementPreservesTheLastPersistedState()
    {
        using var temp = new TemporaryDirectory();
        var path = Path.Combine(temp.Path, "state.json");
        var store = new CodexWebViewStateStore(path);
        await store.SetAsync("existing", new JValue("valid"));
        using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            await Assert.ThrowsAnyAsync<IOException>(() => store.SetAsync("new", new JValue(true)));
        }

        Assert.Equal("valid", (await store.GetAsync("existing"))?.Value<string>());
        Assert.Null(await store.GetAsync("new"));
        Assert.Single(Directory.GetFiles(temp.Path));
        await store.SetAsync("new", new JValue(true));
        Assert.True((await store.GetAsync("new"))?.Value<bool>());
    }

    [Fact]
    public async Task QueuedWritesAreVisibleToReadersAndIdenticalValuesLeaveTheFileUntouched()
    {
        using var temp = new TemporaryDirectory();
        var path = Path.Combine(temp.Path, "state.json");
        var store = new CodexWebViewStateStore(path);
        var writes = Enumerable.Range(0, 100)
            .Select(i => store.SetAsync("state-" + i, new JValue(i))).ToArray();
        var last = store.SetAsync("state-0", new JValue(42));
        var snapshot = await store.GetSnapshotAsync();
        Assert.Equal(100, snapshot.Count);
        Assert.Equal(42, snapshot["state-0"]?.Value<int>());
        await Task.WhenAll(writes.Append(last));

        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddDays(-2));
        var timestamp = File.GetLastWriteTimeUtc(path);
        await Task.WhenAll(store.SetAsync("state-0", new JValue(42)), store.SetAsync("absent", JValue.CreateNull()));
        Assert.Equal(timestamp, File.GetLastWriteTimeUtc(path));
    }
}
