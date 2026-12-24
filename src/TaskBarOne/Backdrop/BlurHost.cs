using System.Runtime.InteropServices;

namespace TaskBarOne.Backdrop;

/// <summary>
/// The frosted blur behind one dock pill (or the auto-hiding bar, square-cornered). The bar is a layered (transparent)
/// window, and Windows blurs the whole of a window whatever its region, so blurring the bar would blur the gaps too.
/// Instead this plain, empty window sits directly beneath the bar, sized to the pill and cut to its corners.
/// </summary>
internal sealed class BlurHost : IDisposable
{
    private const string ClassName = "TaskBarOne.BlurHost";
    private static bool _registered;
    private readonly IntPtr _hwnd;
    private (int Left, int Top, int Right, int Bottom) _offset; // relative to the bar window, device pixels
    private bool _shown;
    private byte _alpha = 255;
    private readonly RoundedBlur? _cut;

    public BlurHost(bool rounded = true)
    {
        Register();
        if (rounded && RoundedBlur.IsSupported)
        {
            // Nothing of its own to paint, so Windows needn't keep a bitmap for it.
            _hwnd = NewWindow(WS_EX_NOREDIRECTIONBITMAP);
            Shell.WindowChrome.StayInPeek(_hwnd);
            _cut = RoundedBlur.TryCreate(_hwnd);
            if (_cut is not null) return;
            DestroyWindow(_hwnd);
        }

        // Layered only for whole-window opacity, so the blur can fade with the dock.
        _hwnd = NewWindow(WS_EX_LAYERED);
        Shell.WindowChrome.StayInPeek(_hwnd);
        SetLayeredWindowAttributes(_hwnd, 0, _alpha, LWA_ALPHA);
        // Glass over the whole client area: the black background then counts as see-through, leaving only the blur.
        var margins = new Margins { Left = -1, Right = -1, Top = -1, Bottom = -1 };
        DwmExtendFrameIntoClientArea(_hwnd, ref margins);
        int round = rounded ? DWMWCP_ROUND : DWMWCP_DONOTROUND, noBorder = DWMWA_COLOR_NONE;
        DwmSetWindowAttribute(_hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref round, sizeof(int));
        DwmSetWindowAttribute(_hwnd, DWMWA_BORDER_COLOR, ref noBorder, sizeof(int));
        BlurBehind.Set(_hwnd, true);
    }

    /// <summary>Follows corners of any size. Otherwise Windows rounds them by a fixed 8 px (scaled by DPI).</summary>
    public bool FitsAnyCorner => _cut is not null;

    private static IntPtr NewWindow(int extraStyle) =>
        CreateWindowEx(WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TOPMOST | extraStyle, ClassName, "", WS_POPUP,
                       0, 0, 0, 0, IntPtr.Zero, IntPtr.Zero, GetModuleHandle(null), IntPtr.Zero);

    /// <summary>Shows the blur over this rectangle (device pixels, relative to the bar window), just under the bar.</summary>
    public void Show(IntPtr bar, (int Left, int Top, int Right, int Bottom) rect, double radius, byte alpha)
    {
        if (_cut is not null)
        {
            _cut.Shape(rect.Right - rect.Left, rect.Bottom - rect.Top, radius, alpha / 255.0);
        }
        else if (alpha != _alpha)
        {
            _alpha = alpha;
            SetLayeredWindowAttributes(_hwnd, 0, alpha, LWA_ALPHA);
        }
        _offset = rect;
        _shown = true;
        Follow(bar);
        ShowWindow(_hwnd, SW_SHOWNOACTIVATE);
    }

    public void Hide()
    {
        if (!_shown) return;
        _shown = false;
        ShowWindow(_hwnd, SW_HIDE);
    }

    /// <summary>Keeps the blur matched to the bar's position and directly beneath it in the z-order.</summary>
    public void Follow(IntPtr bar)
    {
        if (!_shown || !GetWindowRect(bar, out var r)) return;
        SetWindowPos(_hwnd, bar, r.Left + _offset.Left, r.Top + _offset.Top,
                     _offset.Right - _offset.Left, _offset.Bottom - _offset.Top, SWP_NOACTIVATE);
    }

    public void Dispose()
    {
        _cut?.Dispose();
        DestroyWindow(_hwnd);
    }

    private static void Register()
    {
        if (_registered) return;
        var wc = new WndClassEx
        {
            cbSize = Marshal.SizeOf<WndClassEx>(),
            // Nothing to handle: Windows' default procedure does it all, so no managed callback to keep alive.
            lpfnWndProc = GetProcAddress(GetModuleHandle("user32.dll"), "DefWindowProcW"),
            hInstance = GetModuleHandle(null),
            hbrBackground = GetStockObject(BLACK_BRUSH),
            lpszClassName = ClassName,
        };
        _registered = RegisterClassEx(ref wc) != 0;
    }

    private const int WS_POPUP = unchecked((int)0x80000000);
    private const int WS_EX_TOOLWINDOW = 0x80, WS_EX_TOPMOST = 0x8, WS_EX_NOACTIVATE = 0x08000000, WS_EX_LAYERED = 0x80000,
                      WS_EX_NOREDIRECTIONBITMAP = 0x00200000;
    private const uint LWA_ALPHA = 0x2;
    private const int SW_HIDE = 0, SW_SHOWNOACTIVATE = 4, BLACK_BRUSH = 4;
    private const uint SWP_NOACTIVATE = 0x10;
    private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33, DWMWCP_DONOTROUND = 1, DWMWCP_ROUND = 2;
    private const int DWMWA_BORDER_COLOR = 34, DWMWA_COLOR_NONE = unchecked((int)0xFFFFFFFE);

    [StructLayout(LayoutKind.Sequential)]
    private struct Margins { public int Left, Right, Top, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WndClassEx
    {
        public int cbSize;
        public int style;
        public IntPtr lpfnWndProc;
        public int cbClsExtra, cbWndExtra;
        public IntPtr hInstance, hIcon, hCursor, hbrBackground;
        public string? lpszMenuName;
        public string lpszClassName;
        public IntPtr hIconSm;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern ushort RegisterClassEx(ref WndClassEx wc);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr CreateWindowEx(int exStyle, string className, string windowName, int style,
                                                int x, int y, int width, int height, IntPtr parent, IntPtr menu,
                                                IntPtr instance, IntPtr param);

    [DllImport("user32.dll")]
    private static extern bool DestroyWindow(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern bool SetLayeredWindowAttributes(IntPtr hwnd, uint key, byte alpha, uint flags);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hwnd, int cmd);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr insertAfter, int x, int y, int cx, int cy, uint flags);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hwnd, out Rect rect);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetModuleHandle(string? name);

    [DllImport("kernel32.dll", CharSet = CharSet.Ansi)]
    private static extern IntPtr GetProcAddress(IntPtr module, string name);

    [DllImport("gdi32.dll")]
    private static extern IntPtr GetStockObject(int obj);

    [DllImport("dwmapi.dll")]
    private static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd, ref Margins margins);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
}
