using System;
using System.Runtime.InteropServices;
using System.Windows;

namespace CodexVsix.UI;

// WebView2 can keep drawing while the owning VS window is minimized. Hide
// only its WPF surface. The CLI, message bridge and chat state stay alive.
internal sealed class ChatWindowRendering
{
    private readonly FrameworkElement _view;
    private bool _hiddenForMinimize;

    internal ChatWindowRendering(FrameworkElement view) => _view = view;

    internal bool Refresh(IntPtr browser)
    {
        const uint root = 2; // GA_ROOT follows the pane when it is floated or docked.
        var window = GetAncestor(browser, root);
        if (window == IntPtr.Zero) return false;
        Update(IsIconic(window));
        return _view.IsVisible;
    }

    internal void Update(bool minimized)
    {
        if (minimized && _view.Visibility == Visibility.Visible)
        {
            _hiddenForMinimize = true;
            _view.Visibility = Visibility.Hidden;
        }
        else if (!minimized && _hiddenForMinimize)
        {
            _hiddenForMinimize = false;
            if (_view.Visibility == Visibility.Hidden) _view.Visibility = Visibility.Visible;
        }
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetAncestor(IntPtr hwnd, uint flags);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr hwnd);
}
