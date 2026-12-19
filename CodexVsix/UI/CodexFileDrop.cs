using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using CodexVsix.Services;
using Microsoft.VisualStudio;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;

namespace CodexVsix.UI;

internal static class CodexFileDrop
{
    private static readonly string[] SolutionItemFormats =
    {
        "CF_VSSTGPROJECTITEMS", "CF_VSREFPROJECTITEMS", "CF_VSPROJECTITEMS"
    };

    private static readonly HashSet<string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png", ".jpg", ".jpeg", ".gif", ".webp", ".bmp", ".ico", ".svg", ".tif", ".tiff", ".avif", ".heic", ".heif"
    };

    internal static bool IsSolutionExplorerDrop(IDataObject data) =>
        SolutionItemFormats.Any(format => data.GetDataPresent(format, false));

    internal static bool IsSupportedImage(string path) => Path.GetExtension(path).ToLowerInvariant() is
        ".png" or ".jpg" or ".jpeg" or ".gif" or ".webp" or ".bmp";

    internal static bool CanHandleNativeDrop(IDataObject data)
    {
        if (IsSolutionExplorerDrop(data)) return true;
        // Unsupported image formats retain the browser's existing drop behavior.
        return data.GetDataPresent(DataFormats.FileDrop, false)
            && data.GetData(DataFormats.FileDrop, false) is string[] files
            && files.Length > 0
            && files.All(path => IsSupportedImage(path) || !ImageExtensions.Contains(Path.GetExtension(path)));
    }

    internal static IEnumerable<string> GetNativePaths(IDataObject data)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        if (data.GetData(DataFormats.FileDrop, false) is string[] files && files.Length > 0)
            return ExistingFiles(files);

        var solution = Package.GetGlobalService(typeof(SVsSolution)) as IVsSolution;
        if (solution is null) return Array.Empty<string>();

        foreach (var format in SolutionItemFormats)
        {
            if (!data.GetDataPresent(format, false)) continue;
            var payload = data.GetData(format, false);
            var references = payload switch
            {
                string[] values => values,
                MemoryStream stream => ReadProjectReferences(stream.ToArray()),
                byte[] buffer => ReadProjectReferences(buffer),
                _ => Array.Empty<string>()
            };
            if (references.Count == 0) continue;

            var paths = new List<string>();
            foreach (var reference in references)
            {
                if (ErrorHandler.Succeeded(solution.GetItemOfProjref(reference, out var hierarchy,
                        out var itemId, out _, new VSUPDATEPROJREFREASON[1]))
                    && hierarchy is IVsProject project
                    && ErrorHandler.Succeeded(project.GetMkDocument(itemId, out var path)))
                    paths.Add(path);
            }
            return ExistingFiles(paths);
        }

        // Some project systems expose the selection but do not marshal their project references to WPF.
        return ExistingFiles(new SolutionContextService().GetSelectedItemPathsForPrompt(string.Empty));
    }

    internal static IReadOnlyList<string> ReadProjectReferences(byte[] bytes)
    {
        // DROPFILES begins with a byte offset and ends with the fWide flag.
        const int headerSize = 20;
        if (bytes.Length < headerSize) return Array.Empty<string>();
        var offset = BitConverter.ToInt32(bytes, 0);
        if (offset < headerSize || offset >= bytes.Length) return Array.Empty<string>();
        var encoding = BitConverter.ToInt32(bytes, 16) != 0 ? Encoding.Unicode : Encoding.Default;
        var strings = encoding.GetString(bytes, offset, bytes.Length - offset);
        var end = strings.IndexOf("\0\0", StringComparison.Ordinal);
        if (end < 0) return Array.Empty<string>();
        return strings.Substring(0, end)
            .Split(new[] { '\0' }, StringSplitOptions.RemoveEmptyEntries);
    }

    internal static IReadOnlyList<string> ExistingFiles(IEnumerable<string> paths) => paths
        .Where(path => !string.IsNullOrWhiteSpace(path) && Path.IsPathRooted(path) && File.Exists(path))
        .Select(Path.GetFullPath)
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .ToArray();
}
