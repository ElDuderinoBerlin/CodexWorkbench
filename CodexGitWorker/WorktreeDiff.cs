using System.Diagnostics;
using System.Text;

namespace CodexGitWorker;

internal sealed class WorktreeDiff(string root) : IDisposable
{
    private const int MaxOutputCharacters = 4 * 1024 * 1024;
    private const string ScratchPrefix = "CodexVsix-turn-";
    private readonly string _scratch = Path.Combine(Path.GetTempPath(), ScratchPrefix + Guid.NewGuid().ToString("N"));
    private Dictionary<string, string>? _environment;
    private string? _userIndex;
    private string? _head;
    private string? _before;

    internal async Task<bool> CaptureAsync(CancellationToken cancellationToken)
    {
        // The chat request waits for this snapshot. Run the independent queries side by side.
        var head = ReadHeadAsync(cancellationToken);
        var status = ReadStatusAsync(cancellationToken);
        var paths = RunGitAsync(["rev-parse", "--path-format=absolute", "--git-path", "objects", "--git-path", "index"], cancellationToken);
        await Task.WhenAll(head, status, paths);
        if ((await paths)?.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) is not [var objectDirectory, var index]
            || !Directory.Exists(objectDirectory)) return false;
        _userIndex = index;

        var temporaryObjects = Path.Combine(_scratch, "objects");
        _environment = new Dictionary<string, string>
        {
            ["GIT_INDEX_FILE"] = Path.Combine(_scratch, "index"),
            ["GIT_OBJECT_DIRECTORY"] = temporaryObjects,
            // Git accepts C-style quoted entries in its path list.
            ["GIT_ALTERNATE_OBJECT_DIRECTORIES"] = '"' + objectDirectory.Replace('\\', '/') + '"'
        };

        _head = await head;
        _before = await CaptureTreeAsync(await status, cancellationToken);
        return _before is not null;
    }

    internal async Task<string?> CompareAsync(CancellationToken cancellationToken)
    {
        if (_before is null) return null;
        var head = ReadHeadAsync(cancellationToken);
        var status = ReadStatusAsync(cancellationToken);
        await Task.WhenAll(head, status);
        if (_head != await head) return null;
        var after = await CaptureTreeAsync(await status, cancellationToken);
        if (after is null || after == _before || _head != await ReadHeadAsync(cancellationToken)) return null;

        return await RunGitAsync(["-c", "core.quotepath=false", "-c", "core.bigFileThreshold=2m", "diff",
            "--patch", "--no-color", "--no-ext-diff", "--no-textconv", "--no-renames", "--src-prefix=a/", "--dst-prefix=b/",
            _before, after, "--"], cancellationToken, isolated: true);
    }

    private async Task<string?> ReadHeadAsync(CancellationToken cancellationToken) =>
        (await RunGitAsync(["rev-parse", "--verify", "HEAD"], cancellationToken))?.Trim();

    private Task<string?> ReadStatusAsync(CancellationToken cancellationToken) =>
        RunGitAsync(["status", "--porcelain=v1", "-z", "--untracked-files=normal", "--ignore-submodules=all"], cancellationToken);

    private async Task<string?> CaptureTreeAsync(string? status, CancellationToken cancellationToken)
    {
        if (status is null) return null;
        if (status.Length == 0 && _head is not null) return _head;

        // The temporary index and object directory are independent of the user's staging area.
        Directory.CreateDirectory(_environment!["GIT_OBJECT_DIRECTORY"]);
        if (!File.Exists(_environment["GIT_INDEX_FILE"]) && !CopyIndex() &&
            await RunGitAsync(["read-tree", _head ?? "--empty"], cancellationToken, isolated: true) is null) return null;
        if (await RunGitAsync(["add", "--all", "--", "."], cancellationToken, isolated: true) is null) return null;
        return (await RunGitAsync(["write-tree"], cancellationToken, isolated: true))?.Trim();
    }

    // The index records size and time of every file. A copy lets Git read only the files that changed.
    // The copy keeps its write time, which Git needs to recognize files saved in the same moment.
    private bool CopyIndex()
    {
        var copy = _environment!["GIT_INDEX_FILE"];
        try
        {
            if (!File.Exists(_userIndex)) return false;
            File.Copy(_userIndex, copy, overwrite: true);
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            File.Delete(copy);
            return false;
        }
    }

    private async Task<string?> RunGitAsync(string[] arguments, CancellationToken cancellationToken, bool isolated = false)
    {
        var startInfo = new ProcessStartInfo("git")
        {
            WorkingDirectory = root,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8
        };
        foreach (var argument in new[] { "--no-optional-locks", "-c", "core.fsmonitor=false", "-c", "core.splitIndex=false" }.Concat(arguments))
            startInfo.ArgumentList.Add(argument);
        if (isolated)
        {
            foreach (var variable in _environment!) startInfo.Environment[variable.Key] = variable.Value;
        }

        using var process = Process.Start(startInfo);
        if (process is null) return null;
        using var terminate = cancellationToken.Register(() =>
        {
            try { process.Kill(entireProcessTree: true); }
            catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception) { }
        });
        var output = ReadBoundedAsync(process.StandardOutput, cancellationToken);
        var errors = process.StandardError.BaseStream.CopyToAsync(Stream.Null, cancellationToken);
        await Task.WhenAll(output, errors, process.WaitForExitAsync(cancellationToken));
        return process.ExitCode == 0 ? await output : null;
    }

    private static async Task<string?> ReadBoundedAsync(StreamReader stream, CancellationToken cancellationToken)
    {
        var buffer = new char[8192];
        var result = new StringBuilder();
        var truncated = false;
        int length;
        while ((length = await stream.ReadAsync(buffer, cancellationToken)) != 0)
        {
            if (result.Length + length > MaxOutputCharacters) truncated = true;
            if (!truncated) result.Append(buffer, 0, length);
        }
        return truncated ? null : result.ToString();
    }

    public void Dispose()
    {
        DeleteScratch(_scratch);
        try
        {
            // An aborted worker or an older version may have left copies of source files behind.
            var budget = Stopwatch.StartNew();
            foreach (var abandoned in Directory.EnumerateDirectories(Path.GetTempPath(), ScratchPrefix + "*"))
            {
                if (budget.Elapsed > TimeSpan.FromSeconds(3)) break;
                if (Directory.GetLastWriteTimeUtc(abandoned) < DateTime.UtcNow.AddDays(-1)) DeleteScratch(abandoned);
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private static void DeleteScratch(string directory)
    {
        try
        {
            if (!Directory.Exists(directory)) return;
            // Git marks its loose objects read-only, which prevents deletion on Windows.
            foreach (var file in Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories))
            {
                var attributes = File.GetAttributes(file);
                if ((attributes & FileAttributes.ReadOnly) != 0)
                    File.SetAttributes(file, attributes & ~FileAttributes.ReadOnly);
            }
            Directory.Delete(directory, recursive: true);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
