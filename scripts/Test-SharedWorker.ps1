#Requires -Version 7.4
# Run in a new pwsh process after a solution build. Does not send a model prompt.
[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')][string]$Configuration = 'Debug',
    [string]$CodexPath = 'codex.cmd',
    [string]$VisualStudioPath
)

$ErrorActionPreference = 'Stop'
if (!$VisualStudioPath) {
    $finder = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
    $VisualStudioPath = & $finder -latest -products '*' -property installationPath
}
$ide = Join-Path $VisualStudioPath 'Common7\IDE'
$repo = Split-Path -Parent $PSScriptRoot
$root = [IO.Directory]::CreateTempSubdirectory('CodexWorkbench-Shared-').FullName
$bin = Join-Path $repo "CodexVsix.Tests\bin\$Configuration\net472"
[Reflection.Assembly]::LoadFrom("$ide\PublicAssemblies\Microsoft.VisualStudio.Shell.15.0.dll") | Out-Null
[Reflection.Assembly]::LoadFrom((Join-Path $bin 'Newtonsoft.Json.dll')) | Out-Null
$asm = [Reflection.Assembly]::LoadFrom((Join-Path $bin 'CodexForVisualStudio.dll'))
$type = $asm.GetType('CodexVsix.Services.CodexProcessService', $true)
$rpc = $type.GetMethod('InvokeAppServerRequestAsync', [Reflection.BindingFlags]'NonPublic,Instance')
$check = $type.GetMethod('GetRuntimeStatus', [Reflection.BindingFlags]'NonPublic,Instance')
# Notifications arrive on the reader thread, outside the PowerShell runspace.
Add-Type -TypeDefinition @"
public class ThreadSink {
    public readonly System.Collections.Concurrent.ConcurrentQueue<string> Threads = new();
    public void Record(string method, object data) {
        if (method == "thread/started") Threads.Enqueue(data.ToString());
    }
}
"@
function Send-TestMessage($p, $method, $data = '{}') {
    return $rpc.Invoke($p,@($s, $method, [Newtonsoft.Json.Linq.JObject]::Parse($data), [Threading.CancellationToken]::None))
}

# The two clients issue requests before waiting. Both start with the same request ID.
foreach ($shared in $true, $false) {
    Write-Host "Shared worker enabled = $shared"
    $s = [Activator]::CreateInstance($asm.GetType('CodexVsix.Models.CodexExtensionSettings', $true))
    $s.CodexExecutablePath = $CodexPath
    $s.WorkingDirectory = $root
    $s.UseSharedWorker = $shared
    $s.EnvironmentVariables = "CODEX_HOME=$root"
    $p1 = [Activator]::CreateInstance($type, $true)
    $p2 = [Activator]::CreateInstance($type, $true)

    try {
        $eventInfo = $type.GetEvent('AppServerNotificationReceived')
        $first = [ThreadSink]::new()
        $second = [ThreadSink]::new()
        $record = [ThreadSink].GetMethod('Record')
        $eventInfo.AddEventHandler($p1, [Delegate]::CreateDelegate($eventInfo.EventHandlerType, $first, $record))
        $eventInfo.AddEventHandler($p2, [Delegate]::CreateDelegate($eventInfo.EventHandlerType, $second, $record))
        $a = Send-TestMessage $p1 'config/read'
        $b = Send-TestMessage $p2 'model/list'
        $r1 = $a.WaitAsync([TimeSpan]::FromSeconds(60)).GetAwaiter().GetResult()
        $r2 = $b.WaitAsync([TimeSpan]::FromSeconds(60)).GetAwaiter().GetResult()
        $status = $check.Invoke($p1, @())
        $status2 = $check.Invoke($p2, @())
        "Worker PIDs $($status.Item1) $($status2.Item1), config $($r1.ContainsKey('config')), models $($r2.ContainsKey('data'))"
        $pid1 = $status.Item1
        $pid2 = $status2.Item1
        if (!$r1.ContainsKey('config') -or !$r2.ContainsKey('data')) { throw 'Unexpected response or crossed request IDs' }
        if (!$pid1 -or !$pid2 -or (($pid1 -eq $pid2) -ne $shared)) { throw 'Unexpected process topology' }
        if ($shared) {
            $options = @{ cwd = $root; ephemeral = $true; sandbox = 'read-only'; approvalPolicy = 'never' } | ConvertTo-Json -Compress
            $a = Send-TestMessage $p1 'thread/start' $options
            $b = Send-TestMessage $p2 'thread/start' $options
            $one = $a.WaitAsync([TimeSpan]::FromSeconds(60)).GetAwaiter().GetResult().SelectToken('thread.id').ToString()
            $two = $b.WaitAsync([TimeSpan]::FromSeconds(60)).GetAwaiter().GetResult().SelectToken('thread.id').ToString()
            Start-Sleep -Seconds 1
            if ($one -eq $two -or $first.Threads.Count -ne 1 -or $second.Threads.Count -ne 1 -or
                !$first.Threads.ToArray()[0].Contains($one) -or !$second.Threads.ToArray()[0].Contains($two)) {
                throw 'Expected one local thread/started notification per connection'
            }
        }
        $p1.Dispose()
        $r3 = (Send-TestMessage $p2 'config/read').WaitAsync([TimeSpan]::FromSeconds(60)).GetAwaiter().GetResult()
        if (!$r3.ContainsKey('config')) { throw 'Disconnecting a client interrupted its peer' }
    } finally {
        $p1.Dispose()
        $p2.Dispose()
    }
}
