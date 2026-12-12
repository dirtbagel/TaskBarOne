using System.Diagnostics;
using System.Runtime.InteropServices;

namespace TaskBarOne;

/// <summary>
/// A tiny second process that waits for the taskbar process to end, then brings the stock
/// Windows taskbar back. A clean exit already restores it; this covers crashes and Task Manager kills.
/// </summary>
internal static class Watchdog
{
    public static int Run(int pid, int originalState)
    {
        try
        {
            using var parent = Process.GetProcessById(pid);
            parent.WaitForExit();
        }
        catch (ArgumentException)
        {
            // Already gone.
        }

        RestoreStockTaskbar(originalState);
        return 0;
    }

    public static void RestoreStockTaskbar(int originalState)
    {
        IntPtr tray = FindWindow("Shell_TrayWnd", null);
        if (tray == IntPtr.Zero) return; // Explorer isn't running; it shows its taskbar when it starts.

        var data = new APPBARDATA { cbSize = Marshal.SizeOf<APPBARDATA>(), hWnd = tray, lParam = originalState };
        SHAppBarMessage(ABM_SETSTATE, ref data);

        ShowWindow(tray, SW_SHOW);
        EnumWindows((hwnd, _) =>
        {
            var cls = new System.Text.StringBuilder(64);
            GetClassName(hwnd, cls, cls.Capacity);
            if (cls.ToString() == "Shell_SecondaryTrayWnd") ShowWindow(hwnd, SW_SHOW);
            return true;
        }, IntPtr.Zero);
    }

    private const int SW_SHOW = 5;
    private const uint ABM_SETSTATE = 0x0000000A;

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct APPBARDATA
    {
        public int cbSize;
        public IntPtr hWnd;
        public uint uCallbackMessage;
        public uint uEdge;
        public RECT rc;
        public IntPtr lParam;
    }

    private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindow(string lpClassName, string? lpWindowName);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hWnd, System.Text.StringBuilder lpClassName, int nMaxCount);

    [DllImport("shell32.dll")]
    private static extern IntPtr SHAppBarMessage(uint dwMessage, ref APPBARDATA pData);
}
