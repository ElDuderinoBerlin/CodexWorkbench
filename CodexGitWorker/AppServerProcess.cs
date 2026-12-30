using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace CodexGitWorker;

internal static class AppServerProcess
{
    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    internal static async Task<int> RunAsync()
    {
        using var input = new StreamReader(Console.OpenStandardInput(), Utf8);
        try
        {
            using var startup = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            if (await input.ReadLineAsync(startup.Token) is not { Length: > 0 } configuration) return 0;
            var launch = JsonSerializer.Deserialize<ServerLaunch>(configuration, JsonSerializerOptions.Web);
            if (string.IsNullOrWhiteSpace(launch?.FileName))
                throw new InvalidDataException("The Codex app-server launch configuration is missing its executable.");

            var settings = new ProcessStartInfo(launch.FileName)
            {
                Arguments = launch.Arguments ?? string.Empty,
                WorkingDirectory = Environment.CurrentDirectory,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardInputEncoding = Utf8
            };
            if (launch.Environment is not null)
            {
                foreach (var variable in launch.Environment) settings.Environment[variable.Key] = variable.Value;
            }

            using var server = Process.Start(settings) ?? throw new InvalidOperationException("The Codex app server did not start.");
            return await RelayAsync(input, server);
        }
        catch (Exception error) when (error is JsonException or IOException or UnauthorizedAccessException
            or InvalidOperationException or ArgumentException or Win32Exception or OperationCanceledException)
        {
            await Console.Error.WriteLineAsync(error.Message);
            return 1;
        }
    }

    private static async Task<int> RelayAsync(StreamReader input, Process server)
    {
        using var stopped = new CancellationTokenSource();
        var toServer = ForwardRequestsAsync(input, server.StandardInput, stopped.Token);
        var fromServer = server.StandardOutput.BaseStream.CopyToAsync(Console.OpenStandardOutput(), stopped.Token);
        var errors = server.StandardError.BaseStream.CopyToAsync(Console.OpenStandardError(), stopped.Token);
        var output = Task.WhenAll(fromServer, errors);
        var exit = server.WaitForExitAsync();
        try
        {
            var first = await Task.WhenAny(toServer, output, exit);
            if (first == toServer)
            {
                await toServer;
                return 0;
            }

            // Preserve any final replies and diagnostics when the server exits.
            await Task.WhenAll(output, exit).WaitAsync(TimeSpan.FromSeconds(2));
            return server.ExitCode;
        }
        catch (TimeoutException) { return 1; }
        finally
        {
            stopped.Cancel();
            try
            {
                if (!server.HasExited) server.Kill(entireProcessTree: true);
                await exit.WaitAsync(TimeSpan.FromSeconds(2));
            }
            catch (Exception error) when (error is InvalidOperationException or Win32Exception or TimeoutException) { }

            try { await Task.WhenAll(toServer, output).WaitAsync(TimeSpan.FromSeconds(1)); }
            catch (Exception error) when (error is IOException or OperationCanceledException or TimeoutException) { }
        }
    }

    private static async Task ForwardRequestsAsync(StreamReader input, StreamWriter output, CancellationToken cancellationToken)
    {
        output.AutoFlush = true;
        output.NewLine = "\n";
        while (await input.ReadLineAsync(cancellationToken) is { } line)
            await output.WriteLineAsync(line.AsMemory(), cancellationToken);
    }

    internal sealed record ServerLaunch(string FileName, string? Arguments, Dictionary<string, string>? Environment);
}
