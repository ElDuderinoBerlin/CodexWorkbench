// Built as a small console application beside the worker. Only the worker's
// child PATH includes it, so IDE builds and independent shells are unaffected.
using System;
using System.Diagnostics;
using System.IO;

internal static class WorkbenchTestRunner
{
    private static int Main(string[] args)
    {
        bool console = string.Equals(Path.GetFileName(typeof(WorkbenchTestRunner).Assembly.Location),
            "vstest.console.exe", StringComparison.OrdinalIgnoreCase);
        var host = Environment.GetEnvironmentVariable(console ? "WorkbenchVSTestHost" : "WorkbenchDotnetHost");
        if (string.IsNullOrEmpty(host) || !Path.IsPathRooted(host) || !File.Exists(host) ||
            string.Equals(host, typeof(WorkbenchTestRunner).Assembly.Location, StringComparison.OrdinalIgnoreCase))
        {
            Console.Error.WriteLine("Workbench: original test or .NET host unavailable.");
            return 1;
        }

        // Preserve the original quoting, stdin/out/err, working directory and exit code.
        // Never reconstruct the command with a shell.
        var raw = Environment.CommandLine;
        bool quoted = false;
        int offset = 0;
        while (offset < raw.Length)
        {
            char current = raw[offset];
            if (current == '"') quoted = !quoted;
            else if (!quoted && (current == ' ' || current == '\t')) break;
            offset++;
        }
        var start = new ProcessStartInfo(host, raw.Substring(offset).TrimStart(' ', '\t')) { UseShellExecute = false };
        // Inherit the worker's hidden console and redirected handles. Creating a
        // new console here also discards stdout for callers reading a pipe.
        FileStream lease = null;
        try
        {
            int limit;
            if (IsDesktopTest(args, console) && int.TryParse(Environment.GetEnvironmentVariable("WorkbenchUiTestLimit"), out limit))
            {
                lease = WorkbenchGuiTests.Enter(Environment.GetEnvironmentVariable("WorkbenchUiTestDirectory"), limit,
                    () => false, () => Console.Error.WriteLine("Workbench: waiting for a shared GUI test slot..."));
            }
            using (var child = Process.Start(start))
            {
                child.WaitForExit();
                return child.ExitCode;
            }
        }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is System.ComponentModel.Win32Exception)
        {
            Console.Error.WriteLine("Workbench: " + ex.Message);
            return 1;
        }
        finally { if (lease != null) lease.Dispose(); }
    }

    private static bool IsDesktopTest(string[] args, bool console)
    {
        if (args.Length == 0) return false;
        bool direct = console || args[0].Equals("vstest", StringComparison.OrdinalIgnoreCase);
        if (!direct && !args[0].Equals("test", StringComparison.OrdinalIgnoreCase)) return false;

        // Project and solution invocations are admitted by Workbench.Resources.targets.
        // A DLL invocation bypasses MSBuild. Check the runtime shared framework rather
        // than relying on a particular naming convention for test assemblies.
        for (int i = console ? 0 : 1; i < args.Length; i++)
        {
            string arg = args[i];
            if (arg == "--") break;
            if (arg.StartsWith("-", StringComparison.Ordinal)) continue;
            if (!direct && (arg.EndsWith("proj", StringComparison.OrdinalIgnoreCase) ||
                arg.EndsWith(".sln", StringComparison.OrdinalIgnoreCase) ||
                arg.EndsWith(".slnx", StringComparison.OrdinalIgnoreCase))) return false;
            if (!arg.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) &&
                !arg.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) continue;
            if (arg.IndexOfAny(new[] { '*', '?' }) >= 0) return direct;
            if (!File.Exists(arg)) continue;
            string config = Path.ChangeExtension(arg, ".runtimeconfig.json");
            // Framework test assemblies often have no runtimeconfig. Schedule them
            // conservatively, while plain .NET Core tests can run in parallel.
            if (!File.Exists(config) || File.ReadAllText(config).IndexOf("Microsoft.WindowsDesktop.App", StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
        }
        return false;
    }
}
