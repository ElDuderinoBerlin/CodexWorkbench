using System;
using System.IO;
using System.Security;
using Microsoft.Win32;

namespace Workbench.Resources;

// Both extensions use one per-user policy. Store fields independently so a second
// settings window cannot undo another window's changes with an old snapshot.
internal sealed class ResourceSettings
{
    internal static readonly string Profile =
        Guid.TryParseExact(Environment.GetEnvironmentVariable("WORKBENCH_RESOURCE_PROFILE"), "N", out var id)
            ? id.ToString("N") : "default";
    private static readonly string Path = @"Software\MartinMartinsson\Workbench\Resources\" + Profile;

    internal bool Enabled { get; private set; } = true;
    internal bool Shared { get; private set; } = true;
    internal bool LowPriority { get; private set; } = true;
    internal int Cpu { get; private set; } = 30;
    internal int Build { get; private set; } = 2;
    internal bool Monitor { get; private set; } = true;
    internal static string WorkerDirectory => System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WorkbenchVS", "workers", Profile);
    internal static string JobName(string id) => @"Local\WorkbenchMetrics-" + id;
    internal bool Queue { get; private set; } = true;
    internal int Jobs { get; private set; } = 1;
    internal static string QueueDirectory => System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WorkbenchVS", "build-queue", Profile);
    internal int Tests { get; private set; } = 1;
    internal bool SharedTests { get; private set; } = true;
    internal static string UiTestDirectory { get; } = System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WorkbenchVS", "ui-tests", Profile,
        Session());
    private static string Session()
    {
        using var current = System.Diagnostics.Process.GetCurrentProcess();
        return current.SessionId.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }
    internal string Identity => $"{Profile}/{Enabled}/{Shared}/{LowPriority}/{Cpu}/{Build}/{Tests}/{SharedTests}/{Queue}/{Jobs}";

    internal static bool Valid(string? key, int value) => key switch
    {
        "enabled" or "sharedTests" or "monitor" or "queue" or "shared" or "lowPriority" => value is 0 or 1,
        "cpu" => value is >= 1 and <= 100,
        "build" => value is >= 1 and <= 64,
        "tests" or "jobs" => value is >= 1 and <= 16,
        _ => false
    };

    internal static ResourceSettings Read()
    {
        var settings = new ResourceSettings();
        try
        {
            using var store = Registry.CurrentUser.OpenSubKey(Path);
            int ReadValue(string key, int fallback) =>
                store?.GetValue(key) is int value && Valid(key, value) ? value : fallback;
            settings.Enabled = ReadValue("enabled", 1) != 0;
            settings.Shared = ReadValue("shared", 1) != 0;
            settings.LowPriority = ReadValue("lowPriority", 1) != 0;
            settings.Cpu = ReadValue("cpu", settings.Cpu);
            settings.Monitor = ReadValue("monitor", 1) != 0;
            settings.Queue = ReadValue("queue", 1) != 0;
            settings.Jobs = ReadValue("jobs", settings.Jobs);
            settings.Build = ReadValue("build", settings.Build);
            settings.SharedTests = ReadValue("sharedTests", 1) != 0;
            settings.Tests = ReadValue("tests", settings.Tests);
        }
        catch (Exception ex) when (ex is IOException or SecurityException or UnauthorizedAccessException) { }
        return settings;
    }

    internal static bool Save(string key, int value)
    {
        if (!Valid(key, value)) return false;
        try
        {
            using var store = Registry.CurrentUser.CreateSubKey(Path);
            store.SetValue(key, value, RegistryValueKind.DWord);
            return true;
        }
        catch (Exception ex) when (ex is IOException or SecurityException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
