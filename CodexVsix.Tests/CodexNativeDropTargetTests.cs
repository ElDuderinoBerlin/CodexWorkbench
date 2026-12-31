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
    public async Task MinimizeHidesOnlyTheOwnedSurfaceAndPreservesOtherVisibilityChanges()
    {
        var result = new TaskCompletionSource<bool>();
        var thread = new Thread(() =>
        {
            try
            {
                var view = new System.Windows.Controls.Border();
                var rendering = new ChatWindowRendering(view);
                rendering.Update(true);
                rendering.Update(true);
                Assert.Equal(Visibility.Hidden, view.Visibility);
                rendering.Update(false);
                Assert.Equal(Visibility.Visible, view.Visibility);
                view.Visibility = Visibility.Hidden;
                rendering.Update(true);
                rendering.Update(false);
                Assert.Equal(Visibility.Hidden, view.Visibility);
                view.Visibility = Visibility.Visible;
                rendering.Update(true);
                view.Visibility = Visibility.Collapsed;
                rendering.Update(false);
                Assert.Equal(Visibility.Collapsed, view.Visibility);
                result.SetResult(true);
            }
            catch (Exception ex) { result.SetException(ex); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        await result.Task;
    }

    [Fact]
    public async Task BrowserTargetsRegisterNewDescendantsAndCleanUpOnDisposal()
    {
        var result = new TaskCompletionSource<bool>();
        var thread = new Thread(() =>
        {
            try
            {
                using var window = new HwndSource(new HwndSourceParameters("CodexDropChildrenTest"));
                Marshal.ThrowExceptionForHR(OleInitialize(IntPtr.Zero));
                var browser = CreateWindowEx(0, "Static", "", 0x40000000, 0, 0, 1, 1,
                    window.Handle, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
                var child = CreateWindowEx(0, "Static", "", 0x40000000, 0, 0, 1, 1,
                    browser, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
                try
                {
                    Assert.NotEqual(IntPtr.Zero, browser);
                    Assert.NotEqual(IntPtr.Zero, child);
                    using var targets = new CodexBrowserDropTargets(browser, _ => true, _ => true, _ => { });
                    Assert.NotEqual(IntPtr.Zero, GetProp(browser, "OleDropTargetInterface"));
                    Assert.NotEqual(IntPtr.Zero, GetProp(child, "OleDropTargetInterface"));
                    DestroyWindow(child);
                    child = CreateWindowEx(0, "Static", "", 0x40000000, 0, 0, 1, 1,
                        browser, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
                    Assert.NotEqual(IntPtr.Zero, child);
                    targets.Refresh();
                    Assert.NotEqual(IntPtr.Zero, GetProp(child, "OleDropTargetInterface"));
                    targets.Dispose();
                    Assert.Equal(IntPtr.Zero, GetProp(browser, "OleDropTargetInterface"));
                    Assert.Equal(IntPtr.Zero, GetProp(child, "OleDropTargetInterface"));
                }
                finally
                {
                    DestroyWindow(browser);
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

                    // This is the actual effect mask reported by Visual Studio
                    // when dragging a top-level CPS project from Solution Explorer.
                    using var temp = new TemporaryDirectory();
                    var folder = Directory.CreateDirectory(Path.Combine(temp.Path, "Views")).FullName;
                    foreach (var reference in new[]
                    {
                        new DataObject("CF_VSREFPROJECTS", new MemoryStream()),
                        new DataObject("CF_VSREFPROJECTITEMS", new MemoryStream()),
                        new DataObject(DataFormats.FileDrop, new[] { folder })
                    })
                    foreach (var allowed in new[] { DragDropEffects.Move | DragDropEffects.Link, DragDropEffects.Move, DragDropEffects.Link })
                    {
                        received = null;
                        uint effect = (uint)allowed;
                        Assert.Equal(0, native.DragEnter((ComDataObject)reference, 1, 0, ref effect));
                        Assert.Equal((uint)((allowed & DragDropEffects.Link) != 0 ? DragDropEffects.Link : DragDropEffects.Move), effect);
                        Assert.True(hint);
                        effect = (uint)allowed;
                        Assert.Equal(0, native.DragOver(1, 0, ref effect));
                        Assert.NotEqual(0u, effect);
                        effect = (uint)allowed;
                        Assert.Equal(0, native.Drop((ComDataObject)reference, 0, 0, ref effect));
                        Assert.Same(reference, received);
                        Assert.Equal(0u, effect); // No source project or folder may be moved or removed.
                        Assert.False(hint);
                    }

                    var ordinaryFile = new DataObject(DataFormats.FileDrop, new[] { @"C:\src\file.cs" });
                    received = null;
                    uint moveOnly = (uint)DragDropEffects.Move;
                    Assert.Equal(0, native.DragEnter((ComDataObject)ordinaryFile, 1, 0, ref moveOnly));
                    Assert.Equal(0u, moveOnly);
                    moveOnly = (uint)DragDropEffects.Move;
                    Assert.Equal(0, native.Drop((ComDataObject)ordinaryFile, 0, 0, ref moveOnly));
                    Assert.Equal(0u, moveOnly);
                    Assert.Null(received);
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
