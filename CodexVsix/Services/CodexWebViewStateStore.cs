using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CodexVsix.Models;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace CodexVsix.Services;

[SuppressMessage("Usage", "VSTHRD003:Avoid awaiting foreign Tasks", Justification = "The write queue starts exclusively on the thread pool and does not depend on the Visual Studio UI context.")]
internal sealed class CodexWebViewStateStore
{
    internal static readonly CodexWebViewStateStore Shared = new();
    internal const string QueuedFollowUpsKey = "queued-follow-ups";
    internal const string ChatZoomFactorKey = "visual-studio-chat-zoom-factor";
    private readonly string _stateFile;
    private readonly string _mutexName;
    private readonly object _queueLock = new();
    private Dictionary<string, JToken?>? _pending;
    private Task _writeTail = Task.CompletedTask;

    public CodexWebViewStateStore() : this(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "CodexVsix", "official-webview-state.json"))
    {
    }

    internal CodexWebViewStateStore(string stateFile)
    {
        _stateFile = Path.GetFullPath(stateFile);
        _mutexName = ExtensionSettingsStore.BuildSettingsMutexName(_stateFile);
    }

    public Task<JObject> GetSnapshotAsync()
    {
        Task earlierWrites;
        lock (_queueLock) earlierWrites = _writeTail;
        return Task.Run(async () =>
        {
            await WaitForEarlierWriteAsync(earlierWrites).ConfigureAwait(false);
            return WithLock(() =>
            {
                try { return ReadState(); }
                catch (JsonException) { return new JObject(); }
                catch (IOException) { return new JObject(); }
                catch (UnauthorizedAccessException) { return new JObject(); }
            });
        });
    }

    public async Task<JToken?> GetAsync(string key) =>
        string.IsNullOrWhiteSpace(key) ? null : (await GetSnapshotAsync().ConfigureAwait(false))[key];

    internal async Task<double?> GetChatZoomFactorAsync()
    {
        var token = await GetAsync(ChatZoomFactorKey).ConfigureAwait(false);
        if (token?.Type is not (JTokenType.Integer or JTokenType.Float)) return null;
        var zoom = token.Value<double>();
        return IsValidZoom(zoom) ? zoom : null;
    }

    internal Task SetChatZoomFactorAsync(double zoom) =>
        IsValidZoom(zoom) ? SetAsync(ChatZoomFactorKey, new JValue(zoom)) : Task.CompletedTask;

    private static bool IsValidZoom(double zoom) => zoom > 0 && !double.IsInfinity(zoom);

    private static string LastConversationKey(string workspace) =>
        "visual-studio-last-chat:" + CodexProcessService.NormalizeComparablePath(workspace).ToUpperInvariant();

    internal Task RememberNewChatAsync(string workspace) =>
        string.IsNullOrWhiteSpace(workspace) ? Task.CompletedTask : SetAsync(LastConversationKey(workspace), new JValue(""));

    internal Task RememberConversationAsync(string workspace, string route)
    {
        const string prefix = "/local/";
        if (string.IsNullOrWhiteSpace(workspace) || !route.StartsWith(prefix, StringComparison.Ordinal))
            return Task.CompletedTask;

        var id = route.Substring(prefix.Length);
        if (!IsConversationId(id)) return Task.CompletedTask;
        lock (_queueLock)
        {
            return Task.WhenAll(SetAsync(LastConversationKey(workspace), new JValue(id)),
                SetAsync("visual-studio-chat-workspace:" + id, new JValue(CodexProcessService.NormalizeComparablePath(workspace))));
        }
    }

    internal async Task<string?> GetStartupConversationIdAsync(string workspace, IEnumerable<CodexThreadSummary> threads)
    {
        if (string.IsNullOrWhiteSpace(workspace)) return null;

        var state = await GetSnapshotAsync().ConfigureAwait(false);
        var saved = state[LastConversationKey(workspace)];
        if (saved == null && IsSolution(workspace) && Path.GetDirectoryName(workspace) is { } directory)
            saved = state[LastConversationKey(directory)];
        var preferredId = saved?.Type == JTokenType.String ? saved.Value<string>() : null;
        if (preferredId == "") return null;
        var eligible = threads.Where(thread => thread.CanRestoreOnStartup && IsConversationId(thread.ThreadId)
            && BelongsToWorkspace(state, workspace, thread.ThreadId));
        return eligible.FirstOrDefault(thread => thread.ThreadId == preferredId)?.ThreadId
            ?? eligible.OrderByDescending(thread => thread.UpdatedAt).FirstOrDefault()?.ThreadId;
    }

    private static bool IsSolution(string workspace) =>
        workspace.EndsWith(".sln", StringComparison.OrdinalIgnoreCase)
        || workspace.EndsWith(".slnx", StringComparison.OrdinalIgnoreCase);

    internal static bool BelongsToWorkspace(JObject state, string workspace, string? id)
    {
        var owner = state["visual-studio-chat-workspace:" + id]?.Value<string>();
        var normalized = CodexProcessService.NormalizeComparablePath(workspace);
        return string.IsNullOrEmpty(owner) || string.Equals(owner, normalized, StringComparison.OrdinalIgnoreCase)
            || (IsSolution(normalized) && string.Equals(owner, Path.GetDirectoryName(normalized), StringComparison.OrdinalIgnoreCase));
    }

    private static bool IsConversationId(string id) =>
        id.Length > 0 && id.Length <= 128 && id.All(ch => char.IsLetterOrDigit(ch) || ch == '-' || ch == '_');

    public Task SetAsync(string key, JToken? value)
    {
        if (string.IsNullOrWhiteSpace(key)) return Task.CompletedTask;
        var snapshot = value is null || value.Type == JTokenType.Null || value.Type == JTokenType.Undefined
            ? null : value.DeepClone();

        lock (_queueLock)
        {
            if (_pending is null)
            {
                var previous = _writeTail;
                var batch = new Dictionary<string, JToken?>(StringComparer.Ordinal);
                _pending = batch;
                _writeTail = Task.Run(() => PersistQueuedAsync(batch, previous));
            }

            _pending[key] = snapshot;
            return _writeTail;
        }
    }

    internal Task SetQueuedFollowUpsAsync(JObject queues, IEnumerable<string> changedConversations)
    {
        var updates = new Dictionary<string, JToken?>(StringComparer.Ordinal);
        foreach (var id in changedConversations)
        {
            if (!string.IsNullOrWhiteSpace(id))
                updates[id] = queues[id] is JArray messages && messages.Count > 0 ? messages.DeepClone() : null;
        }
        if (updates.Count == 0) return Task.CompletedTask;
        lock (_queueLock)
        {
            var previous = _writeTail;
            _pending = null;
            _writeTail = Task.Run(async () =>
            {
                await WaitForEarlierWriteAsync(previous).ConfigureAwait(false);
                WithLock(() =>
                {
                    var state = ReadState();
                    var current = state[QueuedFollowUpsKey] as JObject ?? new JObject();
                    foreach (var update in updates)
                    {
                        if (update.Value is null) current.Remove(update.Key);
                        else current[update.Key] = update.Value;
                    }
                    state[QueuedFollowUpsKey] = current;
                    SaveState(state);
                    return true;
                });
            });
            return _writeTail;
        }
    }

    private async Task PersistQueuedAsync(Dictionary<string, JToken?> batch, Task previous)
    {
        await Task.Delay(30).ConfigureAwait(false);
        lock (_queueLock)
        {
            if (ReferenceEquals(_pending, batch)) _pending = null;
        }
        await WaitForEarlierWriteAsync(previous).ConfigureAwait(false);

        WithLock(() =>
        {
            var state = ReadState();
            var changed = false;
            foreach (var change in batch)
            {
                if (change.Value is null)
                {
                    if (state.Remove(change.Key)) changed = true;
                }
                else if (!JToken.DeepEquals(state[change.Key], change.Value))
                {
                    state[change.Key] = change.Value;
                    changed = true;
                }
            }

            if (changed) SaveState(state);
            return changed;
        });
    }

    private static async Task WaitForEarlierWriteAsync(Task previous)
    {
        // A failed batch is reported to its writers. Later operations can still retry against the saved file.
        try { await previous.ConfigureAwait(false); }
        catch (Exception) when (previous.IsFaulted) { }
    }

    private T WithLock<T>(Func<T> operation)
    {
        using var mutex = new Mutex(false, _mutexName);
        try
        {
            if (!mutex.WaitOne(TimeSpan.FromSeconds(5)))
            {
                throw new TimeoutException("Timed out waiting for the WebView state file.");
            }
        }
        catch (AbandonedMutexException) { }

        try { return operation(); }
        finally { mutex.ReleaseMutex(); }
    }

    private JObject ReadState() => File.Exists(_stateFile)
        ? JObject.Parse(File.ReadAllText(_stateFile))
        : new JObject();

    private void SaveState(JObject state)
    {
        var directory = Path.GetDirectoryName(_stateFile)!;
        Directory.CreateDirectory(directory);
        var temporary = _stateFile + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temporary, state.ToString(Formatting.Indented));
            if (File.Exists(_stateFile)) File.Replace(temporary, _stateFile, null);
            else File.Move(temporary, _stateFile);
        }
        finally
        {
            try { File.Delete(temporary); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
