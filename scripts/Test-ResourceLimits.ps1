#Requires -Version 7.4
# Runs isolated workers, without a model prompt or any changes to production settings.
param([ValidateSet("Debug", "Release")][string]$Configuration = "Release",
      [string]$WorkerPath)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$codex = Test-Path (Join-Path $root 'CodexGitWorker')
$worker = if ($codex) { 'CodexGitWorker' } else { 'ClaudeWorker' }
$prefix = if ($codex) { 'CodexWorkbench' } else { 'ClaudeWorkbench' }
if (!$WorkerPath) { $WorkerPath = Join-Path $root "$worker\bin\$Configuration\net11.0\win-x64\$worker.exe" }
$profile = [Guid]::NewGuid().ToString('N')
$storage = "Software\MartinMartinsson\Workbench\Resources\$profile"
$user = [Security.Principal.WindowsIdentity]::GetCurrent()
$elevated = [Security.Principal.WindowsPrincipal]::new($user).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
$name = "Local\WorkbenchCPU-v1-$($user.User.Value)-$elevated-$profile"
Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
public static class WorkbenchJobs {
    [DllImport("kernel32", CharSet=CharSet.Unicode)]
    public static extern SafeFileHandle OpenJobObject(uint access, bool inherit, string name);
    [DllImport("kernel32")]
    public static extern bool QueryInformationJobObject(SafeFileHandle h, int kind, long[] data, int length, IntPtr size);
    [DllImport("kernel32")]
    public static extern bool IsProcessInJob(IntPtr process, SafeFileHandle job, out bool member);
    public static void Check(string name, IntPtr process, int percent) {
        using var job = OpenJobObject(4, false, name);
        bool inJob = !job.IsInvalid && IsProcessInJob(process, job, out var member) && member;
        if (inJob != (percent > 0)) throw new Exception("Unexpected shared CPU job membership");
        if (!inJob) return;
        long[] rate = {0};
        if (!QueryInformationJobObject(job, 15, rate, 8, IntPtr.Zero) || rate[0] != ((long)percent*100 << 32 | 5L))
            throw new Exception("Expected a CPU hard cap of " + percent + "%");
    }
}
"@
$started = [Collections.Generic.List[Diagnostics.Process]]::new()
function Start-TestWorker([bool]$shared) {
    $psi = [Diagnostics.ProcessStartInfo]::new($WorkerPath)
    $psi.Arguments = if ($shared) { "shared $prefix-$profile" } else { 'app-server' }
    $psi.UseShellExecute = $false
    $psi.CreateNoWindow = $true
    $psi.RedirectStandardInput = $psi.RedirectStandardError = $psi.RedirectStandardOutput = $true
    $psi.Environment['WORKBENCH_RESOURCE_PROFILE'] = $profile
    $child = [Diagnostics.Process]::Start($psi)
    $started.Add($child)
    if ($shared) {
        $pipe = [IO.Pipes.NamedPipeClientStream]::new('.', "$prefix-$profile", 'InOut')
        for ($i = 0; $i -lt 12; $i++) {
            try { $pipe.Connect(8000) } finally { $pipe.Dispose() }
            $pipe = [IO.Pipes.NamedPipeClientStream]::new('.', "$prefix-$profile", 'InOut')
        }
        try { $pipe.Connect(8000) } finally { $pipe.Dispose() }
    } else {
        Start-Sleep -Milliseconds 500
    }
    if ($child.HasExited) { throw $child.StandardError.ReadToEnd() }
    return $child
}
try {
    $s = Start-TestWorker $true
    $p = Start-TestWorker $false
    foreach ($item in $s,$p) {
        [WorkbenchJobs]::Check($name, $item.Handle, 30)
        if ($item.PriorityClass -ne 'BelowNormal') { throw "Priority = $($item.PriorityClass)" }
    }
    $s.Kill()
    $s.WaitForExit()
    if ($p.HasExited) { throw 'Closing a shared worker killed a peer' }
    $settings = [Microsoft.Win32.Registry]::CurrentUser.CreateSubKey($storage)
    $settings.SetValue('cpu', 17)
    $settings.SetValue('lowPriority', 0)
    $next = Start-TestWorker $false
    [WorkbenchJobs]::Check($name, $p.Handle, 17)
    [WorkbenchJobs]::Check($name, $next.Handle, 17)
    if ($next.PriorityClass -ne 'Normal') { throw "Priority = $($next.PriorityClass)" }
    $settings.SetValue('shared', 0)
    $independent = Start-TestWorker $false
    [WorkbenchJobs]::Check($name, $independent.Handle, 0)
    $settings.SetValue('enabled', 0)
    $settings.SetValue('shared', 1)
    $disabled = Start-TestWorker $false
    [WorkbenchJobs]::Check($name, $disabled.Handle, 0)
    Write-Host "$worker CPU job, priority, independent budgets, opt-out and lifetime isolation passed."
} finally {
    foreach ($item in $started) {
        if (!$item.HasExited) { $item.Kill(); $item.WaitForExit() }
        $item.StandardError.ReadToEnd().Split([char]10) | Where-Object { $_.Trim() -and $_.Trim() -ne 'IOException' }
        $item.Dispose()
    }
    if ($settings) { $settings.Dispose() }
    [Microsoft.Win32.Registry]::CurrentUser.DeleteSubKey($storage, $false)
    $user.Dispose()
}
