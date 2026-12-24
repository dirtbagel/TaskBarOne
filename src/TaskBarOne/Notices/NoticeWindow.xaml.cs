using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using ManagedShell.WindowsTray;
using TaskBarOne.Shell;

namespace TaskBarOne.Notices;

/// <summary>One notification from a tray app, by the main bar. It leaves by itself, but not while the cursor is on it.</summary>
public partial class NoticeWindow : Window
{
    private readonly NotificationBalloon _balloon;
    private readonly Func<IntPtr> _bar;
    private readonly bool _barOnTop;
    private readonly DispatcherTimer _time = new();
    private bool _answered;

    /// <param name="bar">The main bar's window now: it's replaced when settings change.</param>
    public NoticeWindow(NotificationBalloon balloon, Func<IntPtr> bar, bool barOnTop)
    {
        InitializeComponent();
        _balloon = balloon;
        _bar = bar;
        _barOnTop = barOnTop;

        AppIcon.Source = balloon.NotifyIcon.Icon;
        AppName.Text = NameOf(balloon.NotifyIcon);
        Heading.Text = balloon.Title;
        Message.Text = balloon.Info;
        Message.Visibility = string.IsNullOrWhiteSpace(balloon.Info) ? Visibility.Collapsed : Visibility.Visible;
        Picture.Source = balloon.Icon;
        Picture.Visibility = balloon.Icon is null ? Visibility.Collapsed : Visibility.Visible;

        SourceInitialized += (_, _) => WindowChrome.MakeFlyout(new WindowInteropHelper(this).Handle);
        SizeChanged += (_, _) => Place();
        _time.Interval = TimeSpan.FromMilliseconds(Math.Clamp(balloon.Timeout, 5000, 30000));
        _time.Tick += (_, _) => Finish(BalloonVisibility.TimedOut);
        Loaded += (_, _) =>
        {
            Place();
            SlideIn();
            _balloon.SetVisibility(BalloonVisibility.Visible);
            _time.Start();
        };
        Closed += (_, _) => _time.Stop();
    }

    // The program's own description ("Steam"); the icon's tooltip can be a whole status report.
    private static string NameOf(NotifyIcon icon)
    {
        try
        {
            if (File.Exists(icon.Path) && System.Diagnostics.FileVersionInfo.GetVersionInfo(icon.Path).FileDescription is { Length: > 0 } name)
                return name;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return (icon.Title ?? "").Split('\n')[0].Trim();
    }

    // The app is told what became of it, as Windows would, once.
    private void Finish(BalloonVisibility how)
    {
        if (_answered) return;
        _answered = true;
        _balloon.SetVisibility(how);
        Close();
    }

    private void Notice_Click(object sender, MouseButtonEventArgs e)
    {
        if (_answered) return;
        _answered = true;
        _balloon.Click();
        Close();
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Finish(BalloonVisibility.TimedOut);

    private void Notice_MouseEnter(object sender, MouseEventArgs e) => _time.Stop();

    private void Notice_MouseLeave(object sender, MouseEventArgs e)
    {
        if (!_answered) _time.Start();
    }

    // Comes in from the side. The window itself moves: one that Windows gives round corners can't fade.
    private static readonly DependencyProperty SlideProperty = DependencyProperty.Register(
        nameof(Slide), typeof(double), typeof(NoticeWindow), new PropertyMetadata(0.0, (d, _) => ((NoticeWindow)d).Place()));

    private double Slide => (double)GetValue(SlideProperty);

    private void SlideIn()
    {
        if (Theme.Motion.Enabled)
            BeginAnimation(SlideProperty, new System.Windows.Media.Animation.DoubleAnimation(48, 0, Theme.Motion.Ms(320)) { EasingFunction = new System.Windows.Media.Animation.QuinticEase() });
    }

    /// <summary>The right-hand corner of the main bar's screen, clear of the bar.</summary>
    private void Place()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        IntPtr bar = _bar();
        if (hwnd == IntPtr.Zero || !GetWindowRect(bar, out var b)) return;
        var info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        GetMonitorInfo(MonitorFromWindow(bar, 2), ref info);
        var work = info.rcWork;

        var dpi = VisualTreeHelper.GetDpi(this);
        int gap = (int)(12 * dpi.DpiScaleX);
        int w = (int)Math.Ceiling(ActualWidth * dpi.DpiScaleX), h = (int)Math.Ceiling(ActualHeight * dpi.DpiScaleY);
        int y = _barOnTop ? Math.Max(work.Top, b.Bottom) + gap : Math.Min(work.Bottom, b.Top) - h - gap;
        SetWindowPos(hwnd, new IntPtr(-1), work.Right - w - gap + (int)(Slide * dpi.DpiScaleX), y, 0, 0, SWP_NOSIZE | SWP_NOACTIVATE);
    }

    private const uint SWP_NOSIZE = 0x1, SWP_NOACTIVATE = 0x10;

    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFO { public int cbSize; public RECT rcMonitor, rcWork; public uint dwFlags; }

    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
    [DllImport("user32.dll")] private static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFO info);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
}
