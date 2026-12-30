using System;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;

namespace CodexVsix.Services;

// The VSIX owns a connection, never the lifetime of the shared process.
internal sealed class SharedWorkerConnection : IDisposable
{
    private readonly NamedPipeClientStream _pipe;
    internal Process Worker { get; }
    internal StreamReader Output { get; }
    internal StreamWriter Input { get; }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetNamedPipeServerProcessId(SafePipeHandle pipe, out int processId);

    private SharedWorkerConnection(NamedPipeClientStream pipe, string executable, string mode)
    {
        _pipe = pipe;
        if (!GetNamedPipeServerProcessId(pipe.SafePipeHandle, out var pid))
            throw new IOException("Cannot identify the Workbench worker.");
        Worker = Process.GetProcessById(pid);
        try
        {
            if (!string.Equals(Worker.MainModule?.FileName, executable, StringComparison.OrdinalIgnoreCase))
                throw new IOException("Unexpected Workbench pipe owner.");
            var encoding = new UTF8Encoding(false);
            Output = new StreamReader(pipe, encoding);
            Input = new StreamWriter(pipe, encoding) { AutoFlush = true, NewLine = "\n" };
            Input.WriteLine(mode);
        }
        catch
        {
            Worker.Dispose();
            throw;
        }
    }

    private static string Endpoint(string executable, string configuration)
    {
        using var user = WindowsIdentity.GetCurrent();
        using var current = Process.GetCurrentProcess();
        // Keep different installations, elevation levels, CLI profiles and credentials apart.
        var key = new StringBuilder().AppendLine(user.User?.Value).AppendLine(current.SessionId.ToString())
            .AppendLine(new WindowsPrincipal(user).IsInRole(WindowsBuiltInRole.Administrator).ToString())
            .AppendLine(executable.ToUpperInvariant()).AppendLine(typeof(SharedWorkerConnection).Assembly.FullName)
            .AppendLine(configuration);
        foreach (var name in new[] { "PATH", "USERPROFILE", "CODEX_HOME", "OPENAI_BASE_URL", "OPENAI_API_KEY",
            "CODEX_API_KEY", "CLAUDE_CONFIG_DIR", "ANTHROPIC_API_KEY", "ANTHROPIC_BASE_URL",
            "ANTHROPIC_AUTH_TOKEN", "CLAUDE_CODE_OAUTH_TOKEN" })
            key.AppendLine(Environment.GetEnvironmentVariable(name));
        using var hash = SHA256.Create();
        return "CodexWorkbench-" + BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(key.ToString()))).Replace("-", "");
    }

    internal static Task<SharedWorkerConnection> OpenAsync(string executable, string configuration, string mode,
        CancellationToken token) => Task.Run(() =>
    {
        var name = Endpoint(executable, configuration);
        var timer = Stopwatch.StartNew();
        var nextLaunch = TimeSpan.Zero;
        while (true)
        {
            token.ThrowIfCancellationRequested();
            var pipe = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous,
                TokenImpersonationLevel.Identification);
            try
            {
                pipe.Connect(150);
                return new SharedWorkerConnection(pipe, executable, mode);
            }
            catch (TimeoutException) when (timer.Elapsed < TimeSpan.FromSeconds(8))
            {
                pipe.Dispose();
                if (timer.Elapsed < nextLaunch) continue;
                using var process = Process.Start(new ProcessStartInfo(executable, "shared " + name)
                {
                    WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                    UseShellExecute = false, CreateNoWindow = true
                });
                nextLaunch = timer.Elapsed + TimeSpan.FromSeconds(2);
            }
            catch
            {
                pipe.Dispose();
                throw;
            }
        }
    }, token);

    public void Dispose()
    {
        _pipe.Dispose();
        Worker.Dispose();
    }
}
