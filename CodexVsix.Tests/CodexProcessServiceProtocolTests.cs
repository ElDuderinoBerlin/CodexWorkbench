using System;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using CodexVsix.Models;
using CodexVsix.Services;
using Newtonsoft.Json.Linq;
using Xunit;

namespace CodexVsix.Tests;

public sealed class CodexProcessServiceProtocolTests
{
    [Fact]
    public async Task BackgroundRateLimitsRetryAndStopWithServer()
    {
        using var lifetime = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var reads = 0;
        var updates = 0;
        Task<JToken?> ReadAsync(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            reads++;
            if (reads == 1) throw new InvalidOperationException("Temporary failure");
            if (reads == 2) return Task.FromResult<JToken?>(new JObject());
            return Task.FromResult<JToken?>(JObject.Parse(
                """{"rateLimits":{"limitId":"codex","primary":{"usedPercent":42}}}"""));
        }

        await CodexProcessService.PollRateLimitsAsync(ReadAsync, snapshot =>
        {
            updates++;
            Assert.Equal(42, (int?)snapshot["rateLimits"]?["primary"]?["usedPercent"]);
            lifetime.Cancel();
        }, TimeSpan.FromMilliseconds(10), lifetime.Token);
        Assert.Equal(3, reads);
        Assert.Equal(1, updates);
    }

    [Fact]
    [SuppressMessage("Usage", "VSTHRD003:Avoid awaiting foreign Tasks", Justification = "The simulated server uses asynchronous continuations.")]
    public async Task InterruptWaitsForTurnCompletionAfterServerAcceptsIt()
    {
        var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var interrupt = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var cancellation = CodexProcessService.InterruptTurnAndWaitAsync(_ => interrupt.Task,
            completion.Task, TimeSpan.FromSeconds(5), CancellationToken.None);
        interrupt.SetResult(true);
        Assert.False(cancellation.IsCompleted);
        completion.SetResult(true);
        Assert.True(await cancellation);
    }

    [Theory]
    [InlineData("rejected")]
    [InlineData("unanswered")]
    [InlineData("turn-still-running")]
    public async Task UnconfirmedInterruptRequiresFallback(string response)
    {
        var pending = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        Task SendAsync(CancellationToken _) => response switch
        {
            "rejected" => Task.FromException(new InvalidOperationException("rejected")),
            "unanswered" => pending.Task,
            _ => Task.CompletedTask
        };

        Assert.False(await CodexProcessService.InterruptTurnAndWaitAsync(SendAsync, pending.Task,
            TimeSpan.FromMilliseconds(50), CancellationToken.None));
    }

    [Fact]
    public async Task DisposedServiceRejectsNewExecutionBeforeResolvingTheCli()
    {
        using var service = new CodexProcessService();
        service.Dispose();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.ExecuteAsync("prompt",
            new CodexExtensionSettings(), Array.Empty<string>(), "", _ => { }, _ => { }, null, null,
            CancellationToken.None));
    }

    [Fact]
    [SuppressMessage("Usage", "VSTHRD003:Avoid awaiting foreign Tasks", Justification = "Both execution tasks are started in this test and canceled by disposal.")]
    public async Task DisposeCancelsInitializationAndAnExecutionWaitingForItsGate()
    {
        using var temp = new TemporaryDirectory();
        using var service = new CodexProcessService();
        var initializing = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        service.MissingExecutableHandler = async (_, _, token) =>
        {
            initializing.SetResult(true);
            await Task.Delay(Timeout.Infinite, token);
            return false;
        };
        var settings = new CodexExtensionSettings
        {
            CodexExecutablePath = System.IO.Path.Combine(temp.Path, "missing-codex.exe"),
            WorkingDirectory = temp.Path
        };
        Task<int> ExecuteAsync() => service.ExecuteAsync("prompt", settings, Array.Empty<string>(), "",
            _ => { }, _ => { }, null, null, CancellationToken.None);
        var first = ExecuteAsync();
        Assert.Same(initializing.Task, await Task.WhenAny(initializing.Task, Task.Delay(5000)));
        var waiting = ExecuteAsync();
        service.Dispose();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting);
    }

    [Theory]
    [InlineData("delayed-completion")]
    [InlineData("rejected")]
    [InlineData("unanswered")]
    [SuppressMessage("Usage", "VSTHRD003:Avoid awaiting foreign Tasks", Justification = "The fixture signals completion on a background protocol reader.")]
    public async Task InterruptFinishesOnlyAfterTheServerCompletesOrIsReplaced(string scenario)
    {
        using var directory = new TemporaryDirectory();
        using var process = new CodexProcessService();
        using var cancel = new CancellationTokenSource();
        var settings = CreateSimulatedServer(directory.Path, scenario);
        var ready = WaitForTurnStartAsync(process);
        var initialPid = await ReadServerPidAsync(process, settings);
        var turn = StartFixtureTurnAsync(process, settings, cancel.Token);
        if (await Task.WhenAny(ready, turn, Task.Delay(10000)) == turn) await turn;
        Assert.True(ready.IsCompleted, "The simulated server did not start a turn.");
        cancel.Cancel();
        var cancelTask = process.CancelActiveTurnAsync();

        var interruptLog = Path.Combine(directory.Path, "interrupt.log");
        await WaitForFileAsync(interruptLog);
        if (scenario == "delayed-completion")
        {
            Assert.False(turn.IsCompleted);
            Assert.False(cancelTask.IsCompleted);
            File.WriteAllText(Path.Combine(directory.Path, "release"), "");
        }
        else if (scenario == "unanswered")
        {
            Assert.False(turn.IsCompleted);
        }

        Assert.Same(cancelTask, await Task.WhenAny(cancelTask, Task.Delay(12000)));
        await cancelTask;
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => turn);
        Assert.Single(File.ReadAllLines(interruptLog));
        var finalPid = await ReadServerPidAsync(process, settings);
        if (scenario == "delayed-completion") Assert.Equal(initialPid, finalPid);
        else Assert.NotEqual(initialPid, finalPid);
    }

    [Fact]
    [SuppressMessage("Usage", "VSTHRD003:Avoid awaiting foreign Tasks", Justification = "All waits are for fixture signals and do not depend on the Visual Studio UI.")]
    public async Task DisposeTerminatesAnActiveTurnAndCancelsAQueuedTurn()
    {
        using var directory = new TemporaryDirectory();
        var diagnostics = new CodexDiagnosticLogger(Path.Combine(directory.Path, "logs"));
        diagnostics.SetEnabled(true, writeTransition: false);
        using var process = new CodexProcessService(diagnostics);
        var settings = CreateSimulatedServer(directory.Path, "unanswered");
        var ready = WaitForTurnStartAsync(process);
        var pid = await ReadServerPidAsync(process, settings);
        Assert.Contains(File.ReadLines(diagnostics.LogFilePath), line =>
        {
            var entry = JObject.Parse(line);
            return entry["event"]?.Value<string>() == "appserver.process.started"
                && entry["details"]?["supervised"]?.Value<bool>() == true;
        });
        using var server = System.Diagnostics.Process.GetProcessById(pid);
        var turn = StartFixtureTurnAsync(process, settings, CancellationToken.None);
        if (await Task.WhenAny(ready, turn, Task.Delay(10000)) == turn) await turn;
        Assert.True(ready.IsCompleted, "The simulated server did not start a turn.");
        var waiting = StartFixtureTurnAsync(process, settings, CancellationToken.None);

        process.Dispose();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => turn);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting);
        Assert.True(server.WaitForExit(3000));
    }

    private static Task<int> StartFixtureTurnAsync(CodexProcessService process, CodexExtensionSettings settings, CancellationToken token) =>
        process.ExecuteAsync("synthetic fixture", settings, Array.Empty<string>(), "", _ => { }, _ => { }, null, null, token);

    private static async Task<int> ReadServerPidAsync(CodexProcessService process, CodexExtensionSettings settings)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var result = await process.InvokeAppServerRequestAsync(settings, "fixture/pid", new JObject(), timeout.Token);
        return result!["pid"]!.Value<int>();
    }

    private static Task WaitForTurnStartAsync(CodexProcessService process)
    {
        var ready = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        process.AppServerNotificationReceived += (method, _) =>
        {
            if (method == "fixture/turn-ready") ready.TrySetResult(true);
        };
        return ready.Task;
    }

    private static async Task WaitForFileAsync(string path)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        while (!File.Exists(path)) await Task.Delay(25, timeout.Token);
    }

    [Fact]
    public async Task RuntimeStatusReportsActiveWorkerAndRedactsStartupFailure()
    {
        using var directory = new TemporaryDirectory();
        using var process = new CodexProcessService();
        Assert.Null(process.GetRuntimeStatus().ProcessId);
        var settings = CreateSimulatedServer(directory.Path, "failed-initialize");

        await Assert.ThrowsAnyAsync<InvalidOperationException>(() => ReadServerPidAsync(process, settings));
        var failed = process.GetRuntimeStatus();
        Assert.Null(failed.ProcessId);
        Assert.False(failed.Ready);
        Assert.Contains("fixture startup rejected", failed.StartupError);
        Assert.Contains("[redacted-secret]", failed.StartupError);
        Assert.DoesNotContain("sk-fixturesecret12345", failed.StartupError);

        settings.EnvironmentVariables = "CODEX_VSIX_TEST_SCENARIO=unanswered";
        var childPid = await ReadServerPidAsync(process, settings);
        var ready = process.GetRuntimeStatus();
        Assert.True(ready.Ready);
        Assert.True(ready.ProcessId > 0);
        Assert.Equal(settings.CodexExecutablePath, ready.ExecutablePath, ignoreCase: true);
        Assert.Empty(ready.StartupError);
        Assert.True(ready.Supervised);
        Assert.NotEqual(childPid, ready.ProcessId);
    }

    private static CodexExtensionSettings CreateSimulatedServer(string workspace, string scenario)
    {
        var executable = Path.Combine(workspace, "simulated-codex.ps1");
        File.WriteAllText(executable, @"
function Send($value) { [Console]::WriteLine(($value | ConvertTo-Json -Compress -Depth 10)) }
$fixture = Split-Path -Parent $PSCommandPath
while ($line = [Console]::ReadLine()) {
    $request = $line | ConvertFrom-Json
    if ($null -eq $request.id) { continue }
    $reply = @{id=$request.id;result=@{}}
    switch ($request.method) {
        'initialize' {
            if ($env:CODEX_VSIX_TEST_SCENARIO -eq 'failed-initialize') {
                Send @{id=$request.id;error=@{code=-32000;message='fixture startup rejected sk-fixturesecret12345'}}
            } else { Send $reply }
        }
        'fixture/pid' { $reply.result = @{pid=$PID}; Send $reply }
        'thread/start' { $reply.result = @{thread=@{id='fixture-thread'}}; Send $reply }
        'skills/list' { $reply.result = @{data=@()}; Send $reply }
        'turn/start' {
            $turn = @{id='fixture-turn';status='inProgress'}
            $reply.result = @{turn=$turn}; Send $reply
            Send @{method='turn/started';params=@{threadId='fixture-thread';turn=$turn}}
            Send @{method='fixture/turn-ready';params=@{}}
        }
        'turn/interrupt' {
            [IO.File]::AppendAllText((Join-Path $fixture 'interrupt.log'), ('interrupt' + [Environment]::NewLine))
            switch ($env:CODEX_VSIX_TEST_SCENARIO) {
                'delayed-completion' {
                    Send $reply
                    while (!(Test-Path -LiteralPath (Join-Path $fixture 'release'))) { Start-Sleep -Milliseconds 20 }
                    Send @{method='turn/completed';params=@{threadId='fixture-thread';turn=@{id='fixture-turn';status='interrupted'}}}
                }
                'rejected' { Send @{id=$request.id;error=@{code=-32000;message='fixture rejected interrupt'}} }
            }
        }
        default { Send $reply }
    }
}
");
        return new CodexExtensionSettings
        {
            // This fixture emulates the legacy single-client stdio protocol.
            UseSharedWorker = false,
            CodexExecutablePath = executable,
            WorkingDirectory = workspace,
            EnvironmentVariables = "CODEX_VSIX_TEST_SCENARIO=" + scenario
        };
    }

    [Fact]
    public void ScalarAppServerErrorDoesNotAttemptChildAccess()
    {
        var error = new JValue("company gateway rejected the request");

        var message = CodexProcessService.ExtractAppServerErrorMessage(error, "fallback");
        var code = CodexProcessService.ExtractAppServerErrorCode(error);

        Assert.Equal("company gateway rejected the request", message);
        Assert.Null(code);
    }

    [Fact]
    public void ObjectAppServerErrorPreservesMessageAndNumericStringCode()
    {
        var error = new JObject
        {
            ["message"] = "invalid provider response",
            ["code"] = "-32602"
        };

        var message = CodexProcessService.ExtractAppServerErrorMessage(error, "fallback");
        var code = CodexProcessService.ExtractAppServerErrorCode(error);

        Assert.Equal("invalid provider response", message);
        Assert.Equal(-32602, code);
    }

    [Fact]
    public void StructuredAppServerErrorCodeIsIgnoredInsteadOfThrowing()
    {
        var error = new JObject
        {
            ["message"] = "malformed code",
            ["code"] = new JObject { ["unexpected"] = true }
        };

        Assert.Null(CodexProcessService.ExtractAppServerErrorCode(error));
    }
}
