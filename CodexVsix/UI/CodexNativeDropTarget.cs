using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;
using ComDataObject = System.Runtime.InteropServices.ComTypes.IDataObject;

namespace CodexVsix.UI;

[ComImport]
[ComVisible(true)]
[Guid("00000122-0000-0000-C000-000000000046")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface ICodexOleDropTarget
{
    [PreserveSig]
    int DragEnter(ComDataObject data, uint keys, long point, ref uint effect);
    [PreserveSig]
    int DragOver(uint keys, long point, ref uint effect);
    [PreserveSig]
    int DragLeave();
    [PreserveSig]
    int Drop(ComDataObject data, uint keys, long point, ref uint effect);
}

[ComVisible(true)]
[ClassInterface(ClassInterfaceType.None)]
internal sealed class CodexNativeDropTarget : ICodexOleDropTarget, IDisposable
{
    private readonly Func<IDataObject, bool> _canDrop;
    private readonly Func<IDataObject, bool> _drop;
    private readonly Action<bool> _showHint;
    private IntPtr _window;
    private readonly IntPtr _registration;
    private bool _acceptsData;
    private bool _referenceDrop;

    public CodexNativeDropTarget(IntPtr window, Func<IDataObject, bool> canDrop,
        Func<IDataObject, bool> drop, Action<bool> showHint)
    {
        if (window == IntPtr.Zero) throw new ArgumentException("Missing browser window.", nameof(window));
        _canDrop = canDrop;
        _drop = drop;
        _showHint = showHint;
        Marshal.ThrowExceptionForHR(RegisterDragDrop(window, this));
        _window = window;
        _registration = GetProp(window, "OleDropTargetInterface");
    }

    internal bool IsRegistered => _window != IntPtr.Zero
        && GetProp(_window, "OleDropTargetInterface") == _registration;

    int ICodexOleDropTarget.DragEnter(ComDataObject data, uint keys, long point, ref uint effect)
    {
        _acceptsData = false;
        _referenceDrop = false;
        try
        {
            var wrapped = Wrap(data);
            _acceptsData = _window != IntPtr.Zero && _canDrop(wrapped);
            _referenceDrop = _acceptsData && CodexFileDrop.IsReferenceDrop(wrapped);
        }
        catch (Exception) { _acceptsData = false; }
        return UpdateEffect(ref effect);
    }

    int ICodexOleDropTarget.DragOver(uint keys, long point, ref uint effect) => UpdateEffect(ref effect);

    int ICodexOleDropTarget.DragLeave()
    {
        _acceptsData = false;
        _referenceDrop = false;
        _showHint(false);
        return 0;
    }

    int ICodexOleDropTarget.Drop(ComDataObject data, uint keys, long point, ref uint effect)
    {
        var allowed = (DragDropEffects)effect;
        effect = 0;
        _acceptsData = false;
        _referenceDrop = false;
        _showHint(false);
        try
        {
            var wrapped = Wrap(data);
            var preview = CodexFileDrop.GetPreviewEffect(allowed, CodexFileDrop.IsReferenceDrop(wrapped));
            if (_window != IntPtr.Zero && preview != DragDropEffects.None && _drop(wrapped))
            {
                // Never report a completed move or link. Visual Studio
                // interprets both as permission to remove the source item.
                effect = preview == DragDropEffects.Copy ? (uint)DragDropEffects.Copy : 0;
            }
        }
        catch (Exception) { }
        return 0;
    }

    private int UpdateEffect(ref uint effect)
    {
        effect = _acceptsData && _window != IntPtr.Zero
            ? (uint)CodexFileDrop.GetPreviewEffect((DragDropEffects)effect, _referenceDrop)
            : 0;
        _showHint(effect != 0);
        return 0;
    }

    private static IDataObject Wrap(ComDataObject data) => data as IDataObject ?? new DataObject(data);

    public void Dispose()
    {
        if (_window == IntPtr.Zero) return;
        var window = _window;
        var isRegistered = IsRegistered;
        _window = IntPtr.Zero;
        _acceptsData = false;
        _referenceDrop = false;
        if (isRegistered) RevokeDragDrop(window);
    }

    [DllImport("ole32.dll")]
    private static extern int RegisterDragDrop(IntPtr hwnd, ICodexOleDropTarget target);

    [DllImport("ole32.dll")]
    private static extern int RevokeDragDrop(IntPtr hwnd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetProp(IntPtr hwnd, string name);
}

// WebView2 creates input windows in its browser process. OLE hit testing
// does not reliably walk from those windows to the WPF-owned parent HWND.
// Register every browser descendant and track replacements during navigation.
internal sealed class CodexBrowserDropTargets : IDisposable
{
    private readonly IntPtr _browser;
    private readonly Func<IDataObject, bool> _canDrop;
    private readonly Func<IDataObject, bool> _drop;
    private readonly Action<bool> _showHint;
    private readonly Dictionary<IntPtr, CodexNativeDropTarget> _targets = new();
    private readonly DispatcherTimer _timer;
    private readonly ChatWindowRendering? _rendering;
    private bool _disposed;

    public CodexBrowserDropTargets(IntPtr browser, Func<IDataObject, bool> canDrop,
        Func<IDataObject, bool> drop, Action<bool> showHint, FrameworkElement? view = null)
    {
        _browser = browser;
        _rendering = view == null ? null : new ChatWindowRendering(view);
        _canDrop = canDrop;
        _drop = drop;
        _showHint = showHint;
        _timer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(350)
        };
        _timer.Tick += OnRefreshTick;
        Refresh();
        _timer.Start();
    }

    private void OnRefreshTick(object? sender, EventArgs e) => Refresh();

    internal void Refresh()
    {
        if (_disposed) return;
        // Reuse the native window check. No extra timer or global window hook.
        if (_rendering != null && !_rendering.Refresh(_browser)) return;
        var windows = new HashSet<IntPtr>();
        if (IsWindow(_browser))
        {
            windows.Add(_browser);
            EnumChildWindows(_browser, (hwnd, _) => { windows.Add(hwnd); return true; }, IntPtr.Zero);
        }

        foreach (var hwnd in new List<IntPtr>(_targets.Keys))
        {
            if (windows.Contains(hwnd) && _targets[hwnd].IsRegistered) continue;
            _targets[hwnd].Dispose();
            _targets.Remove(hwnd);
        }

        foreach (var hwnd in windows)
        {
            if (_targets.ContainsKey(hwnd)) continue;
            try
            {
                _targets.Add(hwnd, new CodexNativeDropTarget(hwnd, _canDrop, _drop, _showHint));
            }
            catch (COMException)
            {
                // Chromium can still own the drop target while creating a child
                // HWND. Retry after its external-drop setting takes effect.
            }
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _timer.Stop();
        _timer.Tick -= OnRefreshTick;
        _rendering?.Update(minimized: false);
        foreach (var target in _targets.Values) target.Dispose();
        _targets.Clear();
    }

    private delegate bool EnumChildWindowCallback(IntPtr hwnd, IntPtr parameter);

    [DllImport("user32.dll")]
    private static extern bool EnumChildWindows(IntPtr parent, EnumChildWindowCallback callback, IntPtr parameter);

    [DllImport("user32.dll")]
    private static extern bool IsWindow(IntPtr hwnd);
}
