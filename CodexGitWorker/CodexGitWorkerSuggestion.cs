using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace CodexGitWorker;

internal static class CodexGitWorkerSuggestion
{
    private static readonly UTF8Encoding Utf8 = new(false);

    internal static async Task<int> RunAsync()
    {
        using var input = new StreamReader(Console.OpenStandardInput(), Utf8);
        return await ServeAsync(input, Console.Out);
    }

    internal static async Task<int> ServeAsync(StreamReader input, TextWriter output)
    {
        using var budget = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        try
        {
            var line = await input.ReadLineAsync(budget.Token);
            var launch = line is null ? null : JsonSerializer.Deserialize<SuggestionLaunch>(line, JsonSerializerOptions.Web);
            if (launch is null || string.IsNullOrWhiteSpace(launch.FileName) || string.IsNullOrWhiteSpace(launch.Prompt))
                return 1;
            if (launch.TimeoutSeconds is > 0 and <= 300) budget.CancelAfter(TimeSpan.FromSeconds(launch.TimeoutSeconds.Value));

            var settings = new ProcessStartInfo(launch.FileName)
            {
                Arguments = launch.Arguments ?? string.Empty,
                WorkingDirectory = launch.WorkingDirectory ?? Environment.CurrentDirectory,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardInputEncoding = Utf8,
                StandardOutputEncoding = Utf8
            };
            if (launch.Environment is not null)
            {
                foreach (var variable in launch.Environment)
                    settings.Environment[variable.Key] = variable.Value;
            }

            using var child = Process.Start(settings);
            if (child is null) return 1;

            // EOF from the VSIX cancels the independent suggestion process.
            var parentClosed = input.ReadLineAsync(budget.Token).AsTask();
            try
            {
                var response = ReadLastMessageAsync(child.StandardOutput, budget.Token);
                var errors = child.StandardError.BaseStream.CopyToAsync(Stream.Null, budget.Token);
                var exit = child.WaitForExitAsync(budget.Token);
                await child.StandardInput.WriteAsync(launch.Prompt.AsMemory(), budget.Token);
                child.StandardInput.Close();

                var completion = Task.WhenAll(response, errors, exit);
                if (await Task.WhenAny(completion, parentClosed) != completion)
                    return 1;

                await completion;
                var text = await response;
                if (child.ExitCode != 0 || string.IsNullOrWhiteSpace(text)) return 1;
                await output.WriteLineAsync(JsonSerializer.Serialize(text));
                return 0;
            }
            finally
            {
                budget.Cancel();
                try
                {
                    if (!child.HasExited) child.Kill(entireProcessTree: true);
                    await child.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(2));
                }
                catch (Exception error) when (error is InvalidOperationException or Win32Exception or TimeoutException) { }
            }
        }
        catch (Exception error) when (error is JsonException or IOException or UnauthorizedAccessException
            or InvalidOperationException or ArgumentException or Win32Exception or OperationCanceledException)
        {
            return 1;
        }
    }

    private static async Task<string?> ReadLastMessageAsync(StreamReader reader, CancellationToken cancellationToken)
    {
        string? text = null;
        while (await reader.ReadLineAsync(cancellationToken) is { } line)
        {
            if (line.Length > 16384) continue;
            try
            {
                using var json = JsonDocument.Parse(line);
                var message = json.RootElement;
                if (message.ValueKind == JsonValueKind.Object
                    && message.TryGetProperty("type", out var type) && type.GetString() == "item.completed"
                    && message.TryGetProperty("item", out var item) && item.ValueKind == JsonValueKind.Object
                    && item.TryGetProperty("type", out var itemType) && itemType.GetString() == "agent_message"
                    && item.TryGetProperty("text", out var value) && value.ValueKind == JsonValueKind.String)
                    text = value.GetString();
            }
            catch (JsonException) { }
        }
        return text;
    }

    private sealed record SuggestionLaunch(string FileName, string? Arguments, string Prompt, Dictionary<string, string>? Environment, string? WorkingDirectory = null,
        int? TimeoutSeconds = null);
}
