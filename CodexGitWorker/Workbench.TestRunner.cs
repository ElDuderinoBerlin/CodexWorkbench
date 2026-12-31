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
        string arguments = raw.Substring(offset).TrimStart(' ', '\t');
        if (!console) arguments = LimitBuildNodes(args, arguments);
        var start = new ProcessStartInfo(host, arguments) { UseShellExecute = false };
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

    // The SDK uses DOTNET_PROCESSOR_COUNT unless an explicit MSBuild option
    // overrides it. Edit only that token. Keep filters, properties, quoting,
    // paths and all arguments following "--" byte for byte.
    private static string LimitBuildNodes(string[] args, string original)
    {
        int limit;
        if (args.Length < 2 || !int.TryParse(Environment.GetEnvironmentVariable("WorkbenchBuildLimit"), out limit)
            || limit < 1 || limit > 64) return original;
        switch (args[0].ToLowerInvariant())
        {
            case "build": case "msbuild": case "test": case "publish": case "pack":
                break;
            default: return original;
        }

        int offset = 0;
        for (int i = 0; i < args.Length && args[i] != "--"; i++)
        {
            while (offset < original.Length && (original[offset] == ' ' || original[offset] == '\t')) offset++;
            int start = offset, slashes = 0;
            bool quoted = false;
            while (offset < original.Length)
            {
                char c = original[offset];
                if (!quoted && (c == ' ' || c == '\t')) break;
                if (c == '"' && slashes % 2 == 0) quoted = !quoted;
                slashes = c == '\\' ? slashes + 1 : 0;
                offset++;
            }
            string option = args[i];
            int colon = option.IndexOf(':');
            if (colon < 2 || (option[0] != '-' && option[0] != '/')) continue;
            string name = option.Substring(1, colon - 1);
            if (!name.Equals("m", StringComparison.OrdinalIgnoreCase) &&
                !name.Equals("maxcpucount", StringComparison.OrdinalIgnoreCase)) continue;
            int requested;
            if (!int.TryParse(option.Substring(colon + 1), out requested) || requested <= limit ||
                original.Substring(start, offset - start).Trim('"') != option) continue;
            Console.Error.WriteLine("Workbench: limiting MSBuild to {0} nodes.", limit);
            return original.Substring(0, start) + "-m:" + limit + original.Substring(offset);
        }
        return original;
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
