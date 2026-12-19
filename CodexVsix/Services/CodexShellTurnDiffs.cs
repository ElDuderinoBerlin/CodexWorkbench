using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace CodexVsix.Services;

internal sealed class CodexShellTurnDiffs : IDisposable
{
    private readonly CodexGitService _git;
    private readonly Func<string, string, CodexDiffArtifactController.PatchIndex, Task> _show;
    private readonly object _gate = new();
    private readonly List<Turn> _active = new();
    private bool _disposed;

    internal CodexShellTurnDiffs(CodexGitService git, Func<string, string, CodexDiffArtifactController.PatchIndex, Task> show)
    {
        _git = git;
        _show = show;
    }

    [SuppressMessage("Usage", "VSTHRD003:Avoid awaiting foreign Tasks", Justification = "Capture completion is signalled by the worker stream before UI presentation and uses asynchronous continuations.")]
    internal async Task<Turn?> BeginAsync(string threadId, string directory, CancellationToken cancellationToken)
    {
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        budget.CancelAfter(TimeSpan.FromSeconds(4));
        Turn? turn = null;
        var started = false;
        try
        {
            var root = await _git.ResolveGitRootAsync(directory, budget.Token).ConfigureAwait(false);
            if (root is null) return null;
            while (turn is null)
            {
                Task comparing;
                lock (_gate)
                {
                    if (_disposed) return null;
                    foreach (var stale in _active.Where(item => !item.Comparing && DateTime.UtcNow - item.Started > TimeSpan.FromHours(2)).ToArray())
                        Stop(stale);

                    var overlaps = _active.Where(item => string.Equals(item.Root, root, StringComparison.OrdinalIgnoreCase)).ToList();
                    var pending = overlaps.Where(item => item.Comparing).Select(item => item.CaptureCompleted.Task).ToArray();
                    if (pending.Length == 0)
                    {
                        foreach (var overlap in overlaps) overlap.Skip = true;
                        if (_active.Count >= 12) return null;
                        turn = new Turn(threadId, root) { Skip = overlaps.Count > 0 };
                        _active.Add(turn);
                        break;
                    }
                    comparing = Task.WhenAll(pending);
                }

                // A server-completed turn still needs to capture its final worktree.
                // Do not let the next turn modify that worktree until capture ends.
                var cancelled = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                using (cancellationToken.Register(() => cancelled.TrySetResult(true)))
                {
                    await Task.WhenAny(comparing, cancelled.Task).ConfigureAwait(false);
                    cancellationToken.ThrowIfCancellationRequested();
                }
            }

            if (!turn.Skip)
            {
                using var captureBudget = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                captureBudget.CancelAfter(TimeSpan.FromSeconds(4));
                var snapshot = await CodexGitWorkerClient.StartAsync(root, captureBudget.Token).ConfigureAwait(false);
                lock (_gate)
                {
                    if (!_active.Contains(turn) || turn.Skip) snapshot?.Dispose();
                    else turn.Snapshot = snapshot;
                }
            }

            cancellationToken.ThrowIfCancellationRequested();
            started = true;
            return turn;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested) { return null; }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
        finally
        {
            if (!started) Stop(turn);
        }
    }

    internal async Task ObserveAsync(string method, JToken? parameters)
    {
        if (method is not ("turn/started" or "item/started" or "item/completed" or "turn/completed")) return;
        if (parameters is not JObject data || data["threadId"]?.Value<string>() is not { Length: > 0 } threadId) return;
        var turnData = data["turn"] as JObject;
        if ((turnData?["id"] ?? data["turnId"])?.Value<string>() is not { Length: > 0 } turnId) return;

        Turn? state;
        CodexGitWorkerClient snapshot;
        lock (_gate)
        {
            state = _active.FirstOrDefault(item => item.ThreadId == threadId && item.Id == turnId);
            if (method == "turn/started")
            {
                if (state is null)
                {
                    var pending = _active.FirstOrDefault(item => item.ThreadId == threadId && item.Id is null);
                    if (pending is not null) pending.Id = turnId;
                }
                return;
            }
            if (state is null || state.Comparing) return;
            if (method is "item/started" or "item/completed")
            {
                if ((data["item"] as JObject)?["type"]?.Value<string>() is "commandExecution" or "command_execution")
                    state.RanShellCommand = true;
                return;
            }
            if (state.Skip || !state.RanShellCommand ||
                turnData?["status"]?.Value<string>() is not ("completed" or "interrupted") || state.Snapshot is null)
            {
                Stop(state);
                return;
            }
            state.Comparing = true;
            snapshot = state.Snapshot;
        }

        CodexDiffArtifactController.PatchIndex? patch = null;
        try
        {
            using var budget = new CancellationTokenSource(TimeSpan.FromSeconds(8));
            var diff = await snapshot.CompareAsync(budget.Token).ConfigureAwait(false);
            if (diff is null) return;
            patch = CodexDiffArtifactController.Index(diff, budget.Token);
        }
        catch (OperationCanceledException) { }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        catch (Newtonsoft.Json.JsonException) { }
        finally
        {
            lock (_gate)
            {
                state.Comparing = false;
                _active.Remove(state);
                try { snapshot.Dispose(); }
                finally { state.CaptureCompleted.TrySetResult(true); }
            }
        }
        lock (_gate)
        {
            if (_disposed || state.Skip || patch is null || patch.Paths.Count == 0) return;
        }
        await _show(threadId, state.Root, patch).ConfigureAwait(false);
    }

    internal void Stop(Turn? turn)
    {
        if (turn is null) return;
        lock (_gate)
        {
            turn.Skip = true;
            if (!turn.Comparing && _active.Remove(turn)) turn.Snapshot?.Dispose();
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
            foreach (var turn in _active.ToArray()) Stop(turn);
        }
    }

    internal sealed class Turn
    {
        internal Turn(string threadId, string root) { ThreadId = threadId; Root = root; }
        internal string ThreadId { get; }
        internal string Root { get; }
        internal DateTime Started { get; } = DateTime.UtcNow;
        internal string? Id { get; set; }
        internal CodexGitWorkerClient? Snapshot { get; set; }
        internal bool RanShellCommand { get; set; }
        internal bool Skip { get; set; }
        internal bool Comparing { get; set; }
        internal TaskCompletionSource<bool> CaptureCompleted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }
}
