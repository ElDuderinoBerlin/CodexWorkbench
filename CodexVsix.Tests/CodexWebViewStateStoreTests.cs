using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CodexVsix.Models;
using CodexVsix.Services;
using Newtonsoft.Json.Linq;
using Xunit;

namespace CodexVsix.Tests;

public sealed class CodexWebViewStateStoreTests
{
    [Fact]
    public async Task ReopeningPrefersLastViewedConversationWithinTheWorkspace()
    {
        using var temp = new TemporaryDirectory();
        var path = Path.Combine(temp.Path, "state.json");
        var store = new CodexWebViewStateStore(path);
        var older = new CodexThreadSummary { ThreadId = "older", CanRestoreOnStartup = true };
        var newer = new CodexThreadSummary { ThreadId = "newer", CanRestoreOnStartup = true, UpdatedAt = DateTimeOffset.UtcNow };
        var threads = new[] { older, newer };
        await store.RememberConversationAsync(@"D:\First", "/local/older");
        await store.RememberConversationAsync(@"D:\Second", "/local/newer");
        await store.RememberConversationAsync(@"D:\First", "/settings");
        await store.RememberConversationAsync(@"D:\First", "/local/../invalid");

        var reopened = new CodexWebViewStateStore(path);
        Assert.Equal("older", await reopened.GetStartupConversationIdAsync(@"\\?\d:\first\", threads));
        Assert.Equal("newer", await reopened.GetStartupConversationIdAsync(@"D:\Second", threads));
        Assert.Null(await reopened.GetStartupConversationIdAsync(@"D:\Third", threads));
        older.CanRestoreOnStartup = false;
        Assert.Null(await reopened.GetStartupConversationIdAsync(@"D:\First", threads));
        Assert.Null(await reopened.GetStartupConversationIdAsync(@"D:\First", new[] { older }));
    }

    [Fact]
    public async Task SolutionsSharingADirectoryKeepSeparateSelectionsAndReadLegacyHistory()
    {
        using var temp = new TemporaryDirectory();
        var store = new CodexWebViewStateStore(Path.Combine(temp.Path, "state.json"));
        var threads = new[]
        {
            new CodexThreadSummary { ThreadId = "older", CanRestoreOnStartup = true },
            new CodexThreadSummary { ThreadId = "newer", CanRestoreOnStartup = true, UpdatedAt = DateTimeOffset.UtcNow }
        };
        await store.RememberConversationAsync(@"D:\First", "/local/older");
        Assert.Equal("older", await store.GetStartupConversationIdAsync(@"D:\First\One.sln", threads));
        await store.RememberConversationAsync(@"D:\First\One.sln", "/local/older");
        await store.RememberConversationAsync(@"D:\First\Two.slnx", "/local/newer");
        Assert.Null(await store.GetStartupConversationIdAsync(@"D:\First\Three.sln", threads));
        Assert.Equal("older", await store.GetStartupConversationIdAsync(@"D:\First\One.sln", threads));
        await store.RememberNewChatAsync(@"D:\First\One.sln");
        Assert.Null(await store.GetStartupConversationIdAsync(@"D:\First\One.sln", threads));
        Assert.Equal("newer", await store.GetStartupConversationIdAsync(@"D:\First\Two.slnx", threads));
    }

    [Fact]
    public void RecentHistoryExcludesForeignProjectsEvenWhenTheServerIgnoresCwd()
    {
        var items = new JArray(
            new JObject { ["id"] = "local", ["cwd"] = @"D:\First" },
            new JObject { ["id"] = "foreign", ["cwd"] = @"D:\Second" },
            new JObject { ["id"] = "unscoped" });
        var page = new JObject { ["data"] = items, ["threads"] = items.DeepClone() };
        CodexOfficialWebViewBridge.FilterWorkspaceThreads(page, @"\\?\d:\first\");
        Assert.Equal("local", Assert.Single(page["data"]!)["id"]?.Value<string>());
        Assert.Equal("local", Assert.Single(page["threads"]!)["id"]?.Value<string>());
    }

    [Fact]
    public void StartupExcludesOtherWorkspacesAndNonPersistentConversations()
    {
        const string workspace = @"D:\First";
        var thread = new JObject { ["cwd"] = workspace, ["source"] = "vscode" };
        Assert.True(CodexProcessService.IsRestorableThread(thread, workspace));
        Assert.False(CodexProcessService.IsRestorableThread(thread, @"D:\First\Other"));
        thread["ephemeral"] = true;
        Assert.False(CodexProcessService.IsRestorableThread(thread, workspace));
        thread["ephemeral"] = false;
        thread["archived"] = true;
        Assert.False(CodexProcessService.IsRestorableThread(thread, workspace));
        thread["archived"] = false;
        thread["source"] = new JObject { ["subAgent"] = "review" };
        Assert.False(CodexProcessService.IsRestorableThread(thread, workspace));
    }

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
