using System.Runtime.InteropServices;
using System.Security.Principal;
using Microsoft.Win32.SafeHandles;
using Workbench.Resources;

namespace CodexGitWorker;

internal static class WorkerJob
{
    // Keep both handles alive. A worker must never own the lifetime of a sibling
    // worker's children, even when both share one Windows CPU quota.
    private static SafeFileHandle? budget;
    private static SafeFileHandle? lifetime;
    private static FileStream? marker;
    private const uint KillOnClose = 0x2000;
    private const uint LimitPriority = 0x20;
    private const uint BelowNormal = 0x4000;
    private const uint EnableHardCap = 0x1 | 0x4;

    [StructLayout(LayoutKind.Explicit, Size = 144)]
    private struct Limits
    {
        [FieldOffset(16)] internal uint LimitFlags;
        [FieldOffset(56)] internal uint PriorityClass;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct CpuRate
    {
        internal uint Flags, Rate;
    }

    [DllImport("kernel32.dll", EntryPoint = "CreateJobObjectW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateJobObject(IntPtr attributes, string? name);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetInformationJobObject(SafeFileHandle handle, int type, ref Limits info, int length);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetInformationJobObject(SafeFileHandle handle, int type, ref CpuRate info, int length);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool AssignProcessToJobObject(SafeFileHandle handle, IntPtr process);

    internal static void Attach(bool sharedWorker)
    {
        var policy = ResourceSettings.Read();
        if (policy.Enabled)
        {
            using var user = WindowsIdentity.GetCurrent();
            var elevated = new WindowsPrincipal(user).IsInRole(WindowsBuiltInRole.Administrator);
            var name = policy.Shared && user.User != null
                ? $@"Local\WorkbenchCPU-v1-{user.User.Value}-{elevated}-{ResourceSettings.Profile}" : null;
            budget = TryBudget(name, policy.Cpu);
            if (budget == null && name != null) budget = TryBudget(null, policy.Cpu);
            ConfigureBuilds(policy);
        }

        // Nest the private cleanup job inside the CPU job. The shared listener
        // owns long-lived CLIs. Private workers already stop their CLIs on EOF.
        var lower = policy.Enabled && policy.LowPriority;
        // Random job names keep the process lists separate even if the
        // outer CPU budget is disabled or cannot be shared.
        var id = Guid.NewGuid().ToString("N");
        var handle = CreateJobObject(IntPtr.Zero, ResourceSettings.JobName(id));
        var limits = new Limits
        {
            LimitFlags = (sharedWorker ? KillOnClose : 0) | (lower ? LimitPriority : 0),
            PriorityClass = lower ? BelowNormal : 0
        };
        if (!handle.IsInvalid && SetInformationJobObject(handle, 9, ref limits, Marshal.SizeOf<Limits>()) &&
            AssignProcessToJobObject(handle, new IntPtr(-1)))
        {
            lifetime = handle;
            try
            {
                Directory.CreateDirectory(ResourceSettings.WorkerDirectory);
                marker = new FileStream(Path.Combine(ResourceSettings.WorkerDirectory, id + ".live"),
                    FileMode.CreateNew, FileAccess.Write, FileShare.Read | FileShare.Delete, 1, FileOptions.DeleteOnClose);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                // Metrics are optional. Never fail a chat if the local directory is unavailable.
            }
        }
        else
        {
            Report("worker lifetime/priority");
            handle.Dispose();
        }
    }

    private static SafeFileHandle? TryBudget(string? name, int percent)
    {
        var handle = CreateJobObject(IntPtr.Zero, name);
        var limit = new CpuRate { Flags = EnableHardCap, Rate = (uint)percent * 100 };
        if (!handle.IsInvalid && SetInformationJobObject(handle, 15, ref limit, Marshal.SizeOf<CpuRate>()) &&
            AssignProcessToJobObject(handle, new IntPtr(-1)))
            return handle;

        Report(name == null ? "private CPU budget" : "shared CPU budget");
        handle.Dispose();
        return null;
    }

    private static void Report(string feature)
    {
        var code = Marshal.GetLastWin32Error();
        Console.Error.WriteLine($"Workbench could not apply {feature} (Windows error {code}).");
    }

    // Resolve only executable files on the inherited path. Never expose a new
    // command if the user does not have the corresponding CLI installed.
    private static void ConfigureTestRunner(string subdirectory, string file, string variable)
    {
        var launcher = Path.Combine(AppContext.BaseDirectory, "test-runner", subdirectory);
        if (!File.Exists(Path.Combine(launcher, file))) return;
        var path = Environment.GetEnvironmentVariable("PATH") ?? "";
        foreach (var item in path.Split(';'))
        {
            var directory = item.Trim().Trim('"');
            if (!Path.IsPathFullyQualified(directory)) continue;
            var executable = Path.Combine(directory, file);
            if (!File.Exists(executable)) continue;
            if (directory.TrimEnd('\\').EndsWith(@"test-runner\" + subdirectory, StringComparison.OrdinalIgnoreCase)) return;
            Environment.SetEnvironmentVariable(variable, executable);
            Environment.SetEnvironmentVariable("PATH", launcher + ";" + path);
            return;
        }
    }

    private static void ConfigureBuilds(ResourceSettings policy)
    {
        // Only this worker and its descendants inherit the limits. Never let a
        // reused build or compiler process move work outside the job or capture
        // unrelated builds from the IDE. Build nodes also end with their build,
        // because the build queue recognizes a node by its parent process.
        var count = Math.Min(Environment.ProcessorCount, policy.Build);
        Environment.SetEnvironmentVariable("DOTNET_PROCESSOR_COUNT", count.ToString());
        Environment.SetEnvironmentVariable("MSBUILDDISABLENODEREUSE", "1");
        Environment.SetEnvironmentVariable("DOTNET_CLI_USE_MSBUILD_SERVER", "0");

        if (policy.SharedTests)
        {
            Environment.SetEnvironmentVariable("WorkbenchUiTestLimit", policy.Tests.ToString());
            Environment.SetEnvironmentVariable("WorkbenchUiTestDirectory", ResourceSettings.UiTestDirectory);
            ConfigureTestRunner("dotnet", "dotnet.exe", "WorkbenchDotnetHost");
            ConfigureTestRunner("vstest", "vstest.console.exe", "WorkbenchVSTestHost");
        }

        var targets = Path.Combine(AppContext.BaseDirectory, "Workbench.Resources.targets");
        if (File.Exists(targets) && string.IsNullOrEmpty(Environment.GetEnvironmentVariable("CustomAfterMicrosoftCommonTargets")))
        {
            if (policy.Queue)
            {
                Environment.SetEnvironmentVariable("WorkbenchBuildQueue", ResourceSettings.QueueDirectory);
                Environment.SetEnvironmentVariable("WorkbenchBuildJobs", policy.Jobs.ToString());
            }
            Environment.SetEnvironmentVariable("WorkbenchBuildLimit", policy.Build.ToString());
            Environment.SetEnvironmentVariable("WorkbenchUiTestLimit", policy.Tests.ToString());
            // Starting the compiler anew for every project takes most of the time of a small
            // build. The targets give this worker a compiler server of its own.
            Environment.SetEnvironmentVariable("WorkbenchBuildGroup", "Workbench" + Guid.NewGuid().ToString("N"));
            Environment.SetEnvironmentVariable("CustomAfterMicrosoftCommonTargets", targets);
        }
        else Environment.SetEnvironmentVariable("UseSharedCompilation", "false");
    }
}
