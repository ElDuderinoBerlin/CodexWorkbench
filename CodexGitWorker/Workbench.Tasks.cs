// Compiled into Workbench.Tasks.dll, which MSBuild loads into the builds of a limited worker.
// Without the library, Workbench.Resources.targets compiles this file in every build process.
// Use only what both the .NET Framework and the .NET version of MSBuild provide.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
#if !WORKBENCH_LAUNCHER
using Microsoft.Build.Framework;

public sealed class WorkbenchQueue : Microsoft.Build.Utilities.Task, ICancelableTask
{
    [Required] public string Folder { get; set; }
    [Required] public int Limit { get; set; }
    // A shell-launched sub-build can wait on its own parent. Direct MSBuild
    // worker nodes are part of the original invocation, not nested builds.
    private bool nested;
    private volatile bool canceled;
    public void Cancel() { canceled = true; }

    public override bool Execute()
    {
        if (Limit < 1) return true;
        var engine = (IBuildEngine4)BuildEngine;
        const RegisteredTaskObjectLifetime scope = RegisteredTaskObjectLifetime.Build;
        string key = "WorkbenchQueue:" + Folder;
        if (engine.GetRegisteredTaskObject(key, scope) != null) return true;
        try { return Wait(engine, key, scope); }
        // The queue keeps the computer responsive. A sandboxed command may not be allowed to
        // write to the profile of the user, and that must not fail its build.
        catch (IOException ex) { return Skip(ex); }
        catch (UnauthorizedAccessException ex) { return Skip(ex); }
        catch (System.ComponentModel.Win32Exception ex) { return Skip(ex); }
    }

    private bool Skip(Exception error)
    {
        Log.LogMessage(MessageImportance.Normal, "Workbench: building without the queue. {0}", error.Message);
        return true;
    }

    private bool Wait(IBuildEngine4 engine, string key, RegisteredTaskObjectLifetime scope)
    {
        Directory.CreateDirectory(Folder);
        var owner = FindOwner();
        bool reported = false;
        while (!canceled)
        {
            using (var guard = TryEnter())
            {
                var lease = guard == null ? null : Admit(owner);
                if (lease != null)
                {
                    engine.RegisterTaskObject(key, lease, scope, false);
                    if (nested) engine.RegisterTaskObject(key + ":nested", true, scope, false);
                    return true;
                }
            }
            if (!reported) Log.LogMessage(MessageImportance.High, "Workbench: waiting for a build slot...");
            reported = true;
            Thread.Sleep(200);
        }
        return false;
    }

    private FileStream TryEnter()
    {
        try { return File.Open(Path.Combine(Folder, "queue.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
        catch (IOException ex) when ((ex.HResult & 65535) == 32) { return null; }
    }

    // Only the process ID and creation time are stored. No command, solution
    // path or project data. Reclaim stale tickets even after a forced exit.
    private FileStream Admit(string owner)
    {
        int running = 0;
        var waiting = new List<string>();
        string mine = null;
        foreach (var path in Directory.GetFiles(Folder, "*.ticket"))
        {
            var parts = Path.GetFileName(path).Split('.');
            if (parts.Length != 5) continue;
            var id = parts[1] + "." + parts[2];
            if (!Alive(parts[1], parts[2]))
            {
                // A child node can briefly retain the lease after its owner exits.
                if (!Held(path)) File.Delete(path);
                continue;
            }
            if (parts[3] == "running")
            {
                // Build-scoped handles also release the queue when the host
                // remains alive after the build (for example dotnet run).
                if (!Held(path)) { File.Delete(path); continue; }
                if (id == owner) return File.OpenRead(path);
                running++;
            }
            else if (parts[3] == "waiting")
            {
                if (id == owner) mine = path;
                waiting.Add(path);
            }
        }
        if (mine == null)
        {
            string order = Stopwatch.GetTimestamp().ToString("D20", CultureInfo.InvariantCulture);
            mine = Path.Combine(Folder, order + "." + owner + ".waiting.ticket");
            using (File.Create(mine)) { }
            waiting.Add(mine);
        }
        waiting.Sort(StringComparer.Ordinal);
        if (running + waiting.IndexOf(mine) >= Limit) return null;
        var active = mine.Substring(0, mine.Length - ".waiting.ticket".Length) + ".running.ticket";
        File.Move(mine, active);
        return File.OpenRead(active);
    }

    private static bool Held(string path)
    {
        try
        {
            using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None)) { }
            return false;
        }
        catch (IOException ex) when ((ex.HResult & 65535) == 32) { return true; }
    }

    private static bool Alive(string pid, string ticks)
    {
        int id;
        if (!int.TryParse(pid, out id)) return false;
        try
        {
            using (var process = Process.GetProcessById(id))
                return !process.HasExited && Stamp(process) == ticks;
        }
        catch (ArgumentException) { return false; }
        catch (InvalidOperationException) { return false; }
        catch (System.ComponentModel.Win32Exception) { return false; }
    }

    private static string Stamp(Process process)
    {
        return process.StartTime.ToUniversalTime().Ticks.ToString(CultureInfo.InvariantCulture);
    }

    // Worker nodes use the parent MSBuild/dotnet invocation. A nested build
    // through an Exec shell can also join an ancestor that already has a ticket.
    private string FindOwner()
    {
        var parents = new Dictionary<int, int>();
        var snapshot = CreateToolhelp32Snapshot(2, 0);
        if (snapshot == new IntPtr(-1)) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        try
        {
            var row = new Entry { Size = (uint)Marshal.SizeOf(typeof(Entry)) };
            if (Process32FirstW(snapshot, ref row))
                do { parents[row.Id] = row.Parent; } while (Process32NextW(snapshot, ref row));
        }
        finally { CloseHandle(snapshot); }

        using (var current = Process.GetCurrentProcess())
        {
            int id = current.Id;
            var created = current.StartTime;
            string owner = id + "." + Stamp(current);
            bool direct = true;
            for (int i = 0; i < 32 && parents.TryGetValue(id, out id) && id > 0; i++)
            {
                try
                {
                    using (var parent = Process.GetProcessById(id))
                    {
                        if (parent.StartTime > created) break;
                        created = parent.StartTime;
                        string name = parent.ProcessName.ToLowerInvariant();
                        if (name == "codexgitworker" || name == "claudeworker" || name == "devenv") break;
                        direct &= name == "msbuild" || name == "dotnet";
                        string candidate = id + "." + Stamp(parent);
                        if (direct || Directory.GetFiles(Folder, "*." + candidate + ".running.ticket").Length > 0)
                        {
                            owner = candidate;
                            nested = !direct;
                        }
                    }
                }
                catch (ArgumentException) { break; }
                catch (InvalidOperationException) { break; }
                catch (System.ComponentModel.Win32Exception) { break; }
            }
            return owner;
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct Entry
    {
        public uint Size, Usage;
        public int Id;
        public UIntPtr Heap;
        public uint Module, Threads;
        public int Parent, Priority;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Name;
    }

    [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr CreateToolhelp32Snapshot(uint flags, uint id);
    [DllImport("kernel32.dll")] static extern bool Process32FirstW(IntPtr handle, ref Entry row);
    [DllImport("kernel32.dll")] static extern bool Process32NextW(IntPtr handle, ref Entry row);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
}

public sealed class WorkbenchSlot : Microsoft.Build.Utilities.Task, ICancelableTask
{
    [Required] public string Kind { get; set; }
    [Required] public string Project { get; set; }
    public int Limit { get; set; }
    public int Minutes { get; set; }
    public string Queue { get; set; }
    public int Jobs { get; set; }
    public int Nodes { get; set; }
    public bool Release { get; set; }
    public string Folder { get; set; }
    public string Solution { get; set; }
    private volatile bool canceled;
    public void Cancel() { canceled = true; }

    // Slots keep the computer responsive. No problem with a slot may fail a build.
    public override bool Execute()
    {
        var engine = (IBuildEngine4)BuildEngine;
        const RegisteredTaskObjectLifetime scope = RegisteredTaskObjectLifetime.Build;
        // A node runs one compilation or test project at a time. A slot that it still
        // holds belongs to a project that failed, and the next project takes it over.
        string key = "WorkbenchSlot:" + Kind;
        if (Release)
        {
            var lease = engine.UnregisterTaskObject(key, scope) as IDisposable;
            if (lease != null) lease.Dispose();
            return true;
        }
        if (Limit < 1 || engine.GetRegisteredTaskObject(key, scope) != null) return true;
        try
        {
            // Do not block a nested build on a compiler slot held by its
            // parent. A single queued build already bounded by MSBuild needs
            // no second scheduling layer around CoreCompile either.
            if (Kind == "build" && !string.IsNullOrEmpty(Queue))
            {
                string ticket = "WorkbenchQueue:" + Queue;
                if (engine.GetRegisteredTaskObject(ticket, scope) != null &&
                    ((Jobs == 1 && Nodes > 0 && Nodes <= Limit) ||
                     engine.GetRegisteredTaskObject(ticket + ":nested", scope) != null)) return true;
            }
            var directory = Environment.GetEnvironmentVariable("WorkbenchUiTestDirectory");
            var slot = Kind == "tests" && !string.IsNullOrEmpty(directory)
                ? WorkbenchGuiTests.Enter(directory, Limit, () => canceled,
                    () => Log.LogMessage(MessageImportance.High, "Workbench: waiting for a shared GUI test slot..."))
                : Wait();
            // Build-scoped disposal covers failed targets, OS handle cleanup
            // covers killed nodes. An empty lock file never holds a slot.
            if (slot != null) engine.RegisterTaskObject(key, slot, scope, false);
        }
        catch (IOException ex) { Skip(ex); }
        // A sandboxed command may not be allowed to write to the profile of the user.
        catch (UnauthorizedAccessException ex) { Skip(ex); }
        return !canceled;
    }

    private void Skip(Exception error)
    {
        Log.LogMessage(MessageImportance.Normal, "Workbench: continuing without a {0} slot. {1}", Kind, error.Message);
    }

    private FileStream Wait()
    {
        string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                                   "WorkbenchVS", "slots", Kind == "tests" ? Kind + SolutionKey() : Kind);
        Guid profile;
        if (Guid.TryParseExact(Environment.GetEnvironmentVariable("WORKBENCH_RESOURCE_PROFILE"), "N", out profile))
            path = Path.Combine(path, profile.ToString("N"));
        Directory.CreateDirectory(path);
        string name = Path.GetFileNameWithoutExtension(Project);
        var wait = Stopwatch.StartNew();
        bool reported = false;
        while (!canceled && wait.Elapsed < TimeSpan.FromMinutes(Minutes))
        {
            for (int i = 0; i < Limit; i++)
            {
                try
                {
                    return new FileStream(Path.Combine(path, i + ".lock"), FileMode.OpenOrCreate,
                                          FileAccess.ReadWrite, FileShare.None);
                }
                catch (IOException ex) when ((ex.HResult & 65535) == 32) { }
            }
            if (!reported && wait.Elapsed > TimeSpan.FromSeconds(5))
            {
                reported = true;
                Log.LogMessage(MessageImportance.High, "Workbench: {0} waits for a {1} slot...", name, Kind);
            }
            Thread.Sleep(100);
        }
        if (!canceled)
            Log.LogMessage(MessageImportance.High, "Workbench: {0} continues without a {1} slot after {2} minutes.", name, Kind, Minutes);
        return null;
    }

    // A solution build supplies SolutionDir. For a direct project test walk up to
    // its nearest solution so one command cannot bypass the other.
    private string SolutionKey()
    {
        var root = new DirectoryInfo(Folder);
        if (!string.IsNullOrEmpty(Solution) && Path.IsPathRooted(Solution))
            root = new DirectoryInfo(Solution);
        else
            for (var dir = root; dir != null; dir = dir.Parent)
            {
                if (dir.GetFiles("*.sln").Length == 0 && dir.GetFiles("*.slnx").Length == 0) continue;
                root = dir;
                break;
            }
        using (var hash = System.Security.Cryptography.SHA256.Create())
            return BitConverter.ToString(hash.ComputeHash(System.Text.Encoding.UTF8.GetBytes(
                root.FullName.TrimEnd('\\', '/').ToUpperInvariant())));
    }
}
#endif

// MSBuild and direct VSTest commands share these handles for the duration
// of one GUI test run. The OS releases them even on abrupt process exit.
internal static class WorkbenchGuiTests
{
    internal static FileStream Enter(string directory, int limit, Func<bool> canceled, Action notify)
    {
        if (string.IsNullOrEmpty(directory) || limit < 1 || limit > 16) return null;
        Directory.CreateDirectory(directory);
        FileStream pending = null;
        try
        {
            while (!canceled())
            {
                for (int i = 0; i < limit; i++)
                {
                    try
                    {
                        return Open(Path.Combine(directory, i + ".active"));
                    }
                    catch (IOException ex) when ((ex.HResult & 65535) == 32) { }
                }
                if (pending == null)
                {
                    pending = Open(Path.Combine(directory, Guid.NewGuid().ToString("N") + ".waiting"));
                    notify();
                }
                Thread.Sleep(150);
            }
            return null;
        }
        finally { if (pending != null) pending.Dispose(); }
    }

    private static FileStream Open(string path)
    {
        return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite,
            FileShare.None, 1, FileOptions.DeleteOnClose);
    }
}
