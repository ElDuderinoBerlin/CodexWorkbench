#Requires -Version 7.4
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot
$codex=Test-Path "$root\CodexGitWorker"
$here=if($codex){"$root\CodexGitWorker\Workbench.Resources.targets"}else{"$root\ClaudeWorker\Workbench.Resources.targets"}
$sibling=if($codex){"$root\..\claude-visual-studio-extension\ClaudeWorker\Workbench.Resources.targets"}else{"$root\..\codex-visual-studio-extension\CodexGitWorker\Workbench.Resources.targets"}
if(!(Test-Path $sibling)){$sibling=$here}
$temp=[IO.Directory]::CreateTempSubdirectory("WorkbenchSolutions-").FullName
$queue=Join-Path $temp 'tickets'
$children=[Collections.Generic.List[object]]::new()
try{
 foreach($s in 'codex','claude'){
   $dir=[IO.Directory]::CreateDirectory((Join-Path $temp $s)).FullName
   foreach($pr in 'One','Two','Three'){
    $sub=[IO.Directory]::CreateDirectory((Join-Path $dir $pr)).FullName
    [IO.File]::WriteAllText("$sub\$pr.csproj",@'
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><TargetFramework>net11.0</TargetFramework><NuGetAudit>false</NuGetAudit></PropertyGroup>
  <Target Name="Started" AfterTargets="BeforeBuild">
    <WriteLinesToFile File="started" Lines="working" />
  </Target>
  <Target Name="Completed" AfterTargets="Build">
    <WriteLinesToFile File="ended" Lines="finished" />
  </Target>
</Project>
'@)
    [IO.File]::WriteAllText("$sub\Class.cs",'public class MyClass { }')
   }
   [IO.File]::WriteAllText("$dir\Probe.slnx",'<Solution><Project Path="One/One.csproj"/><Project Path="Two/Two.csproj"/><Project Path="Three/Three.csproj"/></Solution>')
   dotnet restore "$dir\Probe.slnx" -p:NuGetAudit=false -m:2 -nr:false -v:q
   if($LASTEXITCODE){throw 'Restore failed'}
 }
 foreach($s in 'codex','claude'){
   $dir=Join-Path $temp $s
   $info=[Diagnostics.ProcessStartInfo]::new((Get-Command dotnet.exe).Source)
   $info.WorkingDirectory=$dir
   $info.CreateNoWindow=$true
   $info.RedirectStandardOutput=$info.RedirectStandardError=$true
   $info.Arguments="build Probe.slnx -c Release --no-restore -m:2 -nr:false -v:q"
   $info.Environment['CustomAfterMicrosoftCommonTargets']=if(($s -eq 'codex') -eq $codex){$here}else{$sibling}
   $info.Environment['WorkbenchBuildQueue']=$queue
   $info.Environment['WorkbenchBuildJobs']='1'
   $info.Environment['WorkbenchBuildLimit']='2'
   $info.Environment['WorkbenchUiTestLimit']='1'
   $info.Environment['DOTNET_PROCESSOR_COUNT']='2'
   $info.Environment['MSBUILDDISABLENODEREUSE']='1'
   $info.Environment['WorkbenchBuildGroup']="WorkbenchTest$([Guid]::NewGuid().ToString('N'))"
   $info.Environment['DOTNET_CLI_USE_MSBUILD_SERVER']='0'
   $p=[Diagnostics.Process]::Start($info)
   $children.Add([pscustomobject]@{Process=$p;Dir=$dir;Output=$p.StandardOutput.ReadToEndAsync();Error=$p.StandardError.ReadToEndAsync()})
 }
 $timer=[Diagnostics.Stopwatch]::StartNew()
 $observed=$false
 while($children.Process.HasExited -contains $false){
   if($timer.Elapsed.TotalSeconds -gt 60){Get-ChildItem $queue -Name;throw 'Deadlock'}
   if(Test-Path $queue){
     if(@(Get-ChildItem $queue -Filter '*.waiting.ticket').Count -gt 0){$observed=$true}
   }
   Start-Sleep -Milliseconds 100
 }
 $ranges=foreach($child in $children){
   if($child.Process.ExitCode){throw ($child.Output.Result+$child.Error.Result)}
   $start=Get-ChildItem $child.Dir -Filter started -Recurse|Sort-Object LastWriteTimeUtc
   $end=Get-ChildItem $child.Dir -Filter ended -Recurse|Sort-Object LastWriteTimeUtc
   if($start.Count -ne 3 -or $end.Count -ne 3){throw "incomplete build"}
   [pscustomobject]@{Solution=(Split-Path $child.Dir -Leaf);Start=$start[0].LastWriteTimeUtc;End=$end[-1].LastWriteTimeUtc}
 }
 $ranges=$ranges|Sort-Object Start
 $ranges|Format-Table -AutoSize
 if(!$observed -or $ranges[0].End -gt $ranges[1].Start){throw 'Expected serialized solutions'}
 "Two complete solutions, 3 projects each, no overlap"
}finally{
  foreach($child in $children){
    if(!$child.Process.HasExited){$child.Process.Kill($true);$child.Process.WaitForExit()}
    $child.Process.Dispose()
  }
  if ((Split-Path $temp -Leaf) -like 'WorkbenchSolutions-*' -and [IO.Path]::GetDirectoryName($temp) -eq [IO.Path]::GetTempPath().TrimEnd('\')) {
    Remove-Item -LiteralPath $temp -Recurse -Force
  }
}
