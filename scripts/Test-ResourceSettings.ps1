#Requires -Version 7.4
# Each run uses a separate settings key, including when both extensions are installed.
param([ValidateSet("Debug", "Release")][string]$Configuration = "Release")
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$codex = Test-Path (Join-Path $root 'CodexVsix')
$project = if ($codex) { 'CodexVsix' } else { 'ClaudeVsix' }
$dll = if ($codex) { 'CodexForVisualStudio.dll' } else { 'ClaudeWorkbench.dll' }
$dir = Join-Path $root "$project\bin\$Configuration\net472"
$oldProfile = $env:WORKBENCH_RESOURCE_PROFILE
$profile = [Guid]::NewGuid().ToString('N')
$storage = "Software\MartinMartinsson\Workbench\Resources\$profile"
try {
    $env:WORKBENCH_RESOURCE_PROFILE = $profile
    [void][Reflection.Assembly]::LoadFrom((Join-Path $dir 'Newtonsoft.Json.dll'))
    $asm = [Reflection.Assembly]::LoadFrom((Join-Path $dir $dll))
    $handler = $asm.GetType("$project.Services.ResourceSettingsMessage", $true).GetMethod('Handle', [Reflection.BindingFlags]'Static,NonPublic')
    function Send-ResourceField($key = '', $value = 0) {
        $message = if (!$key) { @{type='resource-settings-request'} }
            else { @{type='resource-settings-set'; key=$key; value=$value} }
        $request = [Newtonsoft.Json.Linq.JObject]::Parse(($message | ConvertTo-Json -Compress))
        $handler.Invoke($null, (,$request)).ToString() | ConvertFrom-Json
    }
    $defaults = Send-ResourceField
    if (!$defaults.enabled -or !$defaults.sharedTests -or !$defaults.shared -or !$defaults.lowPriority -or $defaults.cpu -ne 30 -or
        !$defaults.monitor -or !$defaults.queue -or $defaults.jobs -ne 1 -or $defaults.build -ne 2 -or $defaults.tests -ne 1) { throw "Invalid defaults: $defaults" }
    foreach ($case in @(@('cpu',1),@('cpu',100),@('cpu',27),@('monitor',0),@('queue',0),@('jobs',3),@('build',8),@('tests',2),
                         @('sharedTests',0),@('shared',0),@('lowPriority',0),@('enabled',0))) {
        if (!(Send-ResourceField @case).saved) { throw "Valid setting rejected: $case" }
    }
    foreach ($case in @(@('cpu',101),@('cpu',0),@('cpu','30'),@('monitor',2),@('queue',2),@('jobs',0),@('jobs',17),@('build',0),@('tests',17),
                         @('sharedTests',2),@('shared',2),@('other',1),@('enabled',-1))) {
        if ((Send-ResourceField @case).saved) { throw "Invalid setting accepted: $case" }
    }
    $state = Send-ResourceField
    if ($state.enabled -or $state.sharedTests -or $state.shared -or $state.lowPriority -or $state.cpu -ne 27 -or
        $state.monitor -or $state.queue -or $state.jobs -ne 3 -or $state.build -ne 8 -or $state.tests -ne 2) { throw "Invalid persisted values: $state" }
    Write-Host "$project resource settings round trip and validation passed."
} finally {
    $env:WORKBENCH_RESOURCE_PROFILE = $oldProfile
    [Microsoft.Win32.Registry]::CurrentUser.DeleteSubKey($storage, $false)
}
