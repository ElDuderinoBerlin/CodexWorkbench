using System.Text;
using System.Text.Json;
using CodexGitWorker;

[assembly: System.Runtime.Versioning.SupportedOSPlatform("windows")]

Console.OutputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

if (args is ["shared", var pipeName]) return await SharedWorkerHost.RunAsync(pipeName);
if (args is ["app-server"] or ["follow-up-suggestion"]) WorkerJob.Attach(sharedWorker: false);
if (args is ["app-server"]) return await AppServerProcess.RunAsync();
if (args is ["follow-up-suggestion"]) return await CodexGitWorkerSuggestion.RunAsync();
if (args.Length != 0) return 2;

try
{
    using var workspace = new WorktreeDiff(Directory.GetCurrentDirectory());
    using (var captureBudget = new CancellationTokenSource(TimeSpan.FromSeconds(4)))
    {
        if (!await workspace.CaptureAsync(captureBudget.Token)) return 0;
    }

    Console.WriteLine("ready");
    if (await Console.In.ReadLineAsync() != "compare") return 0;

    using var compareBudget = new CancellationTokenSource(TimeSpan.FromSeconds(8));
    var patch = await workspace.CompareAsync(compareBudget.Token);
    Console.WriteLine(JsonSerializer.Serialize(patch));
    return 0;
}
catch (Exception error) when (error is IOException or UnauthorizedAccessException or OperationCanceledException
    or System.ComponentModel.Win32Exception)
{
    return 1;
}
