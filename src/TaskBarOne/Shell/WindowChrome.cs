using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;

namespace TaskBarOne.Shell;

/// <summary>The look the solid pop-up windows share: Windows 11's rounded corners, a thin border, and no taking focus.</summary>
internal static class WindowChrome
{
    public static void MakeFlyout(IntPtr hwnd)
    {
        KeepOutOfTheWay(hwnd);
        int round = DWMWCP_ROUND;
        DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref round, sizeof(int));
        Colour(hwnd);
    }

    /// <summary>Never in front, and not in Alt+Tab.</summary>
    public static void KeepOutOfTheWay(IntPtr hwnd) =>
        SetWindowLong(hwnd, GWL_EXSTYLE, GetWindowLong(hwnd, GWL_EXSTYLE) | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE);

    /// <summary>Its border as the menus' one looks: that is see-through, which Windows' can't be, so it's mixed here.</summary>
    public static void Colour(IntPtr hwnd)
    {
        var body = ((SolidColorBrush)Application.Current.Resources["FlyoutBackground"]).Color;
        var edge = ((SolidColorBrush)Application.Current.Resources["FlyoutEdge"]).Color;
        int Mix(byte under, byte over) => (int)Math.Round(under + (over - under) * edge.A / 255.0);
        int border = Mix(body.R, edge.R) | Mix(body.G, edge.G) << 8 | Mix(body.B, edge.B) << 16; // COLORREF (0x00BBGGRR)
        DwmSetWindowAttribute(hwnd, DWMWA_BORDER_COLOR, ref border, sizeof(int));
        int dark = Theme.ThemeResources.IsLight ? 0 : 1;
        DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));
    }

    private const int GWL_EXSTYLE = -20, WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000;
    private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20, DWMWA_WINDOW_CORNER_PREFERENCE = 33, DWMWA_BORDER_COLOR = 34;
    private const int DWMWCP_ROUND = 2;

    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hwnd, int index);
    [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr hwnd, int index, int value);
}
