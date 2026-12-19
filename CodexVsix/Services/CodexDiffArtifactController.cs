using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;

namespace CodexVsix.Services;

// Used on the UI thread so document updates cannot race a tab close.
internal sealed class CodexDiffArtifactController : IDisposable
{
    private readonly Dictionary<string, (ICodexDiffWindow Window, Action OnClosed, string Directory)> _windows = new(StringComparer.Ordinal);
    private readonly Func<PatchIndex, string, ICodexDiffWindow?> _openComparison;

    internal CodexDiffArtifactController(Func<PatchIndex, string, ICodexDiffWindow?> openComparison)
    {
        _openComparison = openComparison;
    }

    internal bool IsOpen(string key) => _windows.TryGetValue(key, out var entry) && entry.Window.IsOpen;
    internal int OpenWindowCount => _windows.Count;

    internal void Show(string key, PatchIndex patch, string workingDirectory)
    {
        if (patch.Paths.Count == 0) return;
        if (!_windows.TryGetValue(key, out var entry) || !entry.Window.IsOpen
            || !string.Equals(entry.Directory, workingDirectory, StringComparison.OrdinalIgnoreCase))
        {
            RemoveWindow(key);
            var window = _openComparison(patch, workingDirectory);
            if (window is null) return;
            entry = (window, () => RemoveWindow(key), workingDirectory);
            _windows.Add(key, entry);
            window.Closed += entry.OnClosed;
        }
        else entry.Window.SetPatch(patch);

        entry.Window.Show();
    }

    internal void UpdateIfOpen(string key, PatchIndex patch)
    {
        if (IsOpen(key)) _windows[key].Window.SetPatch(patch);
    }

    private void RemoveWindow(string key)
    {
        if (_windows.TryGetValue(key, out var entry))
        {
            entry.Window.Closed -= entry.OnClosed;
            _windows.Remove(key);
        }
    }

    public void Dispose()
    {
        foreach (var entry in _windows.Values) entry.Window.Closed -= entry.OnClosed;
        _windows.Clear();
    }

    internal static IEnumerable<FileDiff> Parse(string? content)
    {
        var index = Index(content ?? string.Empty);
        return index.Paths.Select(path => index.ReadFile(path)!);
    }

    internal static PatchIndex Index(string content, CancellationToken cancellationToken = default)
    {
        var files = new Dictionary<string, PatchSection>(StringComparer.Ordinal);
        var paths = new List<string>();
        string? beforePath = null;
        string? afterPath = null;
        var sectionStart = 0;
        var hasHunk = false;

        void CompleteSection(int end)
        {
            var path = afterPath ?? beforePath;
            if (path is null || !hasHunk) return;
            if (!files.ContainsKey(path)) paths.Add(path);
            files[path] = new PatchSection(sectionStart, end - sectionStart, beforePath == afterPath);
        }

        for (var start = 0; start < content.Length;)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var end = content.IndexOf('\n', start);
            if (end < 0) end = content.Length;
            var length = end - start;
            if (length > 0 && content[end - 1] == '\r') length--;

            if (StartsAt(content, start, length, "diff --git "))
            {
                CompleteSection(start);
                sectionStart = start;
                beforePath = afterPath = null;
                hasHunk = false;
            }
            else if (StartsAt(content, start, length, "@@ ")) hasHunk = true;
            else if (!hasHunk && StartsAt(content, start, length, "--- "))
            {
                beforePath = ReadPath(content.Substring(start + 4, length - 4));
            }
            else if (!hasHunk && StartsAt(content, start, length, "+++ "))
            {
                afterPath = ReadPath(content.Substring(start + 4, length - 4));
            }
            start = end + 1;
        }

        CompleteSection(content.Length);
        return new PatchIndex(content, paths, files);
    }

    private static bool StartsAt(string content, int start, int length, string prefix) =>
        length >= prefix.Length && string.CompareOrdinal(content, start, prefix, 0, prefix.Length) == 0;

    private static FileDiff ReadSection(string path, bool samePath, string content, CancellationToken cancellationToken)
    {
        var before = new List<string>();
        var after = new List<string>();
        var hunks = new List<string>();
        var previousPrefix = '\0';
        var inHunk = false;
        foreach (var line in content.Replace("\r\n", "\n").Split('\n'))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (line.StartsWith("@@ ", StringComparison.Ordinal))
            {
                inHunk = true;
                hunks.Add(line);
            }
            else if (inHunk && line.Length > 0)
            {
                if (line[0] == '\\' && line == "\\ No newline at end of file")
                {
                    hunks.Add(line);
                    if ((previousPrefix == ' ' || previousPrefix == '-') && before.Count > 0) before[before.Count - 1] = before.Last().TrimEnd('\n');
                    if ((previousPrefix == ' ' || previousPrefix == '+') && after.Count > 0) after[after.Count - 1] = after.Last().TrimEnd('\n');
                    continue;
                }

                previousPrefix = line[0];
                if (previousPrefix == ' ' || previousPrefix == '-') before.Add(line.Substring(1) + "\n");
                if (previousPrefix == ' ' || previousPrefix == '+') after.Add(line.Substring(1) + "\n");
                if (previousPrefix == ' ' || previousPrefix == '-' || previousPrefix == '+') hunks.Add(line);
            }
        }

        return BuildFileDiff(path, samePath, before, after, hunks);
    }

    private static FileDiff BuildFileDiff(string path, bool samePath, List<string> before, List<string> after, List<string> hunks)
    {
        var oldText = string.Concat(before);
        var newText = string.Concat(after);
        // Only a modification with a plain, identical Git path can be reversed here.
        var invalidChars = Path.GetInvalidFileNameChars();
        var safePath = path.Split('/').All(segment => segment.Length != 0
            && !string.Equals(segment, ".git", StringComparison.OrdinalIgnoreCase)
            && !segment.EndsWith(".", StringComparison.Ordinal) && !segment.EndsWith(" ", StringComparison.Ordinal)
            && segment.IndexOfAny(invalidChars) < 0 && segment.IndexOfAny(new[] { '[', ']' }) < 0);
        var patch = samePath && safePath && oldText != newText
            ? $"--- a/{path}\t\n+++ b/{path}\t\n{string.Join("\n", hunks)}\n"
            : null;
        return new FileDiff(path, oldText, newText, patch);
    }

    private static string? ReadPath(string header)
    {
        var path = header.Split('\t')[0].Trim('"');
        if (path == "/dev/null") return null;
        return path.StartsWith("a/", StringComparison.Ordinal) || path.StartsWith("b/", StringComparison.Ordinal)
            ? path.Substring(2) : path;
    }

    internal sealed class FileDiff
    {
        internal FileDiff(string path, string before, string after, string? reversePatch, int? expectedLine = null)
        {
            Path = path;
            Before = before;
            After = after;
            Patch = reversePatch;
            ExpectedLine = expectedLine;
        }

        internal string Path { get; }
        internal string Before { get; }
        internal string After { get; }
        internal string? Patch { get; }
        internal int? ExpectedLine { get; }
        internal bool CanUndo => Patch is not null;

        internal IEnumerable<(int Line, string Text)> ExpectedSections(bool reverse, CancellationToken cancellationToken)
        {
            if (Patch is null) yield break;
            var matches = Regex.Matches(Patch, @"^@@ -([0-9]+)(?:,[0-9]+)? \+([0-9]+)(?:,[0-9]+)? @@", RegexOptions.Multiline);
            for (var index = 0; index < matches.Count; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var match = matches[index];
                var end = index + 1 < matches.Count ? matches[index + 1].Index : Patch.Length;
                var section = ReadSection(Path, true, Patch.Substring(match.Index, end - match.Index), cancellationToken);
                var line = int.TryParse(match.Groups[reverse ? 2 : 1].Value, out var value) ? value : 0;
                yield return (line, reverse ? section.After : section.Before);
            }
        }

        internal IReadOnlyList<DiffBlock> ReadBlocks(CancellationToken cancellationToken)
        {
            if (Patch is null) return Array.Empty<DiffBlock>();
            var matches = Regex.Matches(Patch, @"^@@ -[0-9]+(?:,[0-9]+)? \+([0-9]+)(?:,[0-9]+)? @@", RegexOptions.Multiline);
            if (matches.Count <= 1) return Array.Empty<DiffBlock>();
            var blocks = new List<DiffBlock>(matches.Count);
            for (var index = 0; index < matches.Count; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var match = matches[index];
                var end = index + 1 < matches.Count ? matches[index + 1].Index : Patch.Length;
                var text = Patch.Substring(match.Index, end - match.Index);
                var file = ReadSection(Path, true, text, cancellationToken);
                if (!int.TryParse(match.Groups[1].Value, out var line) || line < 1 ||
                    file.Before.Length == 0 || file.After.Length == 0 || file.Patch is null)
                    return Array.Empty<DiffBlock>();
                blocks.Add(new DiffBlock(line, file, text.Substring(text.IndexOf('\n') + 1)));
            }
            return blocks;
        }
    }

    internal sealed class DiffBlock
    {
        private readonly string _body;
        private readonly int _beforeCount;
        private readonly int _afterCount;

        internal DiffBlock(int line, FileDiff preview, string body)
        {
            Line = line;
            Preview = preview;
            _body = body;
            _beforeCount = CountLines(preview.Before);
            _afterCount = CountLines(preview.After);
        }

        internal int Line { get; }
        internal FileDiff Preview { get; }
        internal int UndoLineDelta => _beforeCount - _afterCount;

        internal FileDiff CreatePatch(int lineOffset)
        {
            var line = Line + lineOffset;
            var path = Preview.Path;
            var patch = FormattableString.Invariant(
                $"--- a/{path}\t\n+++ b/{path}\t\n@@ -{line},{_beforeCount} +{line},{_afterCount} @@\n{_body}");
            return new FileDiff(path, Preview.Before, Preview.After, patch, expectedLine: line);
        }

        private static int CountLines(string text) => text.Count(character => character == '\n') + (text.EndsWith("\n", StringComparison.Ordinal) ? 0 : 1);
    }

    internal readonly struct PatchSection
    {
        internal PatchSection(int start, int length, bool samePath)
        {
            Start = start;
            Length = length;
            SamePath = samePath;
        }

        internal int Start { get; }
        internal int Length { get; }
        internal bool SamePath { get; }
    }

    internal sealed class PatchIndex
    {
        private readonly string _content;
        private readonly Dictionary<string, PatchSection> _files;

        internal PatchIndex(string content, List<string> paths, Dictionary<string, PatchSection> files)
        {
            _content = content;
            Paths = paths.AsReadOnly();
            _files = files;
        }

        internal IReadOnlyList<string> Paths { get; }

        internal FileDiff? ReadFile(string path, CancellationToken cancellationToken = default) =>
            _files.TryGetValue(path, out var section)
                ? ReadSection(path, section.SamePath, _content.Substring(section.Start, section.Length), cancellationToken)
                : null;

        internal bool HasSameFile(PatchIndex? previous, string path) =>
            previous is not null && _files.TryGetValue(path, out var current)
            && previous._files.TryGetValue(path, out var old)
            && current.Length == old.Length
            && string.CompareOrdinal(_content, current.Start, previous._content, old.Start, current.Length) == 0;
    }
}

internal interface ICodexDiffWindow
{
    event Action? Closed;
    bool IsOpen { get; }
    void SetPatch(CodexDiffArtifactController.PatchIndex patch);
    void Show();
}
