using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Media;

namespace TaskBarOne.WindowMotion;

/// <summary>
/// Shows a window at full size where it is, over everything else but the bar, without bringing it up: a live copy that
/// fades in and out again. A minimised window shows where it would come back.
/// </summary>
internal sealed class WindowPeek
{
    private const double FadeMs = 130;
    private readonly LiveCopy _copy;
    private readonly RECT _place;
    private readonly IntPtr _below;
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private bool _leaving;
    private double _shown, _from;

    public IntPtr Window { get; }

    private WindowPeek(IntPtr window, LiveCopy copy, RECT place, IntPtr below)
    {
        (Window, _copy, _place, _below) = (window, copy, place, below);
        Moving(true);
        Fade();
    }

    /// <param name="below">The window it stays below.</param>
    public static WindowPeek? At(IntPtr window, IntPtr below)
    {
        bool fills = IsZoomed(window);
        if (LiveCopy.Of(window, rounded: !fills) is not { } copy) return null;
        if (Place(window, copy) is { } place) return new WindowPeek(window, copy, place, below);
        copy.Dispose();
        return null;
    }

    private static RECT? Place(IntPtr window, LiveCopy copy)
    {
        if (!IsIconic(window))
            return DwmGetWindowAttribute(window, DWMWA_EXTENDED_FRAME_BOUNDS, out RECT frame, Marshal.SizeOf<RECT>()) == 0 && frame.Right > frame.Left ? frame : null;

        var saved = new WINDOWPLACEMENT { length = Marshal.SizeOf<WINDOWPLACEMENT>() };
        var (w, h) = copy.Size;
        // Some windows have nothing to show while minimised but a stub of a title bar.
        if (w < 160 || h < 100 || !GetWindowPlacement(window, ref saved)) return null;
        var r = saved.normal;
        if ((saved.flags & WPF_RESTORETOMAXIMIZED) != 0)
        {
            var info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
            GetMonitorInfo(MonitorFromRect(ref r, 2), ref info);
            return info.rcWork;
        }
        int x = (r.Left + r.Right - w) / 2; // the resizing border is as wide on both sides, and there's none on top
        return new RECT { Left = x, Top = r.Top, Right = x + w, Bottom = r.Top + h };
    }

    /// <summary>Fades out, then is gone.</summary>
    public void Leave()
    {
        if (_leaving) return;
        (_leaving, _from) = (true, _shown);
        _clock.Restart();
        Moving(true);
    }

    private bool _moving;

    private void Moving(bool on)
    {
        if (on == _moving) return;
        _moving = on;
        if (on) CompositionTarget.Rendering += OnFrame;
        else CompositionTarget.Rendering -= OnFrame;
    }

    private void OnFrame(object? sender, EventArgs e) => Fade();

    private void Fade()
    {
        double t = Theme.Motion.Enabled ? Math.Min(1, _clock.Elapsed.TotalMilliseconds / FadeMs) : 1;
        _shown = _leaving ? _from * (1 - t) : t;
        if (t >= 1) Moving(false);
        if (_leaving && t >= 1)
        {
            _copy.Dispose();
            return;
        }
        _copy.Place(_place.Left, _place.Top, _place.Right - _place.Left, _place.Bottom - _place.Top, _below, (byte)Math.Round(255 * _shown));
    }

    private const int DWMWA_EXTENDED_FRAME_BOUNDS = 9, WPF_RESTORETOMAXIMIZED = 2;

    [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct MONITORINFO { public int cbSize; public RECT rcMonitor, rcWork; public uint dwFlags; }
    [StructLayout(LayoutKind.Sequential)] private struct WINDOWPLACEMENT { public int length, flags, showCmd; public POINT min, max; public RECT normal; }

    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool IsZoomed(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool GetWindowPlacement(IntPtr hwnd, ref WINDOWPLACEMENT placement);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromRect(ref RECT rect, uint flags);
    [DllImport("user32.dll")] private static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFO info);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attr, out RECT value, int size);
}
