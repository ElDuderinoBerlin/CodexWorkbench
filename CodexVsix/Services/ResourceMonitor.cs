using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;
using Newtonsoft.Json.Linq;
using Workbench.Resources;

namespace CodexVsix.Services;

// Only query worker-owned jobs. Never enumerate unrelated IDE processes or
// attribute every dotnet.exe on the machine to a Workbench.
internal static class ResourceMonitor
{
    private static readonly object Gate = new();
    private static Dictionary<string, long> _totals = new();
    private static long _lastSample;
    private static JObject? _cached;

    [StructLayout(LayoutKind.Sequential)]
    private struct Accounting
    {
        internal long User, Kernel, PeriodUser, PeriodKernel;
        internal uint Faults, Processes, Active, Terminated;
    }

    [DllImport("kernel32.dll", EntryPoint = "OpenJobObjectW", CharSet = CharSet.Unicode)]
    private static extern SafeFileHandle OpenJobObject(uint access, bool inherit, string name);

    [DllImport("kernel32.dll")]
    private static extern bool QueryInformationJobObject(SafeFileHandle job, int type,
        out Accounting accounting, int size, IntPtr returned);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool QueryInformationJobObject(SafeFileHandle job, int type,
        [Out] byte[] buffer, int size, IntPtr returned);

    [DllImport("kernel32.dll")]
    private static extern bool IsProcessInJob(SafeProcessHandle process, SafeFileHandle job, out bool member);

    [DllImport("kernel32.dll")]
    private static extern SafeProcessHandle OpenProcess(uint access, bool inherit, int id);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern bool QueryFullProcessImageName(SafeProcessHandle process, uint flags, StringBuilder path, ref int length);

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryCounters
    {
        internal uint Size, Faults;
        internal UIntPtr PeakWorkingSet, WorkingSet, PeakPaged, Paged, PeakNonPaged, NonPaged, Pagefile, PeakPagefile;
    }

    [DllImport("kernel32.dll")]
    private static extern bool K32GetProcessMemoryInfo(SafeProcessHandle process, ref MemoryCounters counters, uint size);

    internal static Task<JObject> ReadAsync() => Task.Run(() =>
    {
        lock (Gate)
        {
            if (!ResourceSettings.Read().Monitor)
            {
                _totals.Clear();
                _cached = null;
                return new JObject { ["type"] = "workbench-resource-sample", ["enabled"] = false };
            }

            var now = Stopwatch.GetTimestamp();
            double elapsed = (now - _lastSample) / (double)Stopwatch.Frequency;
            if (_cached != null && elapsed < 2) return (JObject)_cached.DeepClone();
            var result = new JObject { ["type"] = "workbench-resource-sample", ["enabled"] = true };
            try
            {
                var totals = new Dictionary<string, long>();
                long delta = 0, bytes = 0;
                int hosts = 0;
                bool measured = false;
                var directory = ResourceSettings.WorkerDirectory;
                if (Directory.Exists(directory))
                {
                    foreach (var marker in Directory.EnumerateFiles(directory, "*.live"))
                    {
                        var id = Path.GetFileNameWithoutExtension(marker);
                        if (!Guid.TryParseExact(id, "N", out _)) continue;
                        using var job = OpenJobObject(4, false, ResourceSettings.JobName(id));
                        if (job.IsInvalid || !QueryInformationJobObject(job, 1, out var time, Marshal.SizeOf<Accounting>(), IntPtr.Zero)) continue;
                        var total = time.Kernel + time.User;
                        totals[id] = total;
                        if (_totals.TryGetValue(id, out var previous))
                        {
                            delta += Math.Max(0, total - previous);
                            measured = true;
                        }
                        ReadProcesses(job, time.Active, ref hosts, ref bytes);
                    }
                }
                _totals = totals;
                if (measured && elapsed > 0)
                    result["cpu"] = Math.Round(Math.Min(100, delta * 100.0 /
                        TimeSpan.TicksPerSecond / elapsed / Environment.ProcessorCount), 1);
                result["workers"] = totals.Count;
                result["hosts"] = hosts;
                result["memory"] = (long)Math.Round(bytes / 1048576.0);
                ReadQueue(result);
                var tests = ResourceSettings.UiTestDirectory;
                if (Directory.Exists(tests))
                {
                    result["uiRunning"] = Directory.GetFiles(tests, "*.active").Length;
                    result["uiWaiting"] = Directory.GetFiles(tests, "*.waiting").Length;
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                result["unavailable"] = true;
            }
            _lastSample = now;
            _cached = (JObject)result.DeepClone();
            return result;
        }
    });

    private static void ReadProcesses(SafeFileHandle job, uint active, ref int hosts, ref long bytes)
    {
        // JOBOBJECT_BASIC_PROCESS_ID_LIST has two DWORDs followed by pointer-sized PIDs.
        for (int size = (int)Math.Min(16384u, active) + 8; size <= 32768; size *= 2)
        {
            var data = new byte[8 + IntPtr.Size * size];
            if (!QueryInformationJobObject(job, 3, data, data.Length, IntPtr.Zero))
            {
                if (Marshal.GetLastWin32Error() == 234) continue;
                break;
            }
            int count = Math.Min(size, BitConverter.ToInt32(data, 4));
            for (int i = 0; i < count; i++)
            {
                // Query only the PIDs returned by this job, with limited query access.
                using var process = OpenProcess(0x1000, false, BitConverter.ToInt32(data, 8 + IntPtr.Size * i));
                if (process.IsInvalid || !IsProcessInJob(process, job, out var member) || !member) continue;
                var memory = new MemoryCounters { Size = (uint)Marshal.SizeOf<MemoryCounters>() };
                if (K32GetProcessMemoryInfo(process, ref memory, memory.Size)) bytes += (long)memory.WorkingSet.ToUInt64();
                var path = new StringBuilder(1024);
                int capacity = path.Capacity;
                if (QueryFullProcessImageName(process, 0, path, ref capacity) &&
                    path.ToString().IndexOf(@"\test-runner\", StringComparison.OrdinalIgnoreCase) < 0 &&
                    Path.GetFileNameWithoutExtension(path.ToString()).ToLowerInvariant() is
                    "dotnet" or "msbuild" or "vbcscompiler" or "testhost" or "testhost.x86" or "vstest.console") hosts++;
            }
            return;
        }
        throw new IOException("Unable to read the worker process list.");
    }

    // A long-lived host (for example dotnet run) can outlive its build.
    // Probe the build lease only under the queue lock, so this short read can
    // never block another node from joining its own build. During admission
    // the lock is busy and we use the current ticket as the snapshot.
    private static bool HasBuildLease(string file, string folder)
    {
        try
        {
            using var guard = File.Open(Path.Combine(folder, "queue.lock"), FileMode.Open, FileAccess.Read, FileShare.None);
            using var ticket = File.Open(file, FileMode.Open, FileAccess.Read, FileShare.None);
            return false;
        }
        catch (IOException ex) when ((ex.HResult & 65535) == 32) { return true; }
    }

    private static void ReadQueue(JObject result)
    {
        int running = 0, waiting = 0;
        var folder = ResourceSettings.QueueDirectory;
        if (Directory.Exists(folder))
        {
            foreach (var file in Directory.EnumerateFiles(folder, "*.ticket"))
            {
                var parts = Path.GetFileName(file).Split('.');
                if (parts.Length != 5 || !int.TryParse(parts[1], out var pid) ||
                    !long.TryParse(parts[2], out var created)) continue;
                try
                {
                    using var owner = Process.GetProcessById(pid);
                    if (owner.HasExited || owner.StartTime.ToUniversalTime().Ticks != created) continue;
                    if (parts[3] == "waiting") waiting++;
                    else if (parts[3] == "running" && HasBuildLease(file, folder)) running++;
                }
                catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or Win32Exception or FileNotFoundException) { }
            }
        }
        result["running"] = running;
        result["waiting"] = waiting;
    }
}
