using System.Runtime.InteropServices;

namespace TaskBarOne.WindowMotion;

/// <summary>
/// A live picture of another app's window, in a bare window of our own that the mouse goes straight through. Windows
/// draws the picture, so it costs next to nothing and shows whatever the window shows. Use it from one thread.
/// </summary>
internal sealed class LiveCopy : IDisposable
{
    private static readonly Lazy<bool> Registered = new(Register);
    private readonly IntPtr _hwnd, _thumbnail;
    private bool _visible;

    /// <summary>The size of the picture, in device pixels, with the part of it that's really visible.</summary>
    public (int Width, int Height) Size { get; }

    private LiveCopy(IntPtr hwnd, IntPtr thumbnail)
    {
        (_hwnd, _thumbnail) = (hwnd, thumbnail);
        DwmQueryThumbnailSourceSize(thumbnail, out var size);
        Size = (size.cx, size.cy);
    }

    /// <summary>Null when Windows won't make a picture of that window.</summary>
    public static LiveCopy? Of(IntPtr source, bool rounded)
    {
        if (!Registered.Value) return null;
        IntPtr hwnd = CreateWindowEx(WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TRANSPARENT | WS_EX_LAYERED, ClassName, "TaskBarOne copy", WS_POPUP,
            0, 0, 1, 1, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        if (hwnd == IntPtr.Zero) return null;
        int still = 1, corners = rounded ? DWMWCP_ROUND : DWMWCP_DONOTROUND;
        DwmSetWindowAttribute(hwnd, DWMWA_TRANSITIONS_FORCEDISABLED, ref still, sizeof(int));
        DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref corners, sizeof(int));
        SetLayeredWindowAttributes(hwnd, 0, 255, LWA_ALPHA);
        if (DwmRegisterThumbnail(hwnd, source, out IntPtr thumbnail) == 0) return new LiveCopy(hwnd, thumbnail);
        DestroyWindow(hwnd);
        return null;
    }

    /// <summary>Shows a part of the picture, stretched to fill a rectangle on screen.</summary>
    /// <param name="after">The window it goes right below, or -1 for on top of everything.</param>
    public void Place(int x, int y, int width, int height, (int Left, int Top, int Right, int Bottom) part, IntPtr after, byte alpha = 255)
    {
        var props = new THUMBNAIL_PROPERTIES
        {
            dwFlags = 0x1 | 0x2 | 0x4 | 0x8, // where, which part, opacity, visible
            rcDestination = new RECT { Right = width, Bottom = height },
            rcSource = new RECT { Left = part.Left, Top = part.Top, Right = part.Right, Bottom = part.Bottom },
            opacity = 255,
            fVisible = true,
        };
        DwmUpdateThumbnailProperties(_thumbnail, ref props);
        if (alpha != _alpha) SetLayeredWindowAttributes(_hwnd, 0, _alpha = alpha, LWA_ALPHA);
        SetWindowPos(_hwnd, after, x, y, width, height, SWP_NOACTIVATE | (_visible ? SWP_NOZORDER : SWP_SHOWWINDOW));
        _visible = true;
    }

    private byte _alpha = 255;

    public void Dispose()
    {
        DwmUnregisterThumbnail(_thumbnail);
        DestroyWindow(_hwnd);
    }

    private const string ClassName = "TaskBarOne.LiveCopy";

    // It never has anything to answer, so Windows' own do-nothing procedure is enough.
    private static bool Register()
    {
        IntPtr proc = NativeLibrary.GetExport(NativeLibrary.Load("user32.dll"), "DefWindowProcW");
        var cls = new WNDCLASSEX { cbSize = Marshal.SizeOf<WNDCLASSEX>(), lpfnWndProc = proc, hInstance = GetModuleHandle(null), lpszClassName = ClassName };
        if (RegisterClassEx(ref cls) != 0) return true;
        Log.Error($"Couldn't set up live copies of windows (error {Marshal.GetLastWin32Error()})");
        return false;
    }

    private const int WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000, WS_EX_TRANSPARENT = 0x20, WS_EX_LAYERED = 0x80000;
    private const uint WS_POPUP = 0x80000000, LWA_ALPHA = 2, SWP_NOZORDER = 0x4, SWP_NOACTIVATE = 0x10, SWP_SHOWWINDOW = 0x40;
    private const int DWMWA_TRANSITIONS_FORCEDISABLED = 3, DWMWA_WINDOW_CORNER_PREFERENCE = 33, DWMWCP_DONOTROUND = 1, DWMWCP_ROUND = 2;

    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct SIZE { public int cx, cy; }

    [StructLayout(LayoutKind.Sequential)]
    private struct THUMBNAIL_PROPERTIES
    {
        public int dwFlags;
        public RECT rcDestination, rcSource;
        public byte opacity;
        [MarshalAs(UnmanagedType.Bool)] public bool fVisible;
        [MarshalAs(UnmanagedType.Bool)] public bool fSourceClientAreaOnly;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WNDCLASSEX
    {
        public int cbSize;
        public uint style;
        public IntPtr lpfnWndProc;
        public int cbClsExtra, cbWndExtra;
        public IntPtr hInstance, hIcon, hCursor, hbrBackground;
        public string? lpszMenuName;
        public string lpszClassName;
        public IntPtr hIconSm;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr GetModuleHandle(string? name);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern ushort RegisterClassEx(ref WNDCLASSEX cls);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateWindowEx(int exStyle, string cls, string title, uint style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);
    [DllImport("user32.dll")] private static extern bool DestroyWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool SetLayeredWindowAttributes(IntPtr hwnd, uint key, byte alpha, uint flags);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("dwmapi.dll")] private static extern int DwmRegisterThumbnail(IntPtr dest, IntPtr src, out IntPtr thumb);
    [DllImport("dwmapi.dll")] private static extern int DwmUnregisterThumbnail(IntPtr thumb);
    [DllImport("dwmapi.dll")] private static extern int DwmUpdateThumbnailProperties(IntPtr thumb, ref THUMBNAIL_PROPERTIES props);
    [DllImport("dwmapi.dll")] private static extern int DwmQueryThumbnailSourceSize(IntPtr thumb, out SIZE size);
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
}
