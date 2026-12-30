using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace CodexGitWorker;

// One authenticated loopback listener per compatible worker. Each pipe gets a separate
// native connection, including its own initialize, request ids, subscriptions and approvals.
internal sealed class SharedAppServer : IDisposable
{
    private static readonly SemaphoreSlim Startup = new(1, 1);
    private static SharedAppServer? current;
    private readonly string token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
    private readonly ConcurrentDictionary<Client, byte> clients = new();
    private readonly CancellationTokenSource lifetime = new();
    private readonly Process server;
    private readonly Task<Uri> endpoint;
    private readonly string config;

    private SharedAppServer(string config)
    {
        this.config = config;
        var launch = JsonSerializer.Deserialize<AppServerProcess.ServerLaunch>(config, JsonSerializerOptions.Web)
            ?? throw new InvalidDataException();
        var digest = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))).ToLowerInvariant();
        const string stdio = "--listen stdio://";
        if (launch.Arguments is not { } args || !args.Contains(stdio, StringComparison.Ordinal))
            throw new InvalidDataException();
        var info = new ProcessStartInfo(launch.FileName)
        {
            Arguments = args.Replace(stdio, "--listen ws://127.0.0.1:0 --ws-auth capability-token --ws-token-sha256 " + digest),
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardError = true, RedirectStandardOutput = true, RedirectStandardInput = true
        };
        if (launch.Environment != null)
            foreach (var variable in launch.Environment) info.Environment[variable.Key] = variable.Value;
        server = Process.Start(info) ?? throw new InvalidOperationException();
        _ = server.StandardOutput.BaseStream.CopyToAsync(Stream.Null);
        endpoint = ReadEndpointAsync();
        _ = PollAsync();
    }

    private async Task<Uri> ReadEndpointAsync()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (await server.StandardError.ReadLineAsync(timeout.Token) is { } line)
        {
            const string address = "ws://127.0.0.1:";
            var start = line.IndexOf(address, StringComparison.Ordinal);
            if (start < 0 || !int.TryParse(line.AsSpan(start + address.Length).Trim(), out var port) ||
                port is < 1 or > 65535) continue;
            _ = server.StandardError.BaseStream.CopyToAsync(Stream.Null, lifetime.Token);
            return new Uri(address + port);
        }
        throw new IOException("Codex did not open a shared endpoint.");
    }

    internal static async Task ServeAsync(StreamReader input, StreamWriter output)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var config = await input.ReadLineAsync(timeout.Token) ?? throw new EndOfStreamException();
        using var socket = new ClientWebSocket();
        SharedAppServer hub;
        await Startup.WaitAsync(timeout.Token);
        try
        {
            if (current != null && (current.server.HasExited || current.endpoint.IsFaulted || current.endpoint.IsCanceled))
                Stop();
            hub = current ??= new SharedAppServer(config);
            if (hub.config != config) throw new InvalidOperationException("Incompatible server settings.");
            socket.Options.SetRequestHeader("Authorization", "Bearer " + hub.token);
            socket.Options.UseDefaultCredentials = false;
            socket.Options.Proxy = null;
            await socket.ConnectAsync(await hub.endpoint, timeout.Token);
        }
        finally { Startup.Release(); }
        await output.WriteLineAsync("ready");
        await new Client(hub, socket, input, output).RelayAsync();
    }

    private sealed class Client(SharedAppServer hub, ClientWebSocket socket, StreamReader input, StreamWriter output)
    {
        private readonly SemaphoreSlim writes = new(1, 1);
        private readonly SemaphoreSlim sends = new(1, 1);
        private readonly CancellationTokenSource closed = new();

        internal async Task RelayAsync()
        {
            var requests = SendRequestsAsync();
            var replies = ReceiveAsync();
            try
            {
                if (await Task.WhenAny(requests, replies) == requests) await FinishTurnsAsync(replies);
                await await Task.WhenAny(requests, replies);
            }
            finally
            {
                hub.clients.TryRemove(this, out _);
                closed.Cancel();
                socket.Abort();
                try { await Task.WhenAll(requests, replies); } catch (Exception) when (closed.IsCancellationRequested) { }
                closed.Dispose();
            }
        }

        private async Task SendRequestsAsync()
        {
            while (await input.ReadLineAsync(closed.Token) is { } line)
            {
                NoteTurnRequest(line);
                await SendAsync(line);
                if (line.Contains("\"initialized\"", StringComparison.Ordinal))
                {
                    using var json = JsonDocument.Parse(line);
                    if (json.RootElement.TryGetProperty("method", out var method) && method.GetString() == "initialized")
                        hub.clients.TryAdd(this, 0);
                }
            }
        }

        internal async Task SendAsync(string line)
        {
            await sends.WaitAsync(closed.Token);
            try { await socket.SendAsync(Encoding.UTF8.GetBytes(line).AsMemory(), WebSocketMessageType.Text, true, closed.Token); }
            finally { sends.Release(); }
        }

        internal async Task WriteAsync(string line)
        {
            await writes.WaitAsync(closed.Token);
            try { if (!leaving) await output.WriteLineAsync(line.AsMemory(), closed.Token); }
            catch (IOException) { leaving = true; } // Keep reading until this client's turns have ended.
            finally { writes.Release(); }
        }

        // The app server outlives this connection. Turns started here must not keep
        // running unseen after Stop dropped the pipe or Visual Studio closed.
        private const string InterruptPrefix = "workbench-interrupt-";
        private readonly object turns = new();
        private readonly Dictionary<string, string> starting = new(StringComparer.Ordinal);
        private readonly Dictionary<string, string> running = new(StringComparer.Ordinal);
        private readonly TaskCompletionSource idle = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private volatile bool leaving;

        private void NoteTurnRequest(string line)
        {
            if (!line.Contains("\"turn/start\"", StringComparison.Ordinal) &&
                !line.Contains("\"review/start\"", StringComparison.Ordinal)) return;
            using var json = JsonDocument.Parse(line, new JsonDocumentOptions { MaxDepth = 512 });
            var root = json.RootElement;
            if (Text(root, "method") is not ("turn/start" or "review/start") || !root.TryGetProperty("id", out var id) ||
                !root.TryGetProperty("params", out var args) || Text(args, "threadId") is not { } thread) return;
            lock (turns) starting[id.GetRawText()] = thread;
        }

        // Returns the interrupt for a turn that only received its id after the client had left.
        private string? NoteTurnReply(string message)
        {
            lock (turns)
            {
                if (starting.Count == 0 && running.Count == 0) return null;
            }
            // Streaming notifications are frequent and never end a turn.
            if (message.Contains("\"method\"", StringComparison.Ordinal) &&
                !message.Contains("\"turn/completed\"", StringComparison.Ordinal)) return null;
            using var json = JsonDocument.Parse(message, new JsonDocumentOptions { MaxDepth = 512 });
            var root = json.RootElement;
            if (Text(root, "method") is { } method)
            {
                if (method == "turn/completed" && root.TryGetProperty("params", out var args) &&
                    args.TryGetProperty("turn", out var ended) && Text(ended, "id") is { } completed)
                {
                    lock (turns)
                    {
                        running.Remove(completed);
                        SignalIdle();
                    }
                }
                return null;
            }

            if (!root.TryGetProperty("id", out var id)) return null;
            lock (turns)
            {
                if (!starting.Remove(id.GetRawText(), out var thread)) return null;
                var started = default(string);
                if (root.TryGetProperty("result", out var result) && result.ValueKind == JsonValueKind.Object)
                {
                    thread = Text(result, "reviewThreadId") ?? thread;
                    if (result.TryGetProperty("turn", out var turn)) started = Text(turn, "id");
                }
                if (started != null) running[started] = thread;
                SignalIdle();
                return started != null && leaving ? Interrupt(started, thread) : null;
            }
        }

        private void SignalIdle()
        {
            if (leaving && starting.Count == 0 && running.Count == 0) idle.TrySetResult();
        }

        private static string Interrupt(string turnId, string threadId) => JsonSerializer.Serialize(new
        {
            id = InterruptPrefix + turnId, method = "turn/interrupt", @params = new { threadId, turnId }
        });

        private static string? Text(JsonElement obj, string key) =>
            obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(key, out var value) &&
            value.ValueKind == JsonValueKind.String ? value.GetString() : null;

        private async Task FinishTurnsAsync(Task replies)
        {
            string[] interrupts;
            lock (turns)
            {
                leaving = true;
                interrupts = running.Select(turn => Interrupt(turn.Key, turn.Value)).ToArray();
                SignalIdle();
            }
            foreach (var interrupt in interrupts) await SendAsync(interrupt);
            if (await Task.WhenAny(idle.Task, replies, Task.Delay(TimeSpan.FromSeconds(5))) == idle.Task) return;

            // The server ignored the interrupt. Without another client it can be replaced,
            // as a dedicated worker would do. Never take down turns of other windows.
            hub.clients.TryRemove(this, out _);
            await Startup.WaitAsync();
            try { if (ReferenceEquals(current, hub) && hub.clients.IsEmpty) Stop(); }
            finally { Startup.Release(); }
        }

        // Codex broadcasts thread lifecycle events to every socket, even for
        // unrelated workspaces. Only a response to this connection can establish
        // a top-level thread. Subagents inherit their parent thread's route.
        private readonly HashSet<string> threads = new(StringComparer.Ordinal);

        private bool ShouldRelay(string message)
        {
            if (!message.Contains("\"thread/", StringComparison.Ordinal) &&
                !message.Contains("\"thread\"", StringComparison.Ordinal)) return true;

            using var json = JsonDocument.Parse(message, new JsonDocumentOptions { MaxDepth = 512 });
            var root = json.RootElement;
            if (root.TryGetProperty("result", out var result) && result.ValueKind == JsonValueKind.Object &&
                result.TryGetProperty("thread", out var thread) && Field(thread, "id") is { } id)
            {
                threads.Add(id);
                return true;
            }

            if (!root.TryGetProperty("method", out var method) || method.GetString() is not { } name ||
                !name.StartsWith("thread/", StringComparison.Ordinal) || root.TryGetProperty("id", out _) ||
                !root.TryGetProperty("params", out var args) || args.ValueKind != JsonValueKind.Object)
                return true;

            if (name == "thread/started")
            {
                if (!args.TryGetProperty("thread", out var started) || Field(started, "id") is not { } key)
                    return false;
                if (threads.Contains(key)) return true;
                var spawn = Property(Property(Property(started, "source"), "subAgent"), "thread_spawn");
                var parent = Field(started, "parentThreadId") ?? Field(spawn, "parent_thread_id");
                return parent != null && threads.Contains(parent) && threads.Add(key);
            }
            if (Field(args, "threadId") is not { } target) return true;
            return name == "thread/closed" ? threads.Remove(target) : threads.Contains(target);

            static JsonElement Property(JsonElement obj, string key) =>
                obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(key, out var value) ? value : default;

            static string? Field(JsonElement obj, string key) =>
                Property(obj, key) is { ValueKind: JsonValueKind.String } value ? value.GetString() : null;
        }

        private async Task ReceiveAsync()
        {
            var chunk = new byte[32768];
            using var message = new MemoryStream();
            while (true)
            {
                var part = await socket.ReceiveAsync(chunk.AsMemory(), closed.Token);
                if (part.MessageType == WebSocketMessageType.Close) return;
                message.Write(chunk, 0, part.Count);
                if (!part.EndOfMessage) continue;
                var text = Encoding.UTF8.GetString(message.GetBuffer(), 0, checked((int)message.Length));
                message.SetLength(0);
                if (text.Contains("workbench-quota", StringComparison.Ordinal))
                {
                    using var json = JsonDocument.Parse(text);
                    if (json.RootElement.TryGetProperty("id", out var id) && id.ValueKind == JsonValueKind.String &&
                        id.GetString() == "workbench-quota")
                    {
                        if (json.RootElement.TryGetProperty("result", out var result))
                            hub.BroadcastLimits(result);
                        continue;
                    }
                }
                if (NoteTurnReply(text) is { } interrupt) await SendAsync(interrupt);
                if (text.Contains(InterruptPrefix, StringComparison.Ordinal))
                {
                    using var json = JsonDocument.Parse(text, new JsonDocumentOptions { MaxDepth = 512 });
                    if (Text(json.RootElement, "id")?.StartsWith(InterruptPrefix, StringComparison.Ordinal) == true) continue;
                }
                if (ShouldRelay(text)) await WriteAsync(text);
            }
        }
    }

    private void BroadcastLimits(JsonElement result)
    {
        var line = JsonSerializer.Serialize(new { method = "account/rateLimits/updated", @params = result });
        foreach (var client in clients.Keys) _ = PublishAsync(client);

        async Task PublishAsync(Client target)
        {
            try { await target.WriteAsync(line); }
            catch (Exception ex) when (ex is IOException or OperationCanceledException or ObjectDisposedException) { }
        }
    }

    private async Task PollAsync()
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(5));
        try
        {
            while (await timer.WaitForNextTickAsync(lifetime.Token))
            {
                if (clients.Keys.FirstOrDefault() is not { } client) continue;
                try { await client.SendAsync("""{"id":"workbench-quota","method":"account/rateLimits/read","params":{}}"""); }
                catch (Exception ex) when (ex is WebSocketException or OperationCanceledException or ObjectDisposedException) { }
            }
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
    }

    public void Dispose()
    {
        lifetime.Cancel();
        try { if (!server.HasExited) server.Kill(entireProcessTree: true); }
        catch (InvalidOperationException) { }
        server.Dispose();
        lifetime.Dispose();
    }

    internal static void Stop()
    {
        current?.Dispose();
        current = null;
    }
}
