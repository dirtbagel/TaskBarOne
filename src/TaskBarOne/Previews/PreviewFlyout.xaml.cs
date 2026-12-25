using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using ManagedShell.WindowsTasks;
using TaskBarOne.Tasks;

namespace TaskBarOne.Previews;

/// <summary>
/// Live previews of an app's windows, shown above its icon on hover, or its name if it isn't open. The previews are DWM thumbnails:
/// the compositor draws each window's live content straight into this window, so it costs almost nothing. What the cards do
/// is in PreviewFlyout.Cards.cs.
/// </summary>
public partial class PreviewFlyout : Window
{
    private readonly Dictionary<ApplicationWindow, IntPtr> _thumbnails = new();
    private BarItem? _item;
    private FrameworkElement? _anchor;
    private IntPtr _hwnd;
    private double _clear;

    public PreviewFlyout()
    {
        InitializeComponent();
        SourceInitialized += (_, _) => SetUpWindow();
        Closed += (_, _) =>
        {
            EndCardDrag(false);
            EndPeek();
        };
        InitCards();
        Cards.LayoutUpdated += (_, _) => { if (IsVisible) UpdateThumbnails(); };
        SizeChanged += (_, _) => Reposition();
    }

    public BarItem? Item => _item;

    private static readonly DependencyProperty RiseProperty = DependencyProperty.Register(
        nameof(Rise), typeof(double), typeof(PreviewFlyout), new PropertyMetadata(0.0, (d, _) => ((PreviewFlyout)d).Reposition()));

    private double Rise => (double)GetValue(RiseProperty);

    // From one icon to the next it glides along the bar rather than jumping: how far it still has to go, in device pixels.
    private static readonly DependencyProperty GlideProperty = DependencyProperty.Register(
        "Glide", typeof(double), typeof(PreviewFlyout), new PropertyMetadata(0.0, (d, _) => ((PreviewFlyout)d).Reposition()));

    private double? _middle; // where its middle was last put
    private bool _glides;    // it's on another icon now

    /// <param name="clear">Room to leave above the icon, in DIPs, so a name doesn't cover it once magnified.</param>
    public void ShowFor(BarItem item, FrameworkElement anchor, double clear)
    {
        _clear = clear;
        if (_item != item)
        {
            _glides = IsVisible;
            if (_item is not null) _item.PropertyChanged -= OnItemChanged;
            _item = item;
            _item.PropertyChanged += OnItemChanged;
        }
        _anchor = anchor;
        LoadCards();

        if (!IsVisible)
        {
            // Rises the last few pixels, like the other pop-ups. The window itself moves, since live previews can't be faded.
            Theme.Motion.To(this, RiseProperty, 0, 180, from: 10);
            _middle = null;
            Theme.Motion.Halt(this, GlideProperty);
            SetValue(GlideProperty, 0.0);
            Show();
            Shell.WindowChrome.Colour(_hwnd); // the look may have changed since the last time
        }
        Reposition();
        // Not only when the layout next changes: on a slow start that was after the pop-up had been empty for a while.
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () => { if (IsVisible) UpdateThumbnails(); });
    }

    public void HideNow()
    {
        if (_item is not null) _item.PropertyChanged -= OnItemChanged;
        _item = null;
        EndCardDrag(false);
        EndPeek();
        ClearThumbnails();
        Cards.ItemsSource = null;
        Hide();
    }

    private void OnItemChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (_item is null) return;
        if (!_item.IsRunning && !ShowsName) // its last window closed; a name just stays
        {
            HideNow();
            return;
        }
        LoadCards();
    }

    private bool ShowsName => NameText.Visibility == Visibility.Visible;

    private void LoadCards()
    {
        if (_item is null) return;
        var windows = _item.IsFolder ? [] : _item.Windows; // a group's windows are in its fan
        NameText.Text = _item.AppName;
        NameText.Visibility = windows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        Cards.Visibility = windows.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        var current = Cards.ItemsSource as List<PreviewCard>;

        // Only rebuild when the set of windows changed, so hovering doesn't flicker on every title tick.
        if (current is not null && current.Select(c => c.Window).SequenceEqual(windows))
        {
            foreach (var card in current) card.Refresh();
            return;
        }

        EndCardDrag(false);
        EndPeek();
        ClearThumbnails();
        Cards.ItemsSource = windows.Select(w => new PreviewCard(w, _item.Icon)).ToList();
    }

    // ---- Placement: centred above the icon, kept on the icon's monitor ----

    private void Reposition()
    {
        if (_anchor is null || _hwnd == IntPtr.Zero || PresentationSource.FromVisual(_anchor) is null) return;

        var topLeft = _anchor.PointToScreen(new Point(0, 0));
        var bottomRight = _anchor.PointToScreen(new Point(_anchor.ActualWidth, _anchor.ActualHeight));

        // Use WPF's size: the native window rectangle can lag a layout pass behind when the content grows.
        var dpi = VisualTreeHelper.GetDpi(this);
        int w = (int)Math.Ceiling(ActualWidth * dpi.DpiScaleX), h = (int)Math.Ceiling(ActualHeight * dpi.DpiScaleY);
        if (w == 0 || h == 0) return;

        var info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        GetMonitorInfo(MonitorFromPoint(new POINT { X = (int)topLeft.X, Y = (int)topLeft.Y }, 2), ref info);
        var work = info.rcWork;

        int gap = (int)((ShowsName ? 8 : 13) * dpi.DpiScaleY), clear = ShowsName ? (int)(_clear * dpi.DpiScaleY) : 0;
        int x = (int)((topLeft.X + bottomRight.X) / 2 - w / 2.0);
        x = Math.Clamp(x, work.Left + gap, Math.Max(work.Left + gap, work.Right - w - gap));
        if (_glides && _middle is { } was)
        {
            _glides = false;
            Theme.Motion.To(this, GlideProperty, 0, 200, from: was - (x + w / 2.0)); // comes back in here, as each step does
            return;
        }
        double glide = (double)GetValue(GlideProperty);
        x += (int)Math.Round(glide);
        _middle = x + w / 2.0;
        int rise = (int)(Rise * dpi.DpiScaleY);
        int y = (int)topLeft.Y - h - gap - clear + rise;
        if (y < work.Top) y = (int)bottomRight.Y + gap + clear - rise; // bar at the top of the screen

        SetWindowPos(_hwnd, HWND_TOPMOST, x, y, 0, 0, SWP_NOSIZE | SWP_NOACTIVATE);
    }

    // ---- Thumbnails ----

    private void UpdateThumbnails()
    {
        if (_hwnd == IntPtr.Zero) return;
        double scale = VisualTreeHelper.GetDpi(this).DpiScaleX;

        foreach (var host in FindHosts(Cards))
        {
            if (host.Tag is not ApplicationWindow window || !host.IsVisible) continue;

            if (!_thumbnails.TryGetValue(window, out IntPtr thumb))
            {
                if (DwmRegisterThumbnail(_hwnd, window.Handle, out thumb) != 0) continue;
                _thumbnails[window] = thumb;
            }

            // Fit the window's shape inside the host rectangle, centred.
            var origin = host.TransformToAncestor(this).Transform(new Point(0, 0));
            double hostW = host.ActualWidth * scale, hostH = host.ActualHeight * scale;
            DwmQueryThumbnailSourceSize(thumb, out SIZE src);
            double fit = src.cx > 0 && src.cy > 0 ? Math.Min(hostW / src.cx, hostH / src.cy) : 1;
            double tw = src.cx * fit, th = src.cy * fit;
            double left = origin.X * scale + (hostW - tw) / 2, top = origin.Y * scale + (hostH - th) / 2;

            var props = new DWM_THUMBNAIL_PROPERTIES
            {
                dwFlags = DWM_TNP_RECTDESTINATION | DWM_TNP_VISIBLE | DWM_TNP_OPACITY | DWM_TNP_SOURCECLIENTAREAONLY,
                rcDestination = new RECT { Left = (int)left, Top = (int)top, Right = (int)(left + tw), Bottom = (int)(top + th) },
                fVisible = true,
                opacity = 255,
                fSourceClientAreaOnly = false,
            };
            DwmUpdateThumbnailProperties(thumb, ref props);
        }
    }

    private void ClearThumbnails()
    {
        foreach (var thumb in _thumbnails.Values) DwmUnregisterThumbnail(thumb);
        _thumbnails.Clear();
    }

    private static IEnumerable<Border> FindHosts(DependencyObject parent)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is Border { Name: "ThumbHost" } host) yield return host;
            foreach (var nested in FindHosts(child)) yield return nested;
        }
    }

    // ---- Window chrome: a non-activating tool window with Windows 11 rounded corners ----

    private void SetUpWindow()
    {
        _hwnd = new WindowInteropHelper(this).Handle;
        Shell.WindowChrome.MakeFlyout(_hwnd);
    }

    /// <summary>One preview card.</summary>
    public sealed class PreviewCard(ApplicationWindow window, ImageSource? appIcon) : System.ComponentModel.INotifyPropertyChanged
    {
        public ApplicationWindow Window { get; } = window;
        public string Title => Window.Title;
        public ImageSource? Icon => Window.Icon ?? appIcon; // a window seen for the first time has none yet
        public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
        public void Refresh() => PropertyChanged?.Invoke(this, new(string.Empty));
    }

    private const uint SWP_NOSIZE = 0x1, SWP_NOACTIVATE = 0x10;
    private static readonly IntPtr HWND_TOPMOST = new(-1);
    private const int DWM_TNP_RECTDESTINATION = 0x1, DWM_TNP_OPACITY = 0x4, DWM_TNP_VISIBLE = 0x8, DWM_TNP_SOURCECLIENTAREAONLY = 0x10;

    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] private struct SIZE { public int cx, cy; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFO { public int cbSize; public RECT rcMonitor, rcWork; public uint dwFlags; }

    [StructLayout(LayoutKind.Sequential)]
    private struct DWM_THUMBNAIL_PROPERTIES
    {
        public int dwFlags;
        public RECT rcDestination, rcSource;
        public byte opacity;
        [MarshalAs(UnmanagedType.Bool)] public bool fVisible;
        [MarshalAs(UnmanagedType.Bool)] public bool fSourceClientAreaOnly;
    }

    [DllImport("dwmapi.dll")] private static extern int DwmRegisterThumbnail(IntPtr dest, IntPtr src, out IntPtr thumb);
    [DllImport("dwmapi.dll")] private static extern int DwmUnregisterThumbnail(IntPtr thumb);
    [DllImport("dwmapi.dll")] private static extern int DwmUpdateThumbnailProperties(IntPtr thumb, ref DWM_THUMBNAIL_PROPERTIES props);
    [DllImport("dwmapi.dll")] private static extern int DwmQueryThumbnailSourceSize(IntPtr thumb, out SIZE size);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromPoint(POINT pt, uint flags);
    [DllImport("user32.dll")] private static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFO info);
}
