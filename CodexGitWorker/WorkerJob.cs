using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace CodexGitWorker;

// The last handle is owned by this process alone. Windows closes it on exit,
// including an abrupt exit, and terminates the worker's CLI descendants.
internal static class WorkerJob
{
    private static SafeFileHandle? job;

    // JOBOBJECT_EXTENDED_LIMIT_INFORMATION for the win-x64 worker.
    [StructLayout(LayoutKind.Explicit, Size = 144)]
    private struct Limits
    {
        [FieldOffset(16)] internal uint LimitFlags;
    }

    [DllImport("kernel32.dll", EntryPoint = "CreateJobObjectW")]
    private static extern SafeFileHandle CreateJobObject(IntPtr attributes, IntPtr name);

    [DllImport("kernel32.dll")]
    private static extern bool SetInformationJobObject(SafeFileHandle handle, int type, ref Limits info, int length);

    [DllImport("kernel32.dll")]
    private static extern bool AssignProcessToJobObject(SafeFileHandle handle, IntPtr process);

    internal static void Attach()
    {
        var handle = CreateJobObject(IntPtr.Zero, IntPtr.Zero);
        var limits = new Limits { LimitFlags = 0x2000 }; // JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE
        if (!handle.IsInvalid && SetInformationJobObject(handle, 9, ref limits, Marshal.SizeOf<Limits>()) &&
            AssignProcessToJobObject(handle, new IntPtr(-1)))
            job = handle;
        else
            handle.Dispose(); // A restrictive parent job may prohibit nested jobs.
    }
}
