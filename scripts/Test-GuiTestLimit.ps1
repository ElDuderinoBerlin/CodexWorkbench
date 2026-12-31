#Requires -Version 7.4
# Two real VSTest projects exercise WindowsDesktop detection without showing a window.
param([ValidateSet("Debug", "Release")][string]$Configuration = "Release",
      [string]$OtherWorkerDirectory)
$ErrorActionPreference = 'Stop'
$repository = Split-Path $PSScriptRoot
$worker = if (Test-Path "$repository\CodexGitWorker") { 'CodexGitWorker' } else { 'ClaudeWorker' }
$primary = "$repository\$worker\bin\$Configuration\net11.0\win-x64"
if (!$OtherWorkerDirectory) { $OtherWorkerDirectory = $primary }
$secondary = (Resolve-Path -LiteralPath $OtherWorkerDirectory).Path
$dotnet = (Get-Command dotnet.exe).Source
$root = [IO.Directory]::CreateTempSubdirectory("WorkbenchGuiSlot-").FullName
$children = [Collections.Generic.List[Diagnostics.Process]]::new()
function Start-TestProbe($name, $folder, $path, $command, $limit) {
    $psi = [Diagnostics.ProcessStartInfo]::new("$path\test-runner\dotnet\dotnet.exe")
    $psi.WorkingDirectory = "$root\$folder"
    $psi.Arguments = $command
    $psi.Environment['WorkbenchDotnetHost'] = $dotnet
    $psi.Environment['CustomAfterMicrosoftCommonTargets'] = "$path\Workbench.Resources.targets"
    $psi.Environment['WorkbenchUiTestDirectory'] = "$root\Active tests"
    $psi.Environment['WorkbenchUiTestLimit'] = "$limit"
    $psi.Environment['WB_PROBE'] = "$root\$name"
    $psi.CreateNoWindow = $true
    $psi.UseShellExecute = $false
    $psi.RedirectStandardOutput = $psi.RedirectStandardError = $true
    $p = [Diagnostics.Process]::Start($psi)
    $children.Add($p)
    [pscustomobject]@{ Process=$p; Output=$p.StandardOutput.ReadToEndAsync(); Error=$p.StandardError.ReadToEndAsync() }
}
function Test-Admission($case, $left, $right, $limit, $overlap) {
    $first = Start-TestProbe "$case-A" Alpha $primary $left $limit
    $second = Start-TestProbe "$case-B" Beta $secondary $right $limit
    foreach ($child in $first,$second) {
        if (!$child.Process.WaitForExit(35000)) { throw "$case timed out" }
        if ($child.Process.ExitCode) { throw ($child.Output.Result + $child.Error.Result) }
        if ($child.Output.Result -notmatch 'Probe\.dll') { throw "$case lost the redirected test output" }
    }
    $actual = ((Get-Item "$root\$case-A.start").LastWriteTimeUtc -lt (Get-Item "$root\$case-B.end").LastWriteTimeUtc) -and
              ((Get-Item "$root\$case-B.start").LastWriteTimeUtc -lt (Get-Item "$root\$case-A.end").LastWriteTimeUtc)
    if ($actual -ne $overlap) { throw "$case unexpected overlap=$actual" }
    if (Get-ChildItem "$root\Active tests" -File) { throw "$case left a stale GUI test lease" }
    Write-Host "$case passed (limit=$limit, overlap=$actual)"
}
try {
    foreach ($folder in 'Alpha','Beta') {
        $cwd = [IO.Directory]::CreateDirectory((Join-Path $root $folder)).FullName
        [IO.File]::WriteAllText("$cwd\Sample.slnx",'<Solution/>')
        [IO.File]::WriteAllText("$cwd\Probe.csproj",@'
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <IsTestProject>true</IsTestProject><TargetFramework>net11.0-windows</TargetFramework>
    <UseWindowsForms>true</UseWindowsForms><NuGetAudit>false</NuGetAudit>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Microsoft.NET.Test.Sdk" Version="18.13.0"/>
    <PackageReference Include="xunit" Version="2.9.3"/>
    <PackageReference Include="xunit.runner.visualstudio" Version="4.0.2"/>
  </ItemGroup>
</Project>
'@)
        [IO.File]::WriteAllText("$cwd\Probe.cs",@'
using System;
using System.IO;
using System.Threading;
public class Probe {
  [Xunit.Fact] public void Simulate() {
    var p = Environment.GetEnvironmentVariable("WB_PROBE");
    File.WriteAllText(p+".start","running");
    Thread.Sleep(2100);
    File.WriteAllText(p+".end","finished");
  }
}
'@)
        & $dotnet build "$cwd\Probe.csproj" -c Release -m:1 --nologo -v:q -nr:false -p:UseSharedCompilation=false
        if ($LASTEXITCODE) { throw 'Fixture build failed' }
    }

    $direct = 'vstest "bin\Release\net11.0-windows\Probe.dll"'
    $project = 'test Probe.csproj --no-build -c Release --nologo'
    Test-Admission 'Direct' $direct $direct 1 $false
    Test-Admission 'Projects' $project $project 1 $false
    Test-Admission 'Mixed' $direct $project 1 $false
    Test-Admission 'Two' $direct $direct 2 $true
    Test-Admission 'Assembly' ($direct -replace '^vstest', 'test') $project 1 $false
    # The same two tests run without Windows Desktop. They must not take GUI slots.
    foreach ($folder in 'Alpha','Beta') {
        $config = "$root\$folder\bin\Release\net11.0-windows\Probe.runtimeconfig.json"
        $json = Get-Content -Raw -LiteralPath $config | ConvertFrom-Json
        $json.runtimeOptions.frameworks = @($json.runtimeOptions.frameworks | Where-Object name -eq 'Microsoft.NETCore.App')
        $json | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath $config
    }
    Test-Admission 'Console' $direct $direct 1 $true
    $failed = Start-TestProbe 'failure' Alpha $primary 'vstest missing.dll' 1
    if (!$failed.Process.WaitForExit(20000) -or !$failed.Process.ExitCode) { throw 'Expected a nonzero exit code' }
} finally {
    foreach ($p in $children) {
        if (!$p.HasExited) { $p.Kill($true); $p.WaitForExit() }
        $p.Dispose()
    }
    if ([IO.Path]::GetDirectoryName($root) -eq [IO.Path]::GetTempPath().TrimEnd('\') -and
        (Split-Path $root -Leaf) -like 'WorkbenchGuiSlot-*') {
        Remove-Item -LiteralPath $root -Recurse -Force
    }
}
