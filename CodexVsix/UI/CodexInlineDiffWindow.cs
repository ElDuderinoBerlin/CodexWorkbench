using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using CodexVsix.Services;
using Microsoft.VisualStudio;
using Microsoft.VisualStudio.ComponentModelHost;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;
using Microsoft.VisualStudio.Text;
using Microsoft.VisualStudio.Text.Differencing;
using Microsoft.VisualStudio.Utilities;

namespace CodexVsix.UI;

[Guid(GuidList.DiffWindowString)]
public sealed class CodexInlineDiffWindow : ToolWindowPane, ICodexDiffWindow
{
    private static int _nextWindowId;
    private readonly DockPanel _layout = new();
    private readonly ComboBox _filePicker = new() { MinWidth = 180, MaxWidth = 430, Margin = new Thickness(0, 0, 6, 0) };
    private readonly ComboBox _blockPicker = new() { MinWidth = 125, Margin = new Thickness(0, 0, 6, 0), Visibility = Visibility.Collapsed };
    private readonly ContentControl _editor = new();
    private IComponentModel? _components;
    private CodexDiffArtifactController.PatchIndex? _patch;
    private CodexDiffArtifactController.PatchIndex? _displayedPatch;
    private CancellationTokenSource? _pendingRender;
    private readonly LocalizationService _labels = new();
    private bool _updatingPicker;
    private bool _closed;
    private IWpfDifferenceViewer? _viewer;
    private Button? _keepButton;
    private Button? _keepAllButton;
    private Button? _undoButton;
    private Button? _redoButton;
    private TextBlock? _status;
    private CodexDiffArtifactController.FileDiff? _file;
    private IReadOnlyList<CodexDiffArtifactController.DiffBlock> _blocks = Array.Empty<CodexDiffArtifactController.DiffBlock>();
    private bool _canApplyInWorkspace;
    private bool _actionPending;
    private readonly HashSet<string> _keptFiles = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _undonePatches = new(StringComparer.Ordinal);
    private readonly Dictionary<string, BlockReview> _blockReviews = new(StringComparer.Ordinal);
    private event Action? Closed;

    event Action? ICodexDiffWindow.Closed { add => Closed += value; remove => Closed -= value; }

    public CodexInlineDiffWindow() : base(null)
    {
        _layout.SetResourceReference(Panel.BackgroundProperty, VsBrushes.ToolWindowBackgroundKey);
        Content = _layout;
    }

    internal static ICodexDiffWindow? Open(CodexDiffArtifactController.PatchIndex patch,
        Func<CodexDiffArtifactController.FileDiff, bool, Task<string?>>? applyAsync)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        var components = Microsoft.VisualStudio.Shell.Package.GetGlobalService(typeof(SComponentModel)) as IComponentModel;
        if (components is null) return null;

        var pane = CodexToolWindowManager.CreateDiffWindow(++_nextWindowId);
        if (pane?.Frame is not IVsWindowFrame frame) return null;

        ErrorHandler.ThrowOnFailure(frame.SetProperty((int)__VSFPROPID.VSFPROPID_FrameMode, VSFRAMEMODE.VSFM_MdiChild));
        pane.InitializeDiff(components, patch, applyAsync);
        return pane;
    }

    private void InitializeDiff(IComponentModel components, CodexDiffArtifactController.PatchIndex patch,
        Func<CodexDiffArtifactController.FileDiff, bool, Task<string?>>? applyAsync)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        _components = components;
        _keepButton = CreateButton(_labels.DiffKeepButton, _labels.DiffKeepFileTooltip);
        _keepButton.Click += (_, _) => KeepSelection();
        _keepAllButton = CreateButton(_labels.DiffKeepAllButton, _labels.DiffKeepAllTooltip);
        _keepAllButton.Click += (_, _) =>
        {
            if (!_actionPending && _keepAllButton?.IsEnabled == true) CloseComparison();
        };
        _undoButton = CreateButton(_labels.DiffUndoButton, _labels.DiffUndoTooltip);
        _redoButton = CreateButton(_labels.DiffRedoButton, _labels.DiffRedoTooltip);
        _canApplyInWorkspace = applyAsync is not null;
        if (applyAsync is not null)
        {
            _undoButton.Click += (_, _) => ApplyAsync(applyAsync, reverse: true).FileAndForget("CodexVsix/UndoInlineDiff");
            _redoButton.Click += (_, _) => ApplyAsync(applyAsync, reverse: false).FileAndForget("CodexVsix/RedoInlineDiff");
        }
        _status = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(5, 0, 0, 0), TextWrapping = TextWrapping.Wrap };
        AutomationProperties.SetLiveSetting(_status, AutomationLiveSetting.Polite);
        AutomationProperties.SetName(_filePicker, _labels.DiffChangedFileLabel);
        AutomationProperties.SetName(_blockPicker, _labels.DiffBlockLabel);
        _filePicker.SelectionChanged += (_, _) =>
        {
            if (!_updatingPicker) RenderSelectedAsync().FileAndForget("CodexVsix/RenderSelectedDiff");
        };
        _blockPicker.SelectionChanged += (_, _) =>
        {
            if (!_updatingPicker) ShowSelection();
        };

        var bar = new DockPanel { LastChildFill = true, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(12, 6, 12, 6) };
        bar.Children.Add(_filePicker);
        bar.Children.Add(_blockPicker);
        bar.Children.Add(_keepButton);
        bar.Children.Add(_keepAllButton);
        bar.Children.Add(_undoButton);
        bar.Children.Add(_redoButton);
        bar.Children.Add(_status);
        DockPanel.SetDock(bar, Dock.Bottom);
        _layout.Children.Add(bar);
        _layout.Children.Add(_editor);
        SetPatch(patch);
    }

    private void CreateViewer(IComponentModel components, CodexDiffArtifactController.FileDiff file)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        ReleaseViewer();
        var contentTypes = components.GetService<IContentTypeRegistryService>();
        var extensions = components.GetService<IFileExtensionRegistryService>();
        var contentType = extensions.GetContentTypeForExtension(Path.GetExtension(file.Path));
        if (contentType is null || contentType.IsOfType("UNKNOWN")) contentType = contentTypes.GetContentType("text");
        var buffers = components.GetService<ITextBufferFactoryService>();
        var diff = components.GetService<IDifferenceBufferFactoryService>().CreateDifferenceBuffer(
            buffers.CreateTextBuffer(file.Before, contentType), buffers.CreateTextBuffer(file.After, contentType),
            new StringDifferenceOptions(), disableEditing: true, wrapLeftBuffer: true, wrapRightBuffer: true);
        _viewer = components.GetService<IWpfDifferenceViewerFactoryService>().CreateDifferenceView(diff, null);
        _viewer.ViewMode = DifferenceViewMode.Inline;
        _viewer.Options.SetOptionValue(DifferenceViewerOptions.HighlightModeId, DifferenceHighlightMode.WholeLine);
        _editor.Content = _viewer.VisualElement;
    }

    private static Button CreateButton(string label, string description)
    {
        var button = new Button { Content = label, ToolTip = description, MinWidth = 64, Margin = new Thickness(0, 0, 6, 0) };
        button.SetResourceReference(FrameworkElement.StyleProperty, VsResourceKeys.ButtonStyleKey);
        return button;
    }

    private async Task ApplyAsync(Func<CodexDiffArtifactController.FileDiff, bool, Task<string?>> apply, bool reverse)
    {
        await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
        if (_closed || _actionPending || _file is not { CanUndo: true } file) return;
        if ((reverse ? _undoButton : _redoButton)?.IsEnabled != true) return;
        var index = _blockPicker.SelectedIndex - 1;
        var review = GetBlockReview(file);
        var patch = file;
        if (index >= 0)
        {
            var lineOffset = review.Undone.Where(undone => undone < index).Sum(undone => _blocks[undone].UndoLineDelta);
            patch = _blocks[index].CreatePatch(lineOffset);
        }
        _actionPending = true;
        UpdateActionButtons(null);
        _filePicker.IsEnabled = false;
        _blockPicker.IsEnabled = false;
        try
        {
            var error = await apply(patch, reverse);
            if (_closed) return;
            if (error is null)
            {
                if (index >= 0)
                {
                    if (reverse) review.Undone.Add(index);
                    else review.Undone.Remove(index);
                }
                else if (reverse) _undonePatches[file.Path] = file.Patch!;
                else _undonePatches.Remove(file.Path);
            }
            if (_status is not null) _status.Text = error ?? (reverse ? _labels.DiffUndoneStatus : _labels.DiffRedoneStatus);
        }
        catch (Exception ex)
        {
            if (_status is not null) _status.Text = ex.Message;
        }
        finally
        {
            _actionPending = false;
            _filePicker.IsEnabled = true;
            _blockPicker.IsEnabled = true;
            UpdateActionButtons(_file);
            if (!_closed && !ReferenceEquals(_patch, _displayedPatch))
            {
                RenderSelectedAsync().FileAndForget("CodexVsix/RenderDiffAfterPatchAction");
            }
        }
    }

    private bool IsUndone(CodexDiffArtifactController.FileDiff file) =>
        _undonePatches.TryGetValue(file.Path, out var patch) && string.Equals(patch, file.Patch, StringComparison.Ordinal);

    private void UpdateActionButtons(CodexDiffArtifactController.FileDiff? file)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        var supported = _canApplyInWorkspace && !_actionPending && file?.CanUndo == true;
        var index = _blockPicker.SelectedIndex - 1;
        var block = index >= 0;
        var undone = false;
        var keep = !_actionPending && file is not null && !block;
        if (supported)
        {
            var review = GetBlockReview(file!);
            var fileUndone = IsUndone(file!);
            if (block)
            {
                supported = !fileUndone && !review.Kept.Contains(index);
                undone = review.Undone.Contains(index);
                keep = supported && !undone;
            }
            else
            {
                supported = review.Undone.Count == 0 && review.Kept.Count == 0;
                undone = fileUndone;
            }
        }
        if (_keepButton is not null)
        {
            _keepButton.IsEnabled = keep;
            _keepButton.ToolTip = block ? _labels.DiffKeepBlockTooltip : _labels.DiffKeepFileTooltip;
        }
        if (_keepAllButton is not null) _keepAllButton.IsEnabled = !_actionPending && _filePicker.HasItems;
        if (_undoButton is not null) _undoButton.IsEnabled = supported && !undone;
        if (_redoButton is not null) _redoButton.IsEnabled = supported && undone;
    }

    private BlockReview GetBlockReview(CodexDiffArtifactController.FileDiff file)
    {
        if (!_blockReviews.TryGetValue(file.Path, out var review) || !string.Equals(review.Patch, file.Patch, StringComparison.Ordinal))
        {
            review = new BlockReview(file.Patch);
            _blockReviews[file.Path] = review;
        }
        return review;
    }

    private void KeepSelection()
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        if (_closed || _actionPending || _file is null || _keepButton?.IsEnabled != true) return;
        var index = _blockPicker.SelectedIndex - 1;
        if (index < 0)
        {
            _keptFiles.Add(_file.Path);
            var nextIndex = _filePicker.SelectedIndex;
            UpdateFilePicker(nextIndex);
            if (!_filePicker.HasItems) CloseComparison();
            else RenderSelectedAsync().FileAndForget("CodexVsix/RenderNextDiff");
            return;
        }
        GetBlockReview(_file).Kept.Add(index);
        UpdateActionButtons(_file);
        if (_status is not null) _status.Text = _labels.DiffBlockKeptStatus;
    }

    private void ShowSelection()
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        if (_file is not { } file || _components is null) return;
        var index = _blockPicker.SelectedIndex - 1;
        CreateViewer(_components, index >= 0 ? _blocks[index].Preview : file);
        UpdateActionButtons(file);
        if (_status is null) return;
        var review = GetBlockReview(file);
        if (review.Kept.Contains(index)) _status.Text = _labels.DiffBlockKeptStatus;
        else if (IsUndone(file) || review.Undone.Contains(index)) _status.Text = _labels.DiffUndoneStatus;
        else _status.Text = string.Empty;
    }

    bool ICodexDiffWindow.IsOpen => !_closed;

    void ICodexDiffWindow.SetPatch(CodexDiffArtifactController.PatchIndex patch)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        SetPatch(patch);
    }

    private void SetPatch(CodexDiffArtifactController.PatchIndex patch)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        _keptFiles.RemoveWhere(path => !patch.HasSameFile(_patch, path));
        if (_patch is null || !_patch.Paths.SequenceEqual(patch.Paths, StringComparer.Ordinal))
        {
            foreach (var removed in _undonePatches.Keys.Except(patch.Paths, StringComparer.Ordinal).ToArray()) _undonePatches.Remove(removed);
            foreach (var removed in _blockReviews.Keys.Except(patch.Paths, StringComparer.Ordinal).ToArray()) _blockReviews.Remove(removed);
        }
        _patch = patch;
        UpdateFilePicker();
        RenderSelectedAsync().FileAndForget("CodexVsix/RenderUpdatedDiff");
    }

    private void UpdateFilePicker(int nextIndex = 0)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        if (_patch is null) return;
        var paths = _patch.Paths.Where(path => !_keptFiles.Contains(path)).ToArray();
        if (_filePicker.ItemsSource is IEnumerable<string> current && current.SequenceEqual(paths, StringComparer.Ordinal)) return;
        var selected = _filePicker.SelectedItem as string;
        _updatingPicker = true;
        try
        {
            _filePicker.ItemsSource = paths;
            _filePicker.SelectedItem = selected is not null && paths.Contains(selected, StringComparer.Ordinal)
                ? selected : paths.Length == 0 ? null : paths[Math.Min(nextIndex, paths.Length - 1)];
        }
        finally { _updatingPicker = false; }
    }

    private async Task RenderSelectedAsync()
    {
        await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
        if (_closed || _actionPending || _patch is null) return;
        var patch = _patch;
        var path = _filePicker.SelectedItem as string;
        _pendingRender?.Cancel();
        if (path is null)
        {
            ReleaseViewer();
            _file = null;
            _blockPicker.Visibility = Visibility.Collapsed;
            UpdateActionButtons(null);
            return;
        }

        if (_file?.Path == path && patch.HasSameFile(_displayedPatch, path))
        {
            _displayedPatch = patch;
            UpdateActionButtons(_file);
            return;
        }

        using var source = new CancellationTokenSource();
        _pendingRender = source;
        _blockPicker.IsEnabled = false;
        UpdateActionButtons(null);
        try
        {
            var (file, blocks) = await Task.Run(() =>
            {
                var diff = patch.ReadFile(path, source.Token);
                return (diff, _canApplyInWorkspace ? diff?.ReadBlocks(source.Token) : null);
            }, source.Token).ConfigureAwait(false);
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(source.Token);
            if (_closed || file is null || _components is null) return;
            if (_viewer is null || _file?.Path != path || _blockPicker.SelectedIndex > 0)
            {
                Caption = path;
                CreateViewer(_components, file);
            }
            else
            {
                var buffers = _viewer.DifferenceBuffer;
                ReplaceChangedText(buffers.BaseLeftBuffer, _file.Before, file.Before);
                ReplaceChangedText(buffers.BaseRightBuffer, _file.After, file.After);
            }
            _file = file;
            _blocks = blocks ?? Array.Empty<CodexDiffArtifactController.DiffBlock>();
            _updatingPicker = true;
            try
            {
                _blockPicker.ItemsSource = new[] { _labels.DiffAllChangesOption }.Concat(_blocks.Select(block => string.Format(_labels.Culture, _labels.DiffBlockAtLineFormat, block.Line))).ToArray();
                _blockPicker.SelectedIndex = 0;
                _blockPicker.Visibility = _blocks.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
            }
            finally { _updatingPicker = false; }
            _displayedPatch = patch;
            if (!IsUndone(file)) _undonePatches.Remove(file.Path);
            UpdateActionButtons(file);
            if (_status is not null) _status.Text = IsUndone(file) ? _labels.DiffUndoneStatus : string.Empty;
        }
        catch (OperationCanceledException) when (source.IsCancellationRequested)
        {
        }
        finally
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
            if (ReferenceEquals(_pendingRender, source))
            {
                _pendingRender = null;
                _blockPicker.IsEnabled = !_actionPending;
            }
        }
    }

    private static void ReplaceChangedText(ITextBuffer buffer, string oldText, string newText)
    {
        if (!string.Equals(oldText, newText, StringComparison.Ordinal))
            buffer.Replace(new Span(0, buffer.CurrentSnapshot.Length), newText);
    }

    void ICodexDiffWindow.Show()
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        if (Frame is IVsWindowFrame frame) ErrorHandler.ThrowOnFailure(frame.Show());
    }

    private void CloseComparison()
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        if (Frame is IVsWindowFrame frame) ErrorHandler.ThrowOnFailure(frame.CloseFrame((uint)__FRAMECLOSE.FRAMECLOSE_NoSave));
    }

    protected override void OnClose()
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        if (_closed) { base.OnClose(); return; }
        _closed = true;
        _pendingRender?.Cancel();
        try { ReleaseViewer(); }
        finally
        {
            _layout.Children.Clear();
            _filePicker.ItemsSource = null;
            _blockPicker.ItemsSource = null;
            _components = null;
            _keepButton = null;
            _keepAllButton = null;
            _undoButton = null;
            _redoButton = null;
            _undonePatches.Clear();
            _blockReviews.Clear();
            _keptFiles.Clear();
            _blocks = Array.Empty<CodexDiffArtifactController.DiffBlock>();
            _status = null;
            _file = null;
            _patch = null;
            _displayedPatch = null;
            var handler = Closed;
            Closed = null;
            handler?.Invoke();
            base.OnClose();
        }
    }

    private sealed class BlockReview
    {
        internal BlockReview(string? patch) => Patch = patch;
        internal string? Patch { get; }
        internal HashSet<int> Kept { get; } = new();
        internal HashSet<int> Undone { get; } = new();
    }

    private void ReleaseViewer()
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        var viewer = _viewer;
        _viewer = null;
        _editor.Content = null;
        if (viewer is not null && !viewer.IsClosed)
        {
            var difference = viewer.DifferenceBuffer;
            viewer.Close();
            difference.Dispose();
        }
    }
}
