using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;

namespace TaskBarOne;

/// <summary>
/// Draws the part of magnified dock icons that grows past the bar's window. A dock that reserves space can't
/// simply have a taller window: the space reserved is the window's height, so maximised windows would stop
/// short of the dock. Instead this click-through window sits just beyond the bar's inner edge while icons are
/// magnified, showing that strip of the icons through a VisualBrush.
/// </summary>
internal sealed class MagnifyOverflow : Window
{
    private readonly VisualBrush _brush;
    private IntPtr _hwnd;
    private (int, int, int, int) _rect;

    public MagnifyOverflow(Visual source, IntPtr owner)
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        IsHitTestVisible = false;
        _brush = new VisualBrush(source)
        {
            Stretch = Stretch.Fill,
            ViewboxUnits = BrushMappingMode.Absolute,
            ViewportUnits = BrushMappingMode.Absolute,
        };
        Content = new Rectangle { Fill = _brush };
        // Owned by the bar, so it always stays just above it.
        new WindowInteropHelper(this).Owner = owner;
        SourceInitialized += (_, _) =>
        {
            _hwnd = new WindowInteropHelper(this).Handle;
            SetWindowLong(_hwnd, GWL_EXSTYLE, GetWindowLong(_hwnd, GWL_EXSTYLE) | WS_EX_TRANSPARENT | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW);
        };
    }

    /// <summary>
    /// Shows the strip at (left, top, width, height) in device pixels relative to the bar window, drawing
    /// <paramref name="viewbox"/> of the source (in its own coordinates) into it.
    /// </summary>
    public void Place(IntPtr bar, int left, int top, int width, int height, Rect viewbox, double dpi)
    {
        if (!GetWindowRect(bar, out var b)) return;
        _brush.Viewbox = viewbox;
        _brush.Viewport = new Rect(0, 0, width / dpi, height / dpi);
        var rect = (b.Left + left, b.Top + top, width, height);
        if (!IsVisible)
        {
            // Roughly in place first, so it doesn't flash elsewhere; exact pixels follow.
            (Left, Top, Width, Height) = (rect.Item1 / dpi, rect.Item2 / dpi, width / dpi, height / dpi);
            Show();
        }

        if (rect == _rect) return;
        _rect = rect;
        SetWindowPos(_hwnd, IntPtr.Zero, rect.Item1, rect.Item2, width, height, SWP_NOZORDER | SWP_NOACTIVATE);
    }

    private const int GWL_EXSTYLE = -20;
    private const int WS_EX_TRANSPARENT = 0x20, WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000;
    private const uint SWP_NOZORDER = 0x0004, SWP_NOACTIVATE = 0x0010;

    private struct RECT { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hwnd, int index);
    [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr hwnd, int index, int value);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
}
