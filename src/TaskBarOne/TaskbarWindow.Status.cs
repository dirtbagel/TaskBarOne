using System.Collections.Specialized;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using ManagedShell.Common.Helpers;
using ManagedShell.WindowsTray;
using TaskBarOne.Status;

namespace TaskBarOne;

// The right-hand status area: tray icons, hidden-icons flyout, network/volume/battery, show desktop.
public partial class TaskbarWindow
{
    private readonly StatusServices _status;

    private void InitStatusArea()
    {
        _flyoutCloses.Tick += (_, _) =>
        {
            _flyoutCloses.Stop();
            if (!_flyoutHeld) TrayFlyout.IsOpen = false;
        };
        Closed += (_, _) => _flyoutCloses.Stop();
        NetworkIcon.DataContext = _status.Network;
        VolumeIcon.DataContext = _status.Volume;
        BatteryIcon.DataContext = _status.Battery;
        StatusButton.ToolTip = null; // each icon has its own

        if (_status.Tray is { } tray)
        {
            TrayList.ItemsSource = tray.Visible;
            HiddenTrayList.ItemsSource = tray.Hidden;
            // The tray outlives the bar, so a closed bar has to stop listening or it's never let go.
            NotifyCollectionChangedEventHandler onHiddenChanged = (_, _) => UpdateChevron();
            tray.Hidden.CollectionChanged += onHiddenChanged;
            Closed += (_, _) => tray.Hidden.CollectionChanged -= onHiddenChanged;
        }
        UpdateChevron();
        InitChevron();
        InitVolumeFlyout();
    }

    // Secondary bars carry the clock and show-desktop, like Windows 11; the tray lives on the main bar.
    private void HideStatusArea()
    {
        ChevronButton.Visibility = Visibility.Collapsed;
        TrayList.Visibility = Visibility.Collapsed;
        StatusButton.Visibility = Visibility.Collapsed;
    }

    private void UpdateChevron() =>
        ChevronButton.Visibility = _status.Tray?.Hidden.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

    // While the flyout is open, a click on the chevron is first taken by the flyout, which shuts on the press, yet
    // the chevron still gets a Click on the release. That Click opened it straight back up, so the chevron could
    // never close it. A Click whose press the chevron didn't see itself is that closing click, and is ignored.
    private bool _chevronPressed;

    private void InitChevron() =>
        ChevronButton.PreviewMouseLeftButtonDown += (_, _) => _chevronPressed = true;

    private void Chevron_Click(object sender, RoutedEventArgs e)
    {
        if (_chevronPressed) TrayFlyout.IsOpen = !TrayFlyout.IsOpen;
        _chevronPressed = false;
    }

    // The chevron points away from the screen edge, and flips while the flyout is open.
    private void TrayFlyout_Opened(object? sender, EventArgs e) => RotateChevron(IsTop ? 0 : 180);

    private void TrayFlyout_Closed(object? sender, EventArgs e)
    {
        _flyoutCloses.Stop();
        RotateChevron(IsTop ? 180 : 0);
        RestartHideTimer();
    }

    private void RotateChevron(double angle) =>
        Theme.Motion.To(ChevronRotation, System.Windows.Media.RotateTransform.AngleProperty, angle, 180);

    // ---- Tray icons: forward mouse input to the owning app, as the stock tray does. ----

    private static NotifyIcon? IconOf(object sender) => (sender as FrameworkElement)?.DataContext as NotifyIcon;

    private static uint CursorParam => MouseHelper.GetCursorPositionParam();

    private void TrayIcon_Loaded(object sender, RoutedEventArgs e)
    {
        UpdatePlacement(sender);
        SetTrayIconScaling(sender);
    }

    private void TrayIcon_MouseEnter(object sender, MouseEventArgs e)
    {
        UpdatePlacement(sender);
        IconOf(sender)?.IconMouseEnter(CursorParam);
    }

    private void TrayIcon_MouseLeave(object sender, MouseEventArgs e) => IconOf(sender)?.IconMouseLeave(CursorParam);

    private void TrayIcon_MouseMove(object sender, MouseEventArgs e) => IconOf(sender)?.IconMouseMove(CursorParam);

    private void TrayIcon_MouseDown(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        IconOf(sender)?.IconMouseDown(e.ChangedButton, CursorParam, GetDoubleClickTime());
    }

    private void TrayIcon_MouseUp(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true; // keeps the bar's own menu from opening on right-click
        var icon = IconOf(sender);
        // Right-clicking an icon in the hidden-icons flyout opens that app's menu: the flyout stays open under it,
        // as on Windows. A left click opens the app, and the flyout closes, once it can't become a double click any more:
        // some apps only answer to that, and closing at once took the icon away from under the second click.
        if (TrayFlyout.IsOpen && e.ChangedButton == MouseButton.Right && icon is not null) HoldFlyoutForMenu(icon);
        icon?.IconMouseUp(e.ChangedButton, CursorParam, GetDoubleClickTime());
        if (!TrayFlyout.IsOpen || _flyoutHeld) return;
        bool first = !_flyoutCloses.IsEnabled;
        _flyoutCloses.Stop();
        if (first && e.ChangedButton == MouseButton.Left)
        {
            _flyoutCloses.Interval = TimeSpan.FromMilliseconds(GetDoubleClickTime());
            _flyoutCloses.Start();
        }
        else TrayFlyout.IsOpen = false;
    }

    private readonly DispatcherTimer _flyoutCloses = new();

    // ---- Hidden-icons flyout held open while an icon's menu is up ----

    private static readonly TimeSpan MenuGrace = TimeSpan.FromMilliseconds(700), MenuHoldLimit = TimeSpan.FromMinutes(1);
    private readonly DispatcherTimer _flyoutMenuWatch = new() { Interval = TimeSpan.FromMilliseconds(150) };
    private bool _flyoutHeld;
    private DateTime _flyoutHeldSince;
    private uint _menuOwnerPid;

    private void HoldFlyoutForMenu(NotifyIcon icon)
    {
        // The app's menu takes the mouse and the foreground, which a StaysOpen="False" popup closes on.
        GetWindowThreadProcessId(icon.HWnd, out _menuOwnerPid);
        _flyoutHeld = true;
        _flyoutHeldSince = DateTime.Now;
        TrayFlyout.StaysOpen = true;
        if (_flyoutMenuWatch.Tag is null)
        {
            _flyoutMenuWatch.Tag = true;
            _flyoutMenuWatch.Tick += (_, _) => CheckFlyoutMenu();
            Closed += (_, _) => _flyoutMenuWatch.Stop();
        }
        _flyoutMenuWatch.Start();
    }

    // Polls only while held: done once the menu has gone (or never came).
    private void CheckFlyoutMenu()
    {
        var held = DateTime.Now - _flyoutHeldSince;
        if (TrayFlyout.IsOpen && held < MenuHoldLimit && (held < MenuGrace || AppMenuOpen())) return;

        _flyoutMenuWatch.Stop();
        _flyoutHeld = false;
        TrayFlyout.StaysOpen = false;
        // Picking from the menu closes the flyout; dismissing it with the cursor back on the flyout keeps it.
        if (TrayFlyout.IsOpen && TrayFlyout.Child?.IsMouseOver != true) TrayFlyout.IsOpen = false;
    }

    /// <summary>
    /// The menu is up: a standard Windows menu, or a custom-drawn one (Steam's) — a topmost or tool window of
    /// the icon's app in front.
    /// </summary>
    private bool AppMenuOpen()
    {
        if (NativeMenuOpen()) return true;
        var front = GetForegroundWindow();
        GetWindowThreadProcessId(front, out uint pid);
        if (pid == 0 || pid != _menuOwnerPid) return false;
        const long WS_EX_TOOLWINDOW = 0x80;
        long ex = GetWindowLongPtr(front, GWL_EXSTYLE).ToInt64();
        return (ex & (WS_EX_TOOLWINDOW | WS_EX_TOPMOST)) != 0;
    }

    // Apps that position their menus with Shell_NotifyIconGetRect need the icon's screen rectangle (device pixels).
    private static void UpdatePlacement(object sender)
    {
        if (sender is not FrameworkElement el || IconOf(sender) is not { } icon || !el.IsVisible) return;
        try
        {
            var topLeft = el.PointToScreen(new Point(0, 0));
            var bottomRight = el.PointToScreen(new Point(el.ActualWidth, el.ActualHeight));
            icon.Placement = new ManagedShell.Interop.NativeMethods.Rect
            {
                Left = (int)topLeft.X, Top = (int)topLeft.Y,
                Right = (int)bottomRight.X, Bottom = (int)bottomRight.Y,
            };
        }
        catch (InvalidOperationException)
        {
            // Not connected to a presentation source yet.
        }
    }

    // ---- Network / volume / battery ----

    private void Status_Click(object sender, RoutedEventArgs e) => ShellHelper.ShowActionCenter();

    private void Status_Wheel(object sender, MouseWheelEventArgs e)
    {
        _status.Volume.Adjust(e.Delta > 0 ? 2 : -2);
        ShowVolume();
        e.Handled = true;
    }

    private void Status_MouseUp(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Middle) return;
        _status.Volume.ToggleMute();
        ShowVolume();
        e.Handled = true;
    }

    // ---- The volume, shown for a moment while it's being changed here ----

    private readonly DispatcherTimer _volumeFlyoutTime = new() { Interval = TimeSpan.FromSeconds(1.4) };

    private void InitVolumeFlyout()
    {
        VolumeFlyout.Placement = IsTop ? System.Windows.Controls.Primitives.PlacementMode.Bottom : System.Windows.Controls.Primitives.PlacementMode.Top;
        // Centred over the speaker; the pop-up is placed by its left edge.
        VolumeFlyout.Opened += (_, _) =>
        {
            if (VolumeFlyout.Child is FrameworkElement body)
                VolumeFlyout.HorizontalOffset = (StatusButton.ActualWidth * _appliedScale - body.ActualWidth - body.Margin.Left - body.Margin.Right) / 2;
        };
        _volumeFlyoutTime.Tick += (_, _) =>
        {
            _volumeFlyoutTime.Stop();
            VolumeFlyout.IsOpen = false;
            RestartHideTimer();
        };
        // Windows reports the new level a moment after it's set.
        System.ComponentModel.PropertyChangedEventHandler onVolume = (_, _) => { if (VolumeFlyout.IsOpen) FillVolume(); };
        _status.Volume.PropertyChanged += onVolume;
        Closed += (_, _) =>
        {
            _status.Volume.PropertyChanged -= onVolume;
            _volumeFlyoutTime.Stop();
        };
    }

    private void ShowVolume()
    {
        if (!_status.Volume.HasDevice) return;
        FillVolume();
        VolumeFlyout.IsOpen = true;
        _volumeFlyoutTime.Stop();
        _volumeFlyoutTime.Start();
    }

    private void FillVolume()
    {
        var volume = _status.Volume;
        VolumeFlyoutGlyph.Text = volume.Glyph;
        VolumeFlyoutText.Text = volume.IsMuted ? "Mute" : $"{volume.Percent}%";
        VolumeFlyoutBar.Opacity = volume.IsMuted ? 0.35 : 1;
        Theme.Motion.To(VolumeFlyoutBar, WidthProperty, 130 * volume.Percent / 100.0, 120);
    }

    // ---- Show desktop ----

    private void ShowDesktop_Click(object sender, MouseButtonEventArgs e)
    {
        try
        {
            var type = Type.GetTypeFromProgID("Shell.Application");
            if (type is null) return;
            object shell = Activator.CreateInstance(type)!;
            type.InvokeMember("ToggleDesktop", System.Reflection.BindingFlags.InvokeMethod, null, shell, null);
            Marshal.ReleaseComObject(shell);
        }
        catch (Exception ex)
        {
            Log.Error("Couldn't toggle the desktop", ex);
        }
    }

    [DllImport("user32.dll")]
    private static extern int GetDoubleClickTime();
}
