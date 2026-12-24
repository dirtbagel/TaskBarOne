using System.Runtime.InteropServices;

namespace TaskBarOne.Display;

/// <summary>Sends another app's window to another monitor.</summary>
internal static class WindowMover
{
    /// <summary>The monitor under a point, in device pixels.</summary>
    public static IntPtr MonitorAt(int x, int y) => MonitorFromPoint(new POINT { X = x, Y = y }, MONITOR_DEFAULTTONEAREST);

    public static IntPtr MonitorOf(IntPtr hwnd) => MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);

    /// <summary>Moves it there, in the same place in proportion. A maximised window is maximised there too. Does nothing if it's there already.</summary>
    public static bool Send(IntPtr hwnd, IntPtr monitor)
    {
        var placement = new WINDOWPLACEMENT { length = Marshal.SizeOf<WINDOWPLACEMENT>() };
        if (!GetWindowPlacement(hwnd, ref placement)) return false;
        IntPtr current = MonitorOf(hwnd);
        if (current == monitor) return false;

        bool maximised = placement.showCmd == SW_SHOWMAXIMIZED || placement.showCmd == SW_SHOWMINIMIZED && (placement.flags & WPF_RESTORETOMAXIMIZED) != 0;
        // Only an ordinary window can be moved to another monitor and know it.
        if (placement.showCmd is SW_SHOWMAXIMIZED or SW_SHOWMINIMIZED) ShowWindow(hwnd, SW_SHOWNOACTIVATE);
        if (!GetWindowRect(hwnd, out var r)) return false;

        double scale = MonitorMetrics.DpiScale(monitor) / MonitorMetrics.DpiScale(current);
        var place = MonitorMove.Fit(new(r.Left, r.Top, r.Right, r.Bottom), WorkArea(current), WorkArea(monitor), scale);
        // Twice: arriving on a monitor with other scaling, an app may resize itself once in between.
        bool moved = false;
        for (int i = 0; i < 2; i++) moved = SetWindowPos(hwnd, IntPtr.Zero, place.Left, place.Top, place.Width, place.Height, SWP_NOZORDER | SWP_NOACTIVATE);
        if (maximised) ShowWindow(hwnd, SW_SHOWMAXIMIZED);
        return moved;
    }

    private static MonitorMove.Box WorkArea(IntPtr monitor)
    {
        var info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        GetMonitorInfo(monitor, ref info);
        return new(info.rcWork.Left, info.rcWork.Top, info.rcWork.Right, info.rcWork.Bottom);
    }

    private const int SW_SHOWMINIMIZED = 2, SW_SHOWMAXIMIZED = 3, SW_SHOWNOACTIVATE = 4, WPF_RESTORETOMAXIMIZED = 2;
    private const uint MONITOR_DEFAULTTONEAREST = 2, SWP_NOZORDER = 0x4, SWP_NOACTIVATE = 0x10;

    [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct MONITORINFO { public int cbSize; public RECT rcMonitor, rcWork; public uint dwFlags; }
    [StructLayout(LayoutKind.Sequential)] private struct WINDOWPLACEMENT { public int length, flags, showCmd; public POINT min, max; public RECT normal; }

    [DllImport("user32.dll")] private static extern IntPtr MonitorFromPoint(POINT pt, uint flags);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
    [DllImport("user32.dll")] private static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFO info);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);
    [DllImport("user32.dll")] private static extern bool GetWindowPlacement(IntPtr hwnd, ref WINDOWPLACEMENT placement);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hwnd, int cmd);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
}
