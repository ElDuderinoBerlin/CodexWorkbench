using System.IO.Pipes;
using System.Text;

namespace CodexGitWorker;

internal static class SharedWorkerHost
{
    // One listener per compatible installation. A connection is a lease, including while idle.
    internal static async Task<int> RunAsync(string name)
    {
        if (!name.StartsWith("CodexWorkbench-", StringComparison.Ordinal) || name.Length > 96 ||
            name.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '-')) return 2;
        using var owner = new Mutex(false, @"Local\" + name, out var first);
        if (!first) return 0;
        WorkerJob.Attach(sharedWorker: true);
        using var lifetime = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var sync = new object();
        var clients = 0;
        try
        {
            while (!lifetime.IsCancellationRequested)
            {
                var pipe = new NamedPipeServerStream(name, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances,
                    PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                try { await pipe.WaitForConnectionAsync(lifetime.Token); }
                // A short-lived client may disconnect between pipe creation and
                // ConnectNamedPipe (ERROR_NO_DATA). Keep serving existing clients.
                catch (IOException ex) when ((ex.HResult & 0xffff) == 232)
                {
                    pipe.Dispose();
                    continue;
                }
                catch { pipe.Dispose(); throw; }
                lock (sync)
                {
                    if (lifetime.IsCancellationRequested) { pipe.Dispose(); break; }
                    lifetime.CancelAfter(Timeout.Infinite);
                    clients++;
                }
                _ = ServeAsync(pipe);
            }
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
        finally { SharedAppServer.Stop(); }
        return 0;

        async Task ServeAsync(NamedPipeServerStream pipe)
        {
            try
            {
                using var reader = new StreamReader(pipe, new UTF8Encoding(false));
                using var writer = new StreamWriter(pipe, new UTF8Encoding(false)) { AutoFlush = true, NewLine = "\n" };
                using var hello = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                var mode = await reader.ReadLineAsync(hello.Token);
                switch (mode)
                {
                    case "app-server":
                        await SharedAppServer.ServeAsync(reader, writer);
                        break;
                    case "follow-up-suggestion":
                        await CodexGitWorkerSuggestion.ServeAsync(reader, writer);
                        break;
                }
            }
            catch (IOException ex) when ((ex.HResult & 0xffff) is 109 or 232)
            {
                // A disconnected client has nothing left to receive.
            }
            catch (Exception ex)
            {
                // A failed client cannot bring down other sessions. Never log the payload.
                Console.Error.WriteLine(ex.GetType().Name);
            }
            finally
            {
                pipe.Dispose();
                lock (sync)
                    if (--clients == 0) lifetime.CancelAfter(TimeSpan.FromSeconds(60));
            }
        }
    }
}
