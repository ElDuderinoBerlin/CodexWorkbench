param(
    [Parameter(Mandatory = $true)]
    [string]$WorkerPath
)

$ErrorActionPreference = 'Stop'
$worker = (Resolve-Path -LiteralPath $WorkerPath).Path
$temp = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
$root = Join-Path $temp ('codex-git-worker-check-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $root | Out-Null
$scratch = $root + '-temp'
$abandoned = Join-Path $scratch 'CodexVsix-turn-abandoned'
$recent = Join-Path $scratch 'CodexVsix-turn-recent'
New-Item -ItemType Directory -Path $abandoned, $recent | Out-Null
$process = $null

function Invoke-Git([string[]]$Arguments) {
    & git -C $root @Arguments
    if ($LASTEXITCODE -ne 0) { throw "Git returned $LASTEXITCODE for $($Arguments[0])." }
}

function Read-WorkerLine {
    $line = $process.StandardOutput.ReadLineAsync()
    if (!$line.Wait(15000)) { throw 'The worker did not answer.' }
    return $line.GetAwaiter().GetResult()
}

try {
    Invoke-Git @('init', '-q')
    Invoke-Git @('config', 'core.autocrlf', 'false')
    [IO.File]::WriteAllText((Join-Path $root 'Keep.cs'), "keep before`n")
    [IO.File]::WriteAllText((Join-Path $root 'Undo ü.cs'), "committed`n")
    [IO.File]::WriteAllText((Join-Path $root 'Staged.cs'), "staged before`n")
    [IO.File]::WriteAllText((Join-Path $root '.gitignore'), "ignored.txt`n")
    Invoke-Git @('add', '--all')
    Invoke-Git @('-c', 'user.name=Worker test', '-c', 'user.email=codex@example.invalid', 'commit', '-qm', 'Fixture')
    [IO.File]::WriteAllText((Join-Path $root 'Undo ü.cs'), "existing local edit`n")
    [IO.File]::WriteAllText((Join-Path $root 'Staged.cs'), "existing staged edit`n")
    Invoke-Git @('add', 'Staged.cs')
    $index = (Get-FileHash -LiteralPath (Join-Path $root '.git/index')).Hash

    $start = [Diagnostics.ProcessStartInfo]::new($worker)
    $start.WorkingDirectory = $root
    $start.CreateNoWindow = $true
    $start.UseShellExecute = $false
    $start.RedirectStandardInput = $true
    $start.RedirectStandardOutput = $true
    $start.StandardOutputEncoding = [Text.Encoding]::UTF8
    $start.EnvironmentVariables['DOTNET_ROOT'] = (Join-Path $root 'no-dotnet-installed')
    $start.EnvironmentVariables['DOTNET_ROOT_X64'] = $start.EnvironmentVariables['DOTNET_ROOT']
    foreach ($name in 'TEMP', 'TMP', 'TMPDIR') { $start.EnvironmentVariables[$name] = $scratch }
    $object = Join-Path $abandoned 'object'
    [IO.File]::WriteAllText($object, 'source')
    [IO.File]::SetAttributes($object, [IO.FileAttributes]::ReadOnly)
    [IO.Directory]::SetLastWriteTimeUtc($abandoned, [DateTime]::UtcNow.AddDays(-2))
    $process = [Diagnostics.Process]::Start($start)
    if ((Read-WorkerLine) -ne 'ready') { throw 'The self-contained worker could not take the initial snapshot.' }

    [IO.File]::WriteAllText((Join-Path $root 'Keep.cs'), "keep after`n")
    [IO.File]::WriteAllText((Join-Path $root 'Undo ü.cs'), "undo after`n")
    [IO.File]::WriteAllText((Join-Path $root 'ignored.txt'), "ignored edit`n")
    $process.StandardInput.WriteLine('compare')
    $process.StandardInput.Close()
    $patch = Read-WorkerLine | ConvertFrom-Json
    if ($patch -notmatch '(?m)^-existing local edit$' -or $patch -notmatch '(?m)^\+undo after$' -or
        $patch -notmatch '(?m)^\+keep after$' -or $patch -match 'Staged\.cs|ignored\.txt|^-committed$') {
        throw 'The worker patch does not describe only the changes made after the snapshot.'
    }
    if (!$process.WaitForExit(15000) -or $process.ExitCode -ne 0) { throw 'The worker failed to exit normally.' }
    if ((Get-FileHash -LiteralPath (Join-Path $root '.git/index')).Hash -ne $index) { throw 'The worker changed the project index.' }

    $left = @(Get-ChildItem -LiteralPath $scratch -Directory -Filter 'CodexVsix-turn-*' | ForEach-Object Name)
    if (($left -join ',') -ne 'CodexVsix-turn-recent') { throw "The worker left temporary Git objects behind: $left" }

    # Closing the input without a comparison must clean up as well.
    $process.Dispose()
    $process = [Diagnostics.Process]::Start($start)
    if ((Read-WorkerLine) -ne 'ready') { throw 'The second snapshot failed.' }
    $process.StandardInput.Close()
    if (!$process.WaitForExit(15000) -or @(Get-ChildItem -LiteralPath $scratch -Directory).Count -ne 1) {
        throw 'A cancelled comparison left temporary Git objects behind.'
    }

    $patchPath = Join-Path $root 'worker.patch'
    [IO.File]::WriteAllText($patchPath, $patch)
    Invoke-Git @('apply', '--reverse', '--include=Undo ü.cs', $patchPath)
    if ([IO.File]::ReadAllText((Join-Path $root 'Undo ü.cs')) -ne "existing local edit`n" -or
        [IO.File]::ReadAllText((Join-Path $root 'Keep.cs')) -ne "keep after`n") {
        throw 'Reversing one file did not preserve the other file and restore the original local edit.'
    }

    Write-Output 'GIT_WORKER_TEST=PASS'
}
finally {
    if ($process) {
        $process.StandardInput.Close()
        if (!$process.WaitForExit(15000)) { $process.Kill() }
        $process.Dispose()
    }
    $fixture = [IO.Path]::GetFullPath($root)
    if ((Split-Path -Parent $fixture).TrimEnd('\', '/') -eq $temp.TrimEnd('\', '/') -and
        (Split-Path -Leaf $fixture) -like 'codex-git-worker-check-*') {
        Remove-Item -LiteralPath $fixture, $scratch -Recurse -Force
    }
}
