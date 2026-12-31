#Requires -Version 7.4
# Exercise the packaged monitor with a real worker, without signing in or sending a prompt.
param([ValidateSet("Debug", "Release")][string]$Configuration = "Release")
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$codex = Test-Path (Join-Path $root 'CodexVsix')
$project = if ($codex) { 'CodexVsix' } else { 'ClaudeVsix' }
$dll = if ($codex) { 'CodexForVisualStudio.dll' } else { 'ClaudeWorkbench.dll' }
$worker = if ($codex) { 'CodexGitWorker' } else { 'ClaudeWorker' }
$dir = Join-Path $root "$project\bin\$Configuration\net472"
$oldProfile = $env:WORKBENCH_RESOURCE_PROFILE
$profile = [Guid]::NewGuid().ToString('N')
$storage = "Software\MartinMartinsson\Workbench\Resources\$profile"
$child = $settings = $ticket = $queue = $null
try {
    $env:WORKBENCH_RESOURCE_PROFILE = $profile
    [void][Reflection.Assembly]::LoadFrom((Join-Path $dir 'Newtonsoft.Json.dll'))
    $asm = [Reflection.Assembly]::LoadFrom((Join-Path $dir $dll))
    $read = $asm.GetType("$project.Services.ResourceMonitor", $true).GetMethod('ReadAsync', [Reflection.BindingFlags]'Static,NonPublic')
    function Read-WorkerSample {
        $read.Invoke($null, $null).GetAwaiter().GetResult().ToString() | ConvertFrom-Json
    }
    $psi = [Diagnostics.ProcessStartInfo]::new("$root\$worker\bin\$Configuration\net11.0\win-x64\$worker.exe")
    $psi.Arguments = 'app-server'
    $psi.UseShellExecute = $false
    $psi.CreateNoWindow = $true
    $psi.RedirectStandardInput = $psi.RedirectStandardError = $psi.RedirectStandardOutput = $true
    $child = [Diagnostics.Process]::Start($psi)
    $markers = Join-Path $env:LOCALAPPDATA "WorkbenchVS\workers\$profile"
    $timeout = [Diagnostics.Stopwatch]::StartNew()
    while (!(Get-ChildItem -LiteralPath $markers -Filter '*.live' -ErrorAction SilentlyContinue)) {
        if ($timeout.Elapsed.TotalSeconds -gt 6 -or $child.HasExited) { throw 'Worker job marker missing' }
        Start-Sleep -Milliseconds 50
    }
    # Simulate a dotnet run process that stays alive after its build finishes.
    $queue = Join-Path $env:LOCALAPPDATA "WorkbenchVS\build-queue\$profile"
    [void][IO.Directory]::CreateDirectory($queue)
    $ticket = Join-Path $queue "1.$PID.$((Get-Process -Id $PID).StartTime.ToUniversalTime().Ticks).running.ticket"
    [IO.File]::WriteAllText("$queue\queue.lock", '')
    [IO.File]::WriteAllText($ticket, '')
    $lease = [IO.File]::OpenRead($ticket)
    try { $start = Read-WorkerSample } finally { $lease.Dispose() }
    if (!$start.enabled -or $start.workers -ne 1 -or $start.memory -lt 1 -or $start.hosts -ne 0 -or
        $start.waiting -ne 0 -or $start.running -ne 1 -or $null -ne $start.cpu) { throw "Initial sample: $start" }
    Start-Sleep -Milliseconds 2150
    $next = Read-WorkerSample
    if ($next.running -ne 0 -or $null -eq $next.cpu -or $next.cpu -lt 0 -or $next.cpu -gt 100) { throw "CPU sample: $next" }
    $child.StandardInput.Close()
    if (!$child.WaitForExit(5000)) { throw 'Worker failed to exit' }
    $settings = [Microsoft.Win32.Registry]::CurrentUser.CreateSubKey($storage)
    $settings.SetValue('monitor', 0)
    $disabled = Read-WorkerSample
    if ($disabled.enabled -ne $false -or $null -ne $disabled.workers) { throw "Monitor opt-out: $disabled" }
    $settings.SetValue('monitor', 1)
    $stop = Read-WorkerSample
    if (!$stop.enabled -or $stop.workers -ne 0 -or $stop.memory -ne 0 -or
        (Get-ChildItem -LiteralPath $markers -Filter '*.live')) { throw "Exited worker: $stop" }
    Write-Host "$project live worker CPU, memory, process isolation, opt-out and cleanup passed."
} finally {
    if ($child) {
        if (!$child.HasExited) { $child.Kill(); $child.WaitForExit() }
        $child.Dispose()
    }
    if ($settings) { $settings.Dispose() }
    [Microsoft.Win32.Registry]::CurrentUser.DeleteSubKey($storage, $false)
    if ($ticket) { [IO.File]::Delete($ticket) }
    if ($queue) {
        [IO.File]::Delete("$queue\queue.lock")
        [IO.Directory]::Delete($queue)
    }
    $env:WORKBENCH_RESOURCE_PROFILE = $oldProfile
}
