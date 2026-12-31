#Requires -Version 7.4
# Exercise real MSBuild scheduling without loading a solution, GUI, CLI credentials or AI model.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$worker = if (Test-Path "$root\CodexGitWorker") { 'CodexGitWorker' } else { 'ClaudeWorker' }
$temp = [IO.Directory]::CreateTempSubdirectory("WorkbenchSlots-").FullName
$children = [Collections.Generic.List[object]]::new()
function Start-SlotProbe($folder, $name, $limit, $mode, $console = $true, $upToDate = $false) {
    $dir = [IO.Directory]::CreateDirectory((Join-Path $temp "$folder\$name")).FullName
    [IO.File]::WriteAllText((Join-Path $temp "$folder\Sample.slnx"), '<Solution />')
    $project = Join-Path $dir 'Probe.proj'
    [IO.File]::WriteAllText($project, @'
<Project>
  <PropertyGroup>
    <IsTestProject>true</IsTestProject>
    <UseWindowsForms>true</UseWindowsForms>
    <VsTestUseMSBuildOutput Condition="'$(VsTestUseMSBuildOutput)' == ''">False</VsTestUseMSBuildOutput>
  </PropertyGroup>
  <ItemGroup>
    <IntermediateAssembly Include="Probe.dll" />
  </ItemGroup>
  <Import Project="$(CustomAfterMicrosoftCommonTargets)" />
  <Target Name="BuildProject" />
  <Target Name="VSTest">
    <CallTarget Targets="_VSTestConsole" Condition="'$(VsTestUseMSBuildOutput)' != 'true'" />
    <CallTarget Targets="_VSTestMSBuild" Condition="'$(VsTestUseMSBuildOutput)' == 'true'" />
  </Target>
  <Target Name="_VSTestConsole" DependsOnTargets="Run" />
  <Target Name="_VSTestMSBuild" DependsOnTargets="Run" />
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
    if ($upToDate) {
        [IO.File]::WriteAllText((Join-Path $dir 'Probe.dll'), '')
        [IO.File]::SetLastWriteTimeUtc((Join-Path $dir 'Probe.dll'), [DateTime]::UtcNow.AddDays(1))
    }
    $info = [Diagnostics.ProcessStartInfo]::new((Get-Command dotnet.exe).Source)
    $info.WorkingDirectory = $dir
    $info.CreateNoWindow = $true
    $info.RedirectStandardOutput = $info.RedirectStandardError = $true
    $info.Arguments = "msbuild Probe.proj /nologo /nr:false /v:q /t:$mode"
    if (!$console) { $info.Arguments += ' /p:_MSBUILDTLENABLED=1 /p:VsTestUseMSBuildOutput=true' }
    $info.Environment['CustomAfterMicrosoftCommonTargets'] = "$root\$worker\Workbench.Resources.targets"
    $info.Environment['WorkbenchUiTestLimit'] = "$limit"
    $info.Environment['WorkbenchBuildLimit'] = "$limit"
    $p = [Diagnostics.Process]::Start($info)
    $item = [pscustomobject]@{ Child=$p; Dir=$dir; Output=$p.StandardOutput.ReadToEndAsync(); Error=$p.StandardError.ReadToEndAsync() }
    $children.Add($item)
    return $item
}
# A failed project must neither block nor fail the projects after it.
function Test-Failures {
    $dir = [IO.Directory]::CreateDirectory((Join-Path $temp 'Failures')).FullName
    foreach ($name in 'First','Second') {
        $fail = if ($name -eq 'First') { '<Error Text="Expected failure" />' } else { '' }
        [IO.File]::WriteAllText((Join-Path $dir "$name.proj"), @"
<Project>
  <PropertyGroup>
    <IsTestProject>true</IsTestProject>
    <UseWPF>true</UseWPF>
    <VsTestUseMSBuildOutput>False</VsTestUseMSBuildOutput>
    <SolutionDir>$dir</SolutionDir>
  </PropertyGroup>
  <ItemGroup><IntermediateAssembly Include="$name.dll" /></ItemGroup>
  <Import Project="`$(CustomAfterMicrosoftCommonTargets)" />
  <Target Name="BuildProject" />
  <Target Name="_VSTestConsole">$fail<WriteLinesToFile File="$name.tested" Lines="x" /></Target>
  <Target Name="VSTest"><CallTarget Targets="_VSTestConsole" /></Target>
  <Target Name="CoreCompile">$fail<WriteLinesToFile File="$name.compiled" Lines="x" /></Target>
  <Target Name="_CleanRecordFileWrites" />
  <Target Name="CoreBuild" DependsOnTargets="CoreCompile"><OnError ExecuteTargets="_CleanRecordFileWrites" /></Target>
</Project>
"@)
    }
    [IO.File]::WriteAllText((Join-Path $dir 'All.proj'), @'
<Project>
  <Target Name="All"><MSBuild Projects="First.proj;Second.proj" Targets="$(Run)" BuildInParallel="true" ContinueOnError="WarnAndContinue" /></Target>
</Project>
'@)
    foreach ($case in @('VSTest','tested'),@('CoreBuild','compiled')) {
        foreach ($nodes in 1,2) {
            Remove-Item (Join-Path $dir "*.$($case[1])")
            $info = [Diagnostics.ProcessStartInfo]::new((Get-Command dotnet.exe).Source)
            $info.WorkingDirectory = $dir
            $info.CreateNoWindow = $true
            $info.RedirectStandardOutput = $info.RedirectStandardError = $true
            $info.Arguments = "msbuild All.proj /nologo /nr:false /v:q /m:$nodes /p:Run=$($case[0])"
            $info.Environment['CustomAfterMicrosoftCommonTargets'] = "$root\$worker\Workbench.Resources.targets"
            $info.Environment['WorkbenchUiTestLimit'] = $info.Environment['WorkbenchBuildLimit'] = '1'
            $p = [Diagnostics.Process]::Start($info)
            $item = [pscustomobject]@{ Child=$p; Dir=$dir; Output=$p.StandardOutput.ReadToEndAsync(); Error=$p.StandardError.ReadToEndAsync() }
            $children.Add($item)
            if (!$p.WaitForExit(45000)) { throw "$($case[0]) with $nodes nodes waits for the slot of a failed project" }
            if (!(Test-Path (Join-Path $dir "Second.$($case[1])"))) { throw ($item.Output.Result + $item.Error.Result) }
        }
    }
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
    Test-Overlap (Start-SlotProbe A One 1 VSTest) (Start-SlotProbe A Two 1 VSTest $false) $false
    Test-Overlap (Start-SlotProbe B One 1 VSTest) (Start-SlotProbe C Two 1 VSTest $false) $true
    Test-Overlap (Start-SlotProbe D One 2 VSTest) (Start-SlotProbe D Two 2 VSTest $false) $true
    Test-Overlap (Start-SlotProbe E One 1 CoreCompile) (Start-SlotProbe F Two 1 CoreCompile) $false
    # A project without changes does not compile and must not wait for a slot.
    Test-Overlap (Start-SlotProbe G One 1 CoreCompile) (Start-SlotProbe H Two 1 CoreCompile $true $true) $true
    Test-Failures
    Write-Host 'Solution test slots, concurrent build slots and failed projects passed.'
} finally {
    foreach ($item in $children) {
        if (!$item.Child.HasExited) { $item.Child.Kill($true); $item.Child.WaitForExit() }
        $item.Child.Dispose()
    }
    if ((Split-Path $temp -Leaf) -like 'WorkbenchSlots-*' -and [IO.Path]::GetDirectoryName($temp) -eq [IO.Path]::GetTempPath().TrimEnd('\')) {
        Remove-Item -LiteralPath $temp -Recurse -Force
    }
}
