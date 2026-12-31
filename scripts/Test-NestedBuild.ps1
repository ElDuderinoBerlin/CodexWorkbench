#Requires -Version 7.4
# A shell-launched project must finish even when its parent holds the last
# compilation slot. Also verify the actual node count seen by MSBuild.
param([ValidateSet("Debug", "Release")][string]$Configuration = "Release")
$ErrorActionPreference = 'Stop'
$repository = Split-Path $PSScriptRoot
$worker = if (Test-Path "$repository\CodexGitWorker") { 'CodexGitWorker' } else { 'ClaudeWorker' }
$path = "$repository\$worker\bin\$Configuration\net11.0\win-x64"
$dotnet = (Get-Command dotnet.exe).Source
$launcher = (Resolve-Path "$path\test-runner\dotnet\dotnet.exe").Path
$root = [IO.Directory]::CreateTempSubdirectory("WorkbenchNested-").FullName
$profile = [guid]::NewGuid().ToString('N')

function Test-NestedBuild($hostPath, $option, $limit, $expected) {
    $psi = [Diagnostics.ProcessStartInfo]::new($hostPath)
    $psi.WorkingDirectory = $root
    $psi.Arguments = 'msbuild "Parent build.proj" -t:CoreCompile -p:Label="two words -m:10" ' + $option + ' -nr:false -v:m'
    $psi.CreateNoWindow = $true
    $psi.UseShellExecute = $false
    $psi.RedirectStandardOutput = $psi.RedirectStandardError = $true
    $psi.Environment['WorkbenchDotnetHost'] = $dotnet
    $psi.Environment['CustomAfterMicrosoftCommonTargets'] = "$path\Workbench.Resources.targets"
    $psi.Environment['WorkbenchBuildQueue'] = "$root\queue"
    $psi.Environment['WorkbenchBuildJobs'] = '1'
    $psi.Environment['WorkbenchBuildLimit'] = "$limit"
    $psi.Environment['WORKBENCH_RESOURCE_PROFILE'] = $profile
    $psi.Environment['DOTNET_PROCESSOR_COUNT'] = '2'
    $psi.Environment['MSBUILDDISABLENODEREUSE'] = '1'
    $p = [Diagnostics.Process]::Start($psi)
    try {
        $stdout = $p.StandardOutput.ReadToEndAsync()
        $stderr = $p.StandardError.ReadToEndAsync()
        if (!$p.WaitForExit(20000)) { throw "Nested build blocked with $option" }
        $log = $stdout.Result + $stderr.Result
        if ($p.ExitCode -or !$log.Contains("nodes=$expected label=two words -m:10") -or
            !$log.Contains("child compiled") -or !$log.Contains("parent compiled")) { throw $log }
        Write-Host "Nested build completed with $option and $expected nodes"
    } finally {
        if (!$p.HasExited) { $p.Kill($true); $p.WaitForExit() }
        $p.Dispose()
    }
}
try {
    [IO.File]::WriteAllText("$root\Parent build.proj",@'
<Project>
  <ItemGroup><IntermediateAssembly Include="Parent.dll" /></ItemGroup>
  <Import Project="$(CustomAfterMicrosoftCommonTargets)" />
  <Target Name="NestedBuild" BeforeTargets="CoreCompile">
    <Message Importance="High" Text="nodes=$(MSBuildNodeCount) label=$(Label)" />
    <Exec Command="&quot;$(WorkbenchDotnetHost)&quot; msbuild Child.proj -t:CoreCompile -m:10 -nr:false -v:m" />
  </Target>
  <Target Name="CoreCompile"><Message Importance="High" Text="parent compiled" /></Target>
</Project>
'@)
    [IO.File]::WriteAllText("$root\Child.proj",@'
<Project>
  <ItemGroup><IntermediateAssembly Include="Child.dll" /></ItemGroup>
  <Import Project="$(CustomAfterMicrosoftCommonTargets)" />
  <Target Name="CoreCompile"><Message Importance="High" Text="child compiled" /></Target>
</Project>
'@)
    # First bypass the launcher so both processes request the same last slot.
    Test-NestedBuild $dotnet '-m:10' 1 10
    Test-NestedBuild $launcher '-m:10' 2 2
    Test-NestedBuild $launcher '"/MaxCpuCount:8"' 2 2
    Test-NestedBuild $launcher '-m:1' 2 1
} finally {
    if ([IO.Path]::GetDirectoryName($root) -eq [IO.Path]::GetTempPath().TrimEnd('\') -and
        (Split-Path $root -Leaf) -like 'WorkbenchNested-*') {
        Remove-Item -LiteralPath $root -Recurse -Force
    }
}
