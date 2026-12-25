using System.Runtime.InteropServices;
using ManagedShell.WindowsTasks;
using TaskBarOne.Settings;
using TaskBarOne.Theme;

namespace TaskBarOne.WindowMotion;

/// <summary>
/// Brings a window to the front. Windows does that from one moment to the next; here a live copy of it comes into view
/// first, exactly where the window is, and the window itself comes up behind the finished copy.
/// <para>
/// Only for windows chosen on the bar, where it's known beforehand. Animating one that has already come up, or moving
/// another app's window about, can only be done after it has been seen, and that shows as a jolt.
/// </para>
/// </summary>
internal sealed class WindowSwitch
{
    private const double ComeMs = 170, StayMs = 60;
    private static WindowSwitch? _now;

    private readonly ApplicationWindow _window;
    private readonly LiveCopy _copy;
    private readonly RECT _frame;
    private readonly (int Left, int Top) _inset;
    private readonly IntPtr _below;
    private readonly WindowFocus _style;
    private readonly double _dpi;
    private double _time;
    private bool _up;

    public static void To(ApplicationWindow window)
    {
        _now?.Finish();
        try
        {
            _now = Of(window);
        }
        catch (Exception ex)
        {
            Log.Error("Couldn't animate a window", ex);
        }
        if (_now is null) window.BringToFront();
    }

    // Null when there's nothing to animate: it's in front already, or comes back from being minimised, which Windows animates.
    private static WindowSwitch? Of(ApplicationWindow window)
    {
        var style = AppSettings.Current.WindowFocus;
        IntPtr hwnd = window.Handle, front = GetForegroundWindow();
        if (style == WindowFocus.Windows || !Motion.Enabled || hwnd == front || !IsWindowVisible(hwnd) || IsIconic(hwnd) || IsHungAppWindow(hwnd)) return null;
        if (DwmGetWindowAttribute(hwnd, DWMWA_CLOAKED, out int cloaked, sizeof(int)) == 0 && cloaked != 0) return null; // on another desktop
        // The rectangle Windows gives includes a clear border for resizing; the copy is of what can be seen.
        if (!GetWindowRect(hwnd, out var rect) || DwmGetWindowAttribute(hwnd, DWMWA_EXTENDED_FRAME_BOUNDS, out RECT frame, Marshal.SizeOf<RECT>()) != 0) return null;
        int w = frame.Right - frame.Left, h = frame.Bottom - frame.Top;
        if (w < 100 || h < 60 || LiveCopy.Of(hwnd, rounded: !IsZoomed(hwnd)) is not { } copy) return null;
        if (copy.Size.Width < w || copy.Size.Height < h)
        {
            copy.Dispose(); // a picture of something else than what's on screen
            return null;
        }
        // A window that's partly in view already would be seen twice, the copy moving over the real one: that one only fades in.
        if (style != WindowFocus.Fade && InView(hwnd, frame) > 0.15) style = WindowFocus.Fade;
        var inset = copy.Size.Width >= rect.Right - rect.Left ? (frame.Left - rect.Left, frame.Top - rect.Top) : (0, 0);
        return new WindowSwitch(window, copy, frame, inset, GetWindow(TopOfApps(front), GW_HWNDPREV), style, GetDpiForWindow(hwnd) / 96.0);
    }

    /// <summary>How much of a window can be seen now, 0 to 1, going by a few dozen points across it.</summary>
    private static double InView(IntPtr hwnd, RECT frame)
    {
        const int across = 8, down = 6;
        int seen = 0;
        for (int i = 0; i < across * down; i++)
        {
            var p = new POINT
            {
                X = frame.Left + (int)((i % across + 0.5) / across * (frame.Right - frame.Left)),
                Y = frame.Top + (int)((i / across + 0.5) / down * (frame.Bottom - frame.Top)),
            };
            if (GetAncestor(WindowFromPoint(p), GA_ROOT) == hwnd) seen++;
        }
        return seen / (double)(across * down);
    }

    // Everything that stays on top (the bar above all) is above the first window that doesn't.
    private static IntPtr TopOfApps(IntPtr front)
    {
        IntPtr hwnd = GetTopWindow(IntPtr.Zero);
        while (hwnd != IntPtr.Zero && (GetWindowLong(hwnd, GWL_EXSTYLE) & WS_EX_TOPMOST) != 0) hwnd = GetWindow(hwnd, GW_HWNDNEXT);
        return hwnd == IntPtr.Zero ? front : hwnd;
    }

    private WindowSwitch(ApplicationWindow window, LiveCopy copy, RECT frame, (int, int) inset, IntPtr below, WindowFocus style, double dpi)
    {
        (_window, _copy, _frame, _inset, _below, _style, _dpi) = (window, copy, frame, inset, below, style, dpi);
        Draw(0);
        Frames.Start(OnFrame);
    }

    private void OnFrame(double ms)
    {
        _time += ms;
        if (_time >= ComeMs + StayMs || !IsWindow(_window.Handle))
        {
            Finish();
            return;
        }
        if (_up) return;
        Draw(Math.Min(1, _time / ComeMs));
        if (_time < ComeMs) return;
        // The copy stays a moment longer, until the window is sure to have been drawn behind it.
        _up = true;
        _window.BringToFront();
    }

    // Its place never changes size, only what's drawn in it: resizing a window and its picture are two steps, and the screen
    // sometimes shows the one without the other.
    private void Draw(double t)
    {
        double near = _style is WindowFocus.Settle or WindowFocus.Pop ? 1 + 0.03 * (1 - Curves.Out(t)) : 1;
        int down = _style == WindowFocus.Rise ? (int)Math.Round(28 * _dpi * (1 - Curves.Out(t))) : 0;
        int w = _frame.Right - _frame.Left, h = _frame.Bottom - _frame.Top;
        double cutX = w * (1 - 1 / near) / 2, cutY = h * (1 - 1 / near) / 2;
        _copy.Place(_frame.Left, _frame.Top + down, w, h, (_inset.Left + cutX, _inset.Top + cutY, _inset.Left + w - cutX, _inset.Top + h - cutY),
            _below, (byte)Math.Round(255 * Curves.Out(t)));
    }

    private void Finish()
    {
        Frames.Stop(OnFrame);
        if (_now == this) _now = null;
        if (!_up && IsWindow(_window.Handle)) _window.BringToFront();
        _up = true;
        _copy.Dispose();
    }

    private const int DWMWA_EXTENDED_FRAME_BOUNDS = 9, DWMWA_CLOAKED = 14, GWL_EXSTYLE = -20, WS_EX_TOPMOST = 0x8;
    private const uint GW_HWNDNEXT = 2, GW_HWNDPREV = 3, GA_ROOT = 2;

    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }

    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(POINT p);
    [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr hwnd, uint flags);
    [DllImport("user32.dll")] private static extern IntPtr GetTopWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr hwnd, uint which);
    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hwnd, int index);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);
    [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool IsZoomed(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool IsHungAppWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr hwnd);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attr, out RECT value, int size);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attr, out int value, int size);
}
