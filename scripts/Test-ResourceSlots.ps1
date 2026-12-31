#Requires -Version 7.4
# Exercise real MSBuild scheduling without loading a solution, GUI, CLI credentials or AI model.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$worker = if (Test-Path "$root\CodexGitWorker") { 'CodexGitWorker' } else { 'ClaudeWorker' }
$temp = [IO.Directory]::CreateTempSubdirectory("WorkbenchSlots-").FullName
$children = [Collections.Generic.List[object]]::new()
function Start-SlotProbe($folder, $name, $limit, $mode) {
    $dir = [IO.Directory]::CreateDirectory((Join-Path $temp "$folder\$name")).FullName
    [IO.File]::WriteAllText((Join-Path $temp "$folder\Sample.slnx"), '<Solution />')
    $project = Join-Path $dir 'Probe.proj'
    [IO.File]::WriteAllText($project, @'
<Project>
  <PropertyGroup>
    <IsTestProject>true</IsTestProject>
    <UseWindowsForms>true</UseWindowsForms>
  </PropertyGroup>
  <Import Project="$(CustomAfterMicrosoftCommonTargets)" />
  <Target Name="_TestRunStart" />
  <Target Name="ShowCallOfVSTestTaskWithParameter" />
  <Target Name="_VSTestConsole" DependsOnTargets="ShowCallOfVSTestTaskWithParameter;Run" />
  <Target Name="_VSTestMSBuild" DependsOnTargets="_TestRunStart;Run" />
  <Target Name="CoreCompile" DependsOnTargets="" >
    <CallTarget Targets="Run" />
  </Target>
  <Target Name="Run">
    <WriteLinesToFile File="started" Lines="start" />
    <Exec Command="powershell.exe -NoProfile -NonInteractive -Command &quot;Start-Sleep -Milliseconds 1400&quot;" />
    <WriteLinesToFile File="ended" Lines="end" />
  </Target>
</Project>
'@)
    $info = [Diagnostics.ProcessStartInfo]::new((Get-Command dotnet.exe).Source)
    $info.WorkingDirectory = $dir
    $info.CreateNoWindow = $true
    $info.RedirectStandardOutput = $info.RedirectStandardError = $true
    $info.Arguments = "msbuild Probe.proj /nologo /nr:false /v:q /t:$mode"
    $info.Environment['CustomAfterMicrosoftCommonTargets'] = "$root\$worker\Workbench.Resources.targets"
    $info.Environment['WorkbenchUiTestLimit'] = "$limit"
    $info.Environment['WorkbenchBuildLimit'] = "$limit"
    $p = [Diagnostics.Process]::Start($info)
    $item = [pscustomobject]@{ Child=$p; Dir=$dir; Output=$p.StandardOutput.ReadToEndAsync(); Error=$p.StandardError.ReadToEndAsync() }
    $children.Add($item)
    return $item
}
function Test-Overlap($first, $second, $overlap) {
    foreach ($item in $first,$second) {
        if (!$item.Child.WaitForExit(30000)) { throw "Probe timed out: $($item.Dir)" }
        if ($item.Child.ExitCode) { throw ($item.Output.Result + $item.Error.Result) }
    }
    $actual = ((Get-Item "$($first.Dir)\started").LastWriteTimeUtc -lt (Get-Item "$($second.Dir)\ended").LastWriteTimeUtc) -and
              ((Get-Item "$($second.Dir)\started").LastWriteTimeUtc -lt (Get-Item "$($first.Dir)\ended").LastWriteTimeUtc)
    if ($actual -ne $overlap) { throw "Expected overlap=$overlap for $($first.Dir), $($second.Dir)" }
}
try {
    Test-Overlap (Start-SlotProbe A One 1 _VSTestConsole) (Start-SlotProbe A Two 1 _VSTestMSBuild) $false
    Test-Overlap (Start-SlotProbe B One 1 _VSTestConsole) (Start-SlotProbe C Two 1 _VSTestMSBuild) $true
    Test-Overlap (Start-SlotProbe D One 2 _VSTestConsole) (Start-SlotProbe D Two 2 _VSTestMSBuild) $true
    Test-Overlap (Start-SlotProbe E One 1 CoreCompile) (Start-SlotProbe F Two 1 CoreCompile) $false
    Write-Host 'Solution test slots and concurrent build slots passed.'
} finally {
    foreach ($item in $children) {
        if (!$item.Child.HasExited) { $item.Child.Kill($true); $item.Child.WaitForExit() }
        $item.Child.Dispose()
    }
    if ((Split-Path $temp -Leaf) -like 'WorkbenchSlots-*' -and [IO.Path]::GetDirectoryName($temp) -eq [IO.Path]::GetTempPath().TrimEnd('\')) {
        Remove-Item -LiteralPath $temp -Recurse -Force
    }
}
