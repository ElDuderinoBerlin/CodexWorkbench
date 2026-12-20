using System;
using System.Runtime.InteropServices;
using System.Windows;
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
    private bool _acceptsData;

    public CodexNativeDropTarget(IntPtr window, Func<IDataObject, bool> canDrop,
        Func<IDataObject, bool> drop, Action<bool> showHint)
    {
        if (window == IntPtr.Zero) throw new ArgumentException("Missing browser window.", nameof(window));
        _canDrop = canDrop;
        _drop = drop;
        _showHint = showHint;
        Marshal.ThrowExceptionForHR(RegisterDragDrop(window, this));
        _window = window;
    }

    int ICodexOleDropTarget.DragEnter(ComDataObject data, uint keys, long point, ref uint effect)
    {
        try { _acceptsData = _window != IntPtr.Zero && _canDrop(Wrap(data)); }
        catch (Exception) { _acceptsData = false; }
        return UpdateEffect(ref effect);
    }

    int ICodexOleDropTarget.DragOver(uint keys, long point, ref uint effect) => UpdateEffect(ref effect);

    int ICodexOleDropTarget.DragLeave()
    {
        _acceptsData = false;
        _showHint(false);
        return 0;
    }

    int ICodexOleDropTarget.Drop(ComDataObject data, uint keys, long point, ref uint effect)
    {
        var copyAllowed = (effect & (uint)DragDropEffects.Copy) != 0;
        effect = 0;
        _acceptsData = false;
        _showHint(false);
        try
        {
            if (_window != IntPtr.Zero && copyAllowed && _drop(Wrap(data)))
                effect = (uint)DragDropEffects.Copy;
        }
        catch (Exception) { }
        return 0;
    }

    private int UpdateEffect(ref uint effect)
    {
        effect = _acceptsData && _window != IntPtr.Zero ? effect & (uint)DragDropEffects.Copy : 0;
        _showHint(effect != 0);
        return 0;
    }

    private static IDataObject Wrap(ComDataObject data) => data as IDataObject ?? new DataObject(data);

    public void Dispose()
    {
        if (_window == IntPtr.Zero) return;
        var window = _window;
        _window = IntPtr.Zero;
        _acceptsData = false;
        RevokeDragDrop(window);
    }

    [DllImport("ole32.dll")]
    private static extern int RegisterDragDrop(IntPtr hwnd, ICodexOleDropTarget target);

    [DllImport("ole32.dll")]
    private static extern int RevokeDragDrop(IntPtr hwnd);
}
