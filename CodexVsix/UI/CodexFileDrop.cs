using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using CodexVsix.Services;
using EnvDTE;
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

    private static readonly string[] ProjectFormats =
    {
        "CF_VSREFPROJECTS", "CF_VSSTGPROJECTS"
    };

    private static readonly HashSet<string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png", ".jpg", ".jpeg", ".gif", ".webp", ".bmp", ".ico", ".svg", ".tif", ".tiff", ".avif", ".heic", ".heif"
    };

    internal static bool IsSolutionExplorerDrop(IDataObject data) =>
        ProjectFormats.Concat(SolutionItemFormats).Any(format => data.GetDataPresent(format, false));

    internal static bool IsReferenceDrop(IDataObject data) =>
        IsSolutionExplorerDrop(data)
        || (data.GetDataPresent(DataFormats.FileDrop, false)
            && data.GetData(DataFormats.FileDrop, false) is string[] paths
            && paths.Length > 0 && paths.All(Directory.Exists));

    internal static DragDropEffects GetPreviewEffect(DragDropEffects allowed, bool referenceDrop)
    {
        if ((allowed & DragDropEffects.Copy) != 0) return DragDropEffects.Copy;
        if (!referenceDrop) return DragDropEffects.None;
        // Solution Explorer can offer only Link and Move for reference drops.
        // Negotiate an available hover effect so OLE calls Drop. The final
        // effect must be None in that case, since the chat only inserts text.
        if ((allowed & DragDropEffects.Link) != 0) return DragDropEffects.Link;
        return allowed & DragDropEffects.Move;
    }

    internal static bool IsSupportedImage(string path) => Path.GetExtension(path).ToLowerInvariant() is
        ".png" or ".jpg" or ".jpeg" or ".gif" or ".webp" or ".bmp";

    internal static bool CanHandleNativeDrop(IDataObject data)
    {
        if (IsSolutionExplorerDrop(data)) return true;
        // Unsupported image formats retain the browser's existing drop behavior.
        return data.GetDataPresent(DataFormats.FileDrop, false)
            && data.GetData(DataFormats.FileDrop, false) is string[] files
            && files.Length > 0
            && files.All(path => Directory.Exists(path) || IsSupportedImage(path) || !ImageExtensions.Contains(Path.GetExtension(path)));
    }

    internal static (IReadOnlyList<string> Files, IReadOnlyList<string> Names) GetNativeContent(IDataObject data)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        var files = new List<string>();
        var names = new List<string>();
        var nativeFiles = data.GetDataPresent(DataFormats.FileDrop, false)
            ? data.GetData(DataFormats.FileDrop, false) as string[] ?? Array.Empty<string>()
            : Array.Empty<string>();
        if (!IsSolutionExplorerDrop(data))
        {
            // Some Explorer implementations expose the solution node as a file drop.
            if (nativeFiles.Any(path => Path.GetExtension(path).Equals(".sln", StringComparison.OrdinalIgnoreCase)
                || Path.GetExtension(path).Equals(".slnx", StringComparison.OrdinalIgnoreCase))
                && Package.GetGlobalService(typeof(SVsSolution)) is IVsSolution activeSolution
                && ErrorHandler.Succeeded(activeSolution.GetSolutionInfo(out _, out var solutionFile, out _))
                && nativeFiles.Any(path => string.Equals(path, solutionFile, StringComparison.OrdinalIgnoreCase)))
            {
                var selectedNames = new List<string>();
                TryAddSelectedName(activeSolution, selectedNames, rootOnly: true);
                var solutionName = Path.GetFileNameWithoutExtension(solutionFile);
                if (selectedNames.Contains(solutionName, StringComparer.OrdinalIgnoreCase))
                {
                    names.Add(solutionName);
                    return ClassifyPaths(nativeFiles.Where(path => !string.Equals(path, solutionFile,
                        StringComparison.OrdinalIgnoreCase)), names);
                }
            }
            return ClassifyPaths(nativeFiles, names);
        }

        var solution = Package.GetGlobalService(typeof(SVsSolution)) as IVsSolution;
        if (solution is null) return ClassifyPaths(nativeFiles);

        foreach (var format in ProjectFormats.Concat(SolutionItemFormats))
        {
            if (!data.GetDataPresent(format, false)) continue;
            var projectFormat = ProjectFormats.Contains(format);
            var payload = data.GetData(format, false);
            var references = payload switch
            {
                string[] values => values,
                MemoryStream stream => ReadProjectReferences(stream.ToArray()),
                byte[] buffer => ReadProjectReferences(buffer),
                _ => Array.Empty<string>()
            };
            if (references.Count == 0) continue;

            foreach (var reference in references)
            {
                if (projectFormat && ErrorHandler.Succeeded(solution.GetProjectOfProjref(reference,
                        out var projectHierarchy, out _, new VSUPDATEPROJREFREASON[1])))
                {
                    AddHierarchyItem(projectHierarchy, VSConstants.VSITEMID_ROOT, solution, files, names);
                }
                else if (ErrorHandler.Succeeded(solution.GetItemOfProjref(reference, out var hierarchy,
                    out var itemId, out _, new VSUPDATEPROJREFREASON[1])))
                {
                    AddHierarchyItem(hierarchy, itemId, solution, files, names);
                }
            }
            if (files.Count > 0 || names.Count > 0) break;
        }

        // Some project systems expose selection but omit usable project references.
        if (files.Count == 0 && names.Count == 0)
        {
            TryAddSelectedName(solution, names);
            var dte = Package.GetGlobalService(typeof(DTE)) as DTE;
            if (names.Count == 0 && dte?.SelectedItems is not null)
            {
                foreach (SelectedItem selected in dte.SelectedItems)
                {
                    if (selected.ProjectItem is null && selected.Project is { } project)
                        names.Add(project.Name);
                    else if (selected.ProjectItem is { } item)
                    {
                        if (Guid.TryParse(item.Kind, out var kind) && IsFolderType(kind))
                            names.Add(item.Name);
                        else if (item.FileCount > 0)
                            AddPath(item.FileNames[1], files, names);
                    }
                }
            }
        }
        if (names.Count == 0 && nativeFiles.Length > 0)
            return ClassifyPaths(nativeFiles);
        return ClassifyPaths(files, names);
    }

    private static void AddHierarchyItem(IVsHierarchy hierarchy, uint itemId,
        IVsSolution solution, ICollection<string> files, ICollection<string> names)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        if (itemId == VSConstants.VSITEMID_ROOT)
        {
            if (hierarchy is IVsSolution)
                AddSolutionName(solution, names);
            else if (hierarchy is not null
                && ErrorHandler.Succeeded(hierarchy.GetProperty(itemId, (int)__VSHPROPID.VSHPROPID_Name, out var value))
                && value is string name)
                names.Add(name);
            return;
        }
        if (hierarchy is not null && TryAddFolderName(hierarchy, itemId, names)) return;
        if (hierarchy is IVsProject project && ErrorHandler.Succeeded(project.GetMkDocument(itemId, out var path)))
            AddPath(path, files, names);
    }

    private static void TryAddSelectedName(IVsSolution solution, ICollection<string> names, bool rootOnly = false)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        if (Package.GetGlobalService(typeof(SVsUIShell)) is not IVsUIShell shell) return;
        var tool = VSConstants.StandardToolWindows.SolutionExplorer;
        if (ErrorHandler.Succeeded(shell.FindToolWindow(0, ref tool, out var frame))
            && frame is not null
            && ErrorHandler.Succeeded(frame.GetProperty((int)__VSFPROPID.VSFPROPID_DocView, out var view))
            && view is IVsUIHierarchyWindow explorer)
        {
            var result = explorer.GetCurrentSelection(out var pointer, out var itemId, out _);
            try
            {
                if (ErrorHandler.Failed(result)
                    || itemId == VSConstants.VSITEMID_NIL || itemId == VSConstants.VSITEMID_SELECTION) return;
                var hierarchy = pointer == IntPtr.Zero ? null : Marshal.GetObjectForIUnknown(pointer) as IVsHierarchy;
                if (itemId == VSConstants.VSITEMID_ROOT)
                {
                    if (hierarchy is null || hierarchy is IVsSolution)
                        AddSolutionName(solution, names);
                    else if (ErrorHandler.Succeeded(hierarchy.GetProperty(itemId, (int)__VSHPROPID.VSHPROPID_Name, out var value))
                             && value is string name)
                        names.Add(name);
                }
                else if (!rootOnly && hierarchy is not null)
                    TryAddFolderName(hierarchy, itemId, names);
            }
            finally
            {
                if (pointer != IntPtr.Zero) Marshal.Release(pointer);
            }
        }
    }

    private static bool TryAddFolderName(IVsHierarchy hierarchy, uint itemId, ICollection<string> names)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        if (!ErrorHandler.Succeeded(hierarchy.GetGuidProperty(itemId, (int)__VSHPROPID.VSHPROPID_TypeGuid, out var kind))
            || !IsFolderType(kind)
            || !ErrorHandler.Succeeded(hierarchy.GetProperty(itemId, (int)__VSHPROPID.VSHPROPID_Name, out var value))
            || value is not string name || string.IsNullOrWhiteSpace(name))
            return false;
        names.Add(name);
        return true;
    }

    private static bool IsFolderType(Guid kind) =>
        kind == VSConstants.GUID_ItemType_PhysicalFolder || kind == VSConstants.GUID_ItemType_VirtualFolder;

    internal static (IReadOnlyList<string> Files, IReadOnlyList<string> Names) ClassifyPaths(
        IEnumerable<string> paths, IEnumerable<string>? existingNames = null)
    {
        var files = new List<string>();
        var names = existingNames?.ToList() ?? new List<string>();
        foreach (var path in paths) AddPath(path, files, names);
        return (ExistingFiles(files), names.Where(name => !string.IsNullOrWhiteSpace(name))
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray());
    }

    private static void AddPath(string path, ICollection<string> files, ICollection<string> names)
    {
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathRooted(path)) return;
        if (Directory.Exists(path))
            names.Add(new DirectoryInfo(path).Name);
        else
            files.Add(path);
    }

    private static void AddSolutionName(IVsSolution solution, ICollection<string> names)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        if (ErrorHandler.Succeeded(solution.GetSolutionInfo(out _, out var file, out _))
            && !string.IsNullOrWhiteSpace(file))
            names.Add(Path.GetFileNameWithoutExtension(file));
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
