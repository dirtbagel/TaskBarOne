using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace TaskBarOne.Settings;

/// <summary>Gives a window's title bar the window's own colour, so the two are one surface, and keeps it so while the look changes.</summary>
internal static class WindowLook
{
    /// <summary>A small window that asks one thing, made of the same parts as settings.</summary>
    public static void MakeDialog(Window window)
    {
        window.ResizeMode = ResizeMode.NoResize;
        window.SizeToContent = SizeToContent.WidthAndHeight;
        window.ShowInTaskbar = false;
        window.UseLayoutRounding = true;
        window.FontSize = 13;
        TextOptions.SetTextFormattingMode(window, TextFormattingMode.Display);
        window.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/Settings/Controls.xaml", UriKind.Relative) });
        window.SetResourceReference(System.Windows.Controls.Control.BackgroundProperty, "WindowBackground");
        window.SetResourceReference(System.Windows.Controls.Control.ForegroundProperty, "BarText");
        Follow(window);
    }

    public static void Follow(Window window)
    {
        window.SourceInitialized += (_, _) => Colour(window);
        // After everyone else has heard: the palette follows the settings by the same event.
        void Changed(object? sender, PropertyChangedEventArgs e) => window.Dispatcher.BeginInvoke(() => Colour(window));
        AppSettings.Current.PropertyChanged += Changed;
        window.Closed += (_, _) => AppSettings.Current.PropertyChanged -= Changed;
    }

    private static void Colour(Window window)
    {
        IntPtr hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero || SystemParameters.HighContrast) return;
        int dark = Theme.ThemeResources.IsLight ? 0 : 1;
        DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));
        var c = ((SolidColorBrush)Application.Current.Resources["WindowBackground"]).Color;
        int caption = c.R | c.G << 8 | c.B << 16; // refused on Windows 10, which keeps its plain dark or light one
        DwmSetWindowAttribute(hwnd, DWMWA_CAPTION_COLOR, ref caption, sizeof(int));
    }

    private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20, DWMWA_CAPTION_COLOR = 35;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
}
