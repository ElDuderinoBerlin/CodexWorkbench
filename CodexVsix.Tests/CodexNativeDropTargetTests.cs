using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using CodexVsix.UI;
using Xunit;
using ComDataObject = System.Runtime.InteropServices.ComTypes.IDataObject;

namespace CodexVsix.Tests;

public sealed class CodexNativeDropTargetTests
{
    [Fact]
    public async Task RegisteredWindowAcceptsExplorerAndSolutionExplorerDataAndRevokesOnDispose()
    {
        var result = new TaskCompletionSource<bool>();
        var thread = new Thread(() =>
        {
            try
            {
                using var window = new HwndSource(new HwndSourceParameters("CodexDropTest"));
                Marshal.ThrowExceptionForHR(OleInitialize(IntPtr.Zero));
                var child = CreateWindowEx(0, "Static", "", 0x40000000, 0, 0, 1, 1,
                    window.Handle, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
                Assert.NotEqual(IntPtr.Zero, child);
                try
                {
                    IDataObject? received = null;
                    bool hint = false;
                    using var target = new CodexNativeDropTarget(child,
                        CodexFileDrop.CanHandleNativeDrop, data => { received = data; return true; },
                        visible => hint = visible);
                    Assert.NotEqual(IntPtr.Zero, GetProp(child, "OleDropTargetInterface"));
                    var native = (ICodexOleDropTarget)target;
                    foreach (var data in new[]
                    {
                        new DataObject(DataFormats.FileDrop, new[] { @"C:\src\file.cs" }),
                        new DataObject("CF_VSREFPROJECTITEMS", new MemoryStream())
                    })
                    {
                        uint effect = 3;
                        Assert.Equal(0, native.DragEnter((ComDataObject)data, 1, 0, ref effect));
                        Assert.Equal(1u, effect);
                        Assert.True(hint);
                        effect = 3;
                        Assert.Equal(0, native.Drop((ComDataObject)data, 0, 0, ref effect));
                        Assert.Equal(1u, effect);
                        Assert.Same(data, received);
                        Assert.False(hint);
                    }
                    target.Dispose();
                    Assert.Equal(IntPtr.Zero, GetProp(child, "OleDropTargetInterface"));
                }
                finally
                {
                    DestroyWindow(child);
                    OleUninitialize();
                }
                result.SetResult(true);
            }
            catch (Exception ex) { result.SetException(ex); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        await result.Task;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetProp(IntPtr hwnd, string name);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr CreateWindowEx(uint exStyle, string className, string title,
        uint style, int x, int y, int width, int height, IntPtr parent, IntPtr menu,
        IntPtr instance, IntPtr param);

    [DllImport("user32.dll")]
    private static extern bool DestroyWindow(IntPtr hwnd);

    [DllImport("ole32.dll")]
    private static extern int OleInitialize(IntPtr reserved);

    [DllImport("ole32.dll")]
    private static extern void OleUninitialize();
}
