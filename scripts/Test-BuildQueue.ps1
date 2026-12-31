#Requires -Version 7.4
$ErrorActionPreference='Stop'
$root = if ($PSScriptRoot) {Split-Path $PSScriptRoot} else { $PWD.Path }
$targets = if (Test-Path "$root\CodexGitWorker") { "$root\CodexGitWorker\Workbench.Resources.targets" } else { "$root\ClaudeWorker\Workbench.Resources.targets" }
$temp=[IO.Directory]::CreateTempSubdirectory("WorkbenchQueue-").FullName
$queue=Join-Path $temp 'tickets'
$children=[Collections.Generic.List[object]]::new()
function Start-QueueBuild([string]$name,[int]$limit=1,[string]$source=$targets) {
  $dir=[IO.Directory]::CreateDirectory((Join-Path $temp $name)).FullName
  [IO.File]::WriteAllText("$dir\Build.proj",@'
<Project>
  <Import Project="$(CustomAfterMicrosoftCommonTargets)" />
  <Target Name="BeforeBuild">
    <WriteLinesToFile File="started" Lines="working" />
    <Exec Command="powershell.exe -NoProfile -NonInteractive -Command &quot;while (!(Test-Path 'continue')) { Start-Sleep -Milliseconds 100 }&quot;" />
    <WriteLinesToFile File="ended" Lines="finished" />
  </Target>
</Project>
'@)
  $info=[Diagnostics.ProcessStartInfo]::new((Get-Command dotnet.exe).Source)
  $info.WorkingDirectory=$dir
  $info.CreateNoWindow=$true
  $info.RedirectStandardOutput=$info.RedirectStandardError=$true
  $info.Arguments="msbuild Build.proj /nologo /nr:false /v:q /t:BeforeBuild"
  $info.Environment['CustomAfterMicrosoftCommonTargets']=$source
  if ($limit -gt 0) {
    $info.Environment['WorkbenchBuildQueue']=$queue
    $info.Environment['WorkbenchBuildJobs']="$limit"
  } else {
    [void]$info.Environment.Remove('WorkbenchBuildQueue')
    [void]$info.Environment.Remove('WorkbenchBuildJobs')
  }
  $p=[Diagnostics.Process]::Start($info)
  $child=[pscustomobject]@{Process=$p;Dir=$dir;Output=$p.StandardOutput.ReadToEndAsync();Error=$p.StandardError.ReadToEndAsync()}
  $children.Add($child)
  return $child
}
function Wait-QueueBuild($job,[switch]$Pending) {
  $timer=[Diagnostics.Stopwatch]::StartNew()
  while($timer.Elapsed.TotalSeconds -lt 30) {
    if($job.Process.HasExited){throw ($job.Output.Result+$job.Error.Result)}
    if($Pending){
      if(Test-Path "$($job.Dir)\started"){throw 'Build started before its turn'}
      if(Get-ChildItem -LiteralPath $queue -Filter "*.$($job.Process.Id).*.waiting.ticket"){return}
    }elseif(Test-Path "$($job.Dir)\started"){return}
    Start-Sleep -Milliseconds 80
  }
  throw "Build timeout $($job.Dir)"
}
function Complete-QueueBuild($job) {
  [IO.File]::WriteAllText("$($job.Dir)\continue","ok")
  if (!$job.Process.WaitForExit(12000) -or $job.Process.ExitCode -ne 0 -or !(Test-Path "$($job.Dir)\ended")) {throw 'Build failed to finish'}
}
try {
  $a=Start-QueueBuild A
  Wait-QueueBuild $a
  $b=Start-QueueBuild B
  Wait-QueueBuild $b -Pending
  $c=Start-QueueBuild C
  Wait-QueueBuild $c -Pending
  Complete-QueueBuild $a
  Wait-QueueBuild $b
  Wait-QueueBuild $c -Pending
  $b.Process.Kill($true)
  $b.Process.WaitForExit()
  Wait-QueueBuild $c
  $d=Start-QueueBuild D 0
  Wait-QueueBuild $d
  Complete-QueueBuild $d
  Complete-QueueBuild $c
  $e=Start-QueueBuild E 2
  $f=Start-QueueBuild F 2
  Wait-QueueBuild $e
  Wait-QueueBuild $f
  Complete-QueueBuild $e
  Complete-QueueBuild $f
  # A sandbox can deny access to the queue. The build continues without it.
  $folder=$queue
  $queue=Join-Path $temp 'blocked'
  [IO.File]::WriteAllText($queue,'')
  $g=Start-QueueBuild G
  Wait-QueueBuild $g
  Complete-QueueBuild $g
  $queue=$folder
  Write-Host "Build FIFO, termination recovery, opt-out, two concurrent builds and an unavailable queue passed."
} finally {
  foreach($child in $children) {
    if(!$child.Process.HasExited){$child.Process.Kill($true);$child.Process.WaitForExit()}
    $child.Process.Dispose()
  }
  if ((Split-Path $temp -Leaf) -like 'WorkbenchQueue-*' -and [IO.Path]::GetDirectoryName($temp) -eq [IO.Path]::GetTempPath().TrimEnd('\')) {
    Remove-Item -LiteralPath $temp -Recurse -Force
  }
}
