using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CodexVsix.Services;
using Newtonsoft.Json.Linq;
using Xunit;

namespace CodexVsix.Tests;

public sealed class CodexGitServiceTests
{
    [Fact]
    public async Task ReturnsCyberVinciCompatibleOriginAndStableMetadata()
    {
        using var directory = new TemporaryDirectory();
        RunGit(directory.Path, "init");
        RunGit(directory.Path, "config user.email codex-vsix@example.invalid");
        RunGit(directory.Path, "config user.name CodexVsix");
        RunGit(directory.Path, "checkout -b main");
        File.WriteAllText(Path.Combine(directory.Path, "tracked.txt"), "tracked");
        RunGit(directory.Path, "add tracked.txt");
        RunGit(directory.Path, "commit -m initial");
        RunGit(directory.Path, "remote add origin https://example.invalid/owner/repository.git");

        var service = new CodexGitService();
        var origins = await service.GetOriginsAsync(
            new JObject { ["dirs"] = new JArray(directory.Path) },
            directory.Path,
            CancellationToken.None);

        var origin = Assert.Single((JArray)origins["origins"]!);
        Assert.Equal(Path.GetFullPath(directory.Path), origin["root"]?.Value<string>());
        Assert.Equal("https://example.invalid/owner/repository.git", origin["originUrl"]?.Value<string>());
        Assert.False(string.IsNullOrWhiteSpace(origins["homeDir"]?.Value<string>()));

        var metadata = Assert.IsType<JObject>(await service.HandleWorkerRequestAsync(
            "stable-metadata",
            new JObject { ["cwd"] = directory.Path },
            directory.Path,
            CancellationToken.None));
        Assert.True(metadata["isRepo"]?.Value<bool>());
        Assert.Equal("main", metadata["branch"]?.Value<string>());
        Assert.Equal(0, metadata["aheadCount"]?.Value<int>());
        Assert.Equal(0, metadata["behindCount"]?.Value<int>());
    }

    [Fact]
    public async Task ReportsUntrackedFilesUsingWorkerEnvelopeValueShape()
    {
        using var directory = new TemporaryDirectory();
        RunGit(directory.Path, "init");
        File.WriteAllText(Path.Combine(directory.Path, "untracked.txt"), "untracked");

        var service = new CodexGitService();
        var status = Assert.IsType<JObject>(await service.HandleWorkerRequestAsync(
            "status-summary",
            new JObject { ["cwd"] = directory.Path },
            directory.Path,
            CancellationToken.None));

        Assert.Equal("success", status["type"]?.Value<string>());
        Assert.Equal(1, status["untrackedCount"]?.Value<int>());
    }

    [Fact]
    public async Task PreparesCyberVinciCompatibleWorktreeSnapshot()
    {
        using var directory = new TemporaryDirectory();
        RunGit(directory.Path, "init");
        RunGit(directory.Path, "config user.email codex-vsix@example.invalid");
        RunGit(directory.Path, "config user.name CodexVsix");
        File.WriteAllText(Path.Combine(directory.Path, "tracked.txt"), "tracked");
        RunGit(directory.Path, "add tracked.txt");
        RunGit(directory.Path, "commit -m initial");

        var service = new CodexGitService();
        var snapshot = Assert.IsType<JObject>(await service.HandleHostRequestAsync(
            "prepare-worktree-snapshot",
            new JObject { ["cwd"] = directory.Path },
            directory.Path,
            CancellationToken.None));

        Assert.True(snapshot["success"]?.Value<bool>());
        Assert.Equal("application/gzip", snapshot["contentType"]?.Value<string>());
        var tarballPath = Assert.IsType<JValue>(snapshot["tarballPath"]).Value<string>();
        Assert.False(string.IsNullOrWhiteSpace(tarballPath));
        Assert.True(File.Exists(tarballPath));
        Assert.True(snapshot["size"]?.Value<long>() > 0);
        File.Delete(tarballPath!);

        var missingUpload = Assert.IsType<JObject>(await service.HandleHostRequestAsync(
            "upload-worktree-snapshot",
            new JObject(),
            directory.Path,
            CancellationToken.None));
        Assert.False(missingUpload["success"]?.Value<bool>());
    }

    [Fact]
    public async Task ImplementsCyberVinciBranchHistoryAndFileInspectionMethods()
    {
        using var directory = CreateRepositoryWithFeatureCommit();
        var service = new CodexGitService();
        var values = new JObject { ["cwd"] = directory.Path };

        var branchCommits = Assert.IsType<JObject>(await service.HandleWorkerRequestAsync(
            "branch-commits",
            new JObject
            {
                ["cwd"] = directory.Path,
                ["baseBranch"] = "main",
                ["branch"] = "feature/review"
            },
            directory.Path,
            CancellationToken.None));
        var commit = Assert.Single((JArray)branchCommits["commits"]!);
        Assert.Equal("feature commit", commit["subject"]?.Value<string>());

        var search = Assert.IsType<JObject>(await service.HandleWorkerRequestAsync(
            "search-branches",
            new JObject { ["cwd"] = directory.Path, ["query"] = "review" },
            directory.Path,
            CancellationToken.None));
        Assert.Contains("feature/review", ((JArray)search["branches"]!).Values<string>());

        var nearest = Assert.IsType<JObject>(await service.HandleWorkerRequestAsync(
            "nearest-ancestor-branch",
            new JObject { ["cwd"] = directory.Path, ["candidates"] = new JArray("main") },
            directory.Path,
            CancellationToken.None));
        Assert.Equal("main", nearest["branch"]?.Value<string>());

        var stats = Assert.IsType<JObject>(await service.HandleWorkerRequestAsync(
            "branch-diff-stats",
            new JObject { ["cwd"] = directory.Path, ["baseBranch"] = "main" },
            directory.Path,
            CancellationToken.None));
        Assert.Equal(1, stats["fileCount"]?.Value<int>());
        Assert.Equal(1, stats["additions"]?.Value<int>());

        var catFile = Assert.IsType<JObject>(await service.HandleWorkerRequestAsync(
            "cat-file",
            new JObject { ["cwd"] = directory.Path, ["oid"] = "HEAD", ["path"] = "tracked.txt" },
            directory.Path,
            CancellationToken.None));
        Assert.Equal("success", catFile["type"]?.Value<string>());
        Assert.Contains("feature line", catFile["contents"]?.Value<string>());

        var blame = Assert.IsType<JObject>(await service.HandleWorkerRequestAsync(
            "blame-file",
            new JObject { ["cwd"] = directory.Path, ["path"] = "tracked.txt" },
            directory.Path,
            CancellationToken.None));
        Assert.Equal("success", blame["type"]?.Value<string>());
        Assert.Equal(2, ((JArray)blame["lines"]!).Count);

        var setConfig = Assert.IsType<JObject>(await service.HandleWorkerRequestAsync(
            "set-config-value",
            new JObject { ["cwd"] = directory.Path, ["key"] = "codex.test", ["value"] = "enabled" },
            directory.Path,
            CancellationToken.None));
        Assert.True(setConfig["success"]?.Value<bool>());

        var config = Assert.IsType<JObject>(await service.HandleWorkerRequestAsync(
            "config-value",
            new JObject { ["cwd"] = directory.Path, ["key"] = "codex.test" },
            directory.Path,
            CancellationToken.None));
        Assert.Equal("enabled", config["value"]?.Value<string>());
    }

    [Fact]
    public async Task ImplementsCyberVinciReviewAndCommitDiffMethods()
    {
        using var directory = CreateRepositoryWithFeatureCommit();
        File.AppendAllText(Path.Combine(directory.Path, "tracked.txt"), "working line\n");
        var service = new CodexGitService();
        var values = new JObject { ["cwd"] = directory.Path, ["source"] = "unstaged" };

        var summary = Assert.IsType<JObject>(await service.HandleWorkerRequestAsync(
            "review-summary",
            values,
            directory.Path,
            CancellationToken.None));
        Assert.Equal("success", summary["type"]?.Value<string>());
        var file = Assert.Single((JArray)summary["files"]!);
        Assert.Equal("tracked.txt", file["path"]?.Value<string>());
        Assert.Equal(1, file["additions"]?.Value<int>());
        Assert.Equal(1, summary["stageCounts"]?["unstagedFileCount"]?.Value<int>());

        var reviewDiff = Assert.IsType<JObject>(await service.HandleWorkerRequestAsync(
            "review-diff",
            new JObject
            {
                ["cwd"] = directory.Path,
                ["source"] = "unstaged",
                ["files"] = new JArray(new JObject { ["path"] = "tracked.txt" })
            },
            directory.Path,
            CancellationToken.None));
        Assert.Contains("working line", reviewDiff["diffs"]?["tracked.txt"]?["diff"]?.Value<string>());

        var search = Assert.IsType<JObject>(await service.HandleWorkerRequestAsync(
            "review-search",
            new JObject { ["cwd"] = directory.Path, ["source"] = "unstaged", ["query"] = "working line" },
            directory.Path,
            CancellationToken.None));
        Assert.Equal(1, search["totalMatches"]?.Value<int>());

        var patch = Assert.IsType<JObject>(await service.HandleWorkerRequestAsync(
            "review-patch",
            values,
            directory.Path,
            CancellationToken.None));
        Assert.Equal("success", patch["diff"]?["type"]?.Value<string>());
        Assert.Contains("working line", patch["diff"]?["unifiedDiff"]?.Value<string>());

        var commitDiff = Assert.IsType<JObject>(await service.HandleWorkerRequestAsync(
            "commit-message-diff",
            new JObject { ["cwd"] = directory.Path, ["includeUnstaged"] = true },
            directory.Path,
            CancellationToken.None));
        Assert.Equal("success", commitDiff["type"]?.Value<string>());
        Assert.Contains("working line", commitDiff["unifiedDiff"]?.Value<string>());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ReviewDiffPreservesRenameAndEdits(bool editAfterRename)
    {
        using var directory = CreateRepositoryWithFeatureCommit();
        var oldPath = Path.Combine(directory.Path, "tracked.txt");
        File.AppendAllLines(oldPath, Enumerable.Range(1, 24).Select(line => "unchanged content line " + line));
        RunGit(directory.Path, "add tracked.txt");
        RunGit(directory.Path, "commit -m baseline");
        RunGit(directory.Path, "mv tracked.txt renamed.txt");
        if (editAfterRename)
        {
            File.AppendAllText(Path.Combine(directory.Path, "renamed.txt"), "new content\n");
            RunGit(directory.Path, "add renamed.txt");
        }

        var service = new CodexGitService();
        var values = new JObject { ["source"] = "staged" };
        var summary = await service.HandleWorkerRequestAsync("review-summary", values, directory.Path, CancellationToken.None);
        var file = Assert.Single(Assert.IsType<JArray>(summary?["files"]));
        Assert.Equal("tracked.txt", file["previousPath"]?.Value<string>());
        values["paths"] = new JArray("renamed.txt");
        var response = await service.HandleWorkerRequestAsync("review-diff", values, directory.Path, CancellationToken.None);
        var diff = Assert.IsType<string>(response?["diffs"]?["renamed.txt"]?["diff"]?.Value<string>());
        Assert.Contains("rename from tracked.txt", diff);
        Assert.Contains("rename to renamed.txt", diff);
        if (editAfterRename) Assert.Contains("+new content", diff);
    }

    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    public async Task BatchedReviewKeepsDiffsAndSearchMatchesWithTheirFiles(string newline)
    {
        using var directory = CreateRepositoryWithFeatureCommit();
        File.WriteAllText(Path.Combine(directory.Path, "Datei ü.txt"), "file baseline" + newline);
        File.WriteAllBytes(Path.Combine(directory.Path, "binary.dat"), new byte[] { 0, 1, 2, 3 });
        RunGit(directory.Path, "add .");
        RunGit(directory.Path, "commit -m baseline");
        RunGit(directory.Path, "mv tracked.txt \"renamed file.txt\"");
        File.WriteAllText(Path.Combine(directory.Path, "Datei ü.txt"), "unique match" + newline);
        File.WriteAllBytes(Path.Combine(directory.Path, "binary.dat"), new byte[] { 0, 5, 6, 7 });
        RunGit(directory.Path, "add .");

        var service = new CodexGitService();
        var values = new JObject
        {
            ["source"] = "staged",
            ["paths"] = new JArray("Datei ü.txt", "renamed file.txt", "binary.dat", "missing.txt")
        };
        var diffs = (await service.HandleWorkerRequestAsync("review-diff", values, directory.Path, CancellationToken.None))?["diffs"];
        Assert.Contains("rename from tracked.txt", diffs?["renamed file.txt"]?["diff"]?.Value<string>());
        Assert.Contains("Binary files", diffs?["binary.dat"]?["diff"]?.Value<string>());
        Assert.Contains("unique match", diffs?["Datei ü.txt"]?["diff"]?.Value<string>());
        Assert.Equal("", diffs?["missing.txt"]?["diff"]?.Value<string>());
        values["query"] = "unique match";
        var search = await service.HandleWorkerRequestAsync("review-search", values, directory.Path, CancellationToken.None);
        var match = Assert.Single(Assert.IsType<JArray>(search?["matches"]));
        Assert.Equal("Datei ü.txt", match["path"]?.Value<string>());
        Assert.Equal("+unique match", match["line"]?.Value<string>());
        Assert.Equal(1, search?["totalMatches"]?.Value<int>());
    }

    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    public async Task InlineUndoAndRedoApplyOnlyTheDisplayedHunkAndRejectDivergence(string newline)
    {
        using var directory = CreateRepositoryWithFeatureCommit();
        const string patch = "diff --git a/tracked.txt b/tracked.txt\n--- a/tracked.txt\n+++ b/tracked.txt\n" +
            "@@ -1,3 +1,3 @@\n initial line\n-feature line\n+review change\n stable context\n";
        var file = Assert.Single(CodexDiffArtifactController.Parse(patch));
        var path = Path.Combine(directory.Path, "tracked.txt");
        var service = new CodexGitService();
        string Lines(params string[] values) => string.Join(newline, values) + newline;
        File.WriteAllText(path, Lines("initial line", "review change", "stable context", "unrelated edit"));

        Task<string?> ApplyAsync(bool reverse, bool unsaved = false) =>
            service.ApplyFileReviewAsync(directory.Path, file, reverse, _ => Task.FromResult(unsaved), CancellationToken.None);
        Assert.NotNull(await ApplyAsync(reverse: true, unsaved: true));
        Assert.Contains("review change", File.ReadAllText(path));
        Assert.Null(await ApplyAsync(reverse: true));
        Assert.Equal(Lines("initial line", "feature line", "stable context", "unrelated edit"), File.ReadAllText(path));
        Assert.NotNull(await ApplyAsync(reverse: false, unsaved: true));
        Assert.Null(await ApplyAsync(reverse: false));
        Assert.Equal(Lines("initial line", "review change", "stable context", "unrelated edit"), File.ReadAllText(path));

        File.WriteAllText(path, Lines("initial line", "manually changed"));
        Assert.NotNull(await ApplyAsync(reverse: true));
        Assert.NotNull(await ApplyAsync(reverse: false));
        Assert.Equal(Lines("initial line", "manually changed"), File.ReadAllText(path));
    }

    [Theory]
    [InlineData("\n", false)]
    [InlineData("\r\n", false)]
    [InlineData("\n", true)]
    [InlineData("\r\n", true)]
    public async Task WholeFileActionsRejectRelocatedHunks(string newline, bool multiple)
    {
        using var directory = CreateRepositoryWithFeatureCommit();
        var patch = "--- a/tracked.txt\n+++ b/tracked.txt\n@@ -1,3 +1,3 @@\n a\n-old\n+new\n b\n";
        if (multiple) patch += "@@ -8,3 +8,3 @@\n c\n-before\n+after\n d\n";
        var file = Assert.Single(CodexDiffArtifactController.Parse(patch));
        var path = Path.Combine(directory.Path, file.Path);
        var service = new CodexGitService();
        foreach (var reverse in new[] { true, false })
        {
            var content = string.Join(newline, new[] { "a", multiple ? (reverse ? "new" : "old") : "manual", "b", "a",
                reverse ? "new" : "old", "b", "separator", "c", "manual", "d", "c", reverse ? "after" : "before", "d", "" });
            File.WriteAllText(path, content);
            var original = File.ReadAllBytes(path);
            Assert.NotNull(await service.ApplyFileReviewAsync(directory.Path, file, reverse, _ => Task.FromResult(false), CancellationToken.None));
            Assert.Equal(original, File.ReadAllBytes(path));
        }
    }

    [Theory]
    [InlineData("interrupted", "item/started", true, true)]
    [InlineData("interrupted", "item/completed", true, true)]
    [InlineData("interrupted", "item/started", false, false)]
    [InlineData("interrupted", null, true, false)]
    [InlineData("completed", "item/completed", true, true)]
    public async Task ShellTurnDiffShowsWorktreeEditsAfterCompletionOrStop(
        string status, string? shellEvent, bool edit, bool expectDiff)
    {
        using var directory = CreateRepositoryWithFeatureCommit();
        Assert.NotNull(CodexWorkerProcess.CreateStartInfo(directory.Path));

        var path = Path.Combine(directory.Path, "tracked.txt");
        File.WriteAllText(path, "existing local edit\nbefore\n");
        var displayed = 0;
        using var diffs = new CodexShellTurnDiffs(new CodexGitService(), (thread, root, patch) =>
        {
            displayed++;
            Assert.Equal("thread", thread);
            Assert.Equal(directory.Path, root);
            Assert.Equal("tracked.txt", Assert.Single(patch.Paths));
            var file = Assert.IsType<CodexDiffArtifactController.FileDiff>(patch.ReadFile("tracked.txt"));
            Assert.Equal("existing local edit\nbefore\n", file.Before);
            Assert.Equal("existing local edit\nafter\n", file.After);
            return Task.CompletedTask;
        });

        Assert.NotNull(await diffs.BeginAsync("thread", directory.Path, CancellationToken.None));
        var turn = new JObject { ["id"] = "turn" };
        var turnEvent = new JObject { ["threadId"] = "thread", ["turn"] = turn };
        await diffs.ObserveAsync("turn/started", turnEvent);
        if (shellEvent is not null)
        {
            await diffs.ObserveAsync(shellEvent, new JObject
            {
                ["threadId"] = "thread",
                ["turnId"] = "turn",
                ["item"] = new JObject { ["type"] = "commandExecution" }
            });
        }

        if (edit) File.WriteAllText(path, "existing local edit\nafter\n");
        turn["status"] = status;
        await diffs.ObserveAsync("turn/completed", turnEvent);
        await diffs.ObserveAsync("turn/completed", turnEvent);
        Assert.Equal(expectDiff ? 1 : 0, displayed);
    }

    [Fact]
    public async Task WholeFileActionsPermitEmptyFileAtTheExpectedBoundary()
    {
        using var directory = CreateRepositoryWithFeatureCommit();
        const string patch = "--- a/tracked.txt\n+++ b/tracked.txt\n@@ -0,0 +1 @@\n+new\n";
        var file = Assert.Single(CodexDiffArtifactController.Parse(patch));
        var path = Path.Combine(directory.Path, file.Path);
        var service = new CodexGitService();
        File.WriteAllText(path, "new\n");
        Assert.Null(await service.ApplyFileReviewAsync(directory.Path, file, true, _ => Task.FromResult(false), CancellationToken.None));
        Assert.Empty(File.ReadAllBytes(path));
        Assert.Null(await service.ApplyFileReviewAsync(directory.Path, file, false, _ => Task.FromResult(false), CancellationToken.None));
        Assert.Equal("new\n", File.ReadAllText(path));
        File.WriteAllText(path, "unrelated\n");
        Assert.NotNull(await service.ApplyFileReviewAsync(directory.Path, file, false, _ => Task.FromResult(false), CancellationToken.None));
        Assert.Equal("unrelated\n", File.ReadAllText(path));
    }

    [Fact]
    public async Task ConsecutiveShellTurnsCaptureIndependentChanges()
    {
        using var directory = CreateRepositoryWithFeatureCommit();
        Assert.NotNull(CodexWorkerProcess.CreateStartInfo(directory.Path));
        var path = Path.Combine(directory.Path, "tracked.txt");
        var displayed = new System.Collections.Concurrent.ConcurrentQueue<(string Before, string After)>();
        using var diffs = new CodexShellTurnDiffs(new CodexGitService(), (_, _, patch) =>
        {
            var file = Assert.IsType<CodexDiffArtifactController.FileDiff>(patch.ReadFile("tracked.txt"));
            displayed.Enqueue((file.Before, file.After));
            return Task.CompletedTask;
        });
        JObject Event(string id) => new JObject
        {
            ["threadId"] = "thread", ["turn"] = new JObject { ["id"] = id, ["status"] = "completed" },
            ["item"] = new JObject { ["type"] = "commandExecution" }
        };
        File.WriteAllText(path, "a\n");
        Assert.NotNull(await diffs.BeginAsync("thread", directory.Path, CancellationToken.None));
        await diffs.ObserveAsync("turn/started", Event("first"));
        await diffs.ObserveAsync("item/completed", Event("first"));
        File.WriteAllText(path, "b\n");
        var firstComparison = diffs.ObserveAsync("turn/completed", Event("first"));
        Assert.NotNull(await diffs.BeginAsync("thread", directory.Path, CancellationToken.None));
        await diffs.ObserveAsync("turn/started", Event("second"));
        await diffs.ObserveAsync("item/completed", Event("second"));
        File.WriteAllText(path, "c\n");
        await diffs.ObserveAsync("turn/completed", Event("second"));
        await firstComparison;
        Assert.Equal(2, displayed.Count);
        Assert.Contains(("a\n", "b\n"), displayed);
        Assert.Contains(("b\n", "c\n"), displayed);
    }

    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    public async Task InlineBlockActionsUseTheSelectedLocationAndAccountForAnEarlierUndo(string newline)
    {
        using var directory = CreateRepositoryWithFeatureCommit();
        const string patch = "--- a/tracked.txt\n+++ b/tracked.txt\n" +
            "@@ -1,3 +1,4 @@\n first\n-old first\n+new first\n+added\n first end\n" +
            "@@ -6,3 +7,3 @@\n second\n-old second\n+new second\n second end\n";
        var file = Assert.Single(CodexDiffArtifactController.Parse(patch));
        var blocks = file.ReadBlocks(CancellationToken.None);
        Assert.Equal(2, blocks.Count);
        var path = Path.Combine(directory.Path, file.Path);
        var service = new CodexGitService();
        string Lines(params string[] values) => string.Join(newline, values) + newline;
        var edited = Lines("first", "new first", "added", "first end", "middle", "middle", "second", "new second", "second end",
            "second", "new second", "second end");
        File.WriteAllText(path, edited);

        Task<string?> ApplyAsync(int block, int offset, bool reverse) =>
            service.ApplyFileReviewAsync(directory.Path, blocks[block].CreatePatch(offset), reverse, _ => Task.FromResult(false), CancellationToken.None);

        Assert.Null(await ApplyAsync(0, 0, reverse: true));
        Assert.Null(await ApplyAsync(1, blocks[0].UndoLineDelta, reverse: true));
        Assert.Equal(Lines("first", "old first", "first end", "middle", "middle", "second", "old second", "second end",
            "second", "new second", "second end"), File.ReadAllText(path));
        Assert.Null(await ApplyAsync(1, blocks[0].UndoLineDelta, reverse: false));
        Assert.Null(await ApplyAsync(0, 0, reverse: false));
        Assert.Equal(edited, File.ReadAllText(path));

        var conflict = Lines("first", "new first", "added", "first end", "middle", "middle", "second", "manually edited", "second end",
            "second", "new second", "second end");
        File.WriteAllText(path, conflict);
        Assert.NotNull(await ApplyAsync(1, 0, reverse: true));
        Assert.Equal(conflict, File.ReadAllText(path));
    }

    private static TemporaryDirectory CreateRepositoryWithFeatureCommit()
    {
        var directory = new TemporaryDirectory();
        RunGit(directory.Path, "init");
        RunGit(directory.Path, "config user.email codex-vsix@example.invalid");
        RunGit(directory.Path, "config user.name CodexVsix");
        RunGit(directory.Path, "checkout -b main");
        File.WriteAllText(Path.Combine(directory.Path, "tracked.txt"), "initial line\n");
        RunGit(directory.Path, "add tracked.txt");
        RunGit(directory.Path, "commit -m initial");
        RunGit(directory.Path, "checkout -b feature/review");
        File.AppendAllText(Path.Combine(directory.Path, "tracked.txt"), "feature line\n");
        RunGit(directory.Path, "add tracked.txt");
        RunGit(directory.Path, "commit -m \"feature commit\"");
        return directory;
    }

    private static void RunGit(string workingDirectory, string arguments)
    {
        using var process = Process.Start(new ProcessStartInfo
        {
            FileName = "git",
            Arguments = "-C \"" + workingDirectory + "\" " + arguments,
            WorkingDirectory = workingDirectory,
            CreateNoWindow = true,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        });
        Assert.NotNull(process);
        var stdout = process!.StandardOutput.ReadToEnd();
        var stderr = process.StandardError.ReadToEnd();
        process.WaitForExit();
        Assert.True(process.ExitCode == 0, stdout + stderr);
    }
}
