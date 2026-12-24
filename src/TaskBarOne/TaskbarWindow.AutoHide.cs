using System.Collections.Specialized;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using ManagedShell.AppBar;
using TaskBarOne.Display;
using TaskBarOne.Settings;
using TaskBarOne.Tasks;

namespace TaskBarOne;

/// <summary>
/// Auto-hide, for the bar and the dock alike: the content slides (or fades, or zooms) away and a near-invisible
/// strip on the bottom edge brings it back when the cursor touches it. The window covers other windows instead
/// of reserving space. The dock animates its two pills; the bar animates its whole strip.
/// </summary>
public partial class TaskbarWindow
{
    private static readonly TimeSpan PeekTime = TimeSpan.FromSeconds(1.5);
    private const double BaseAnimationMs = 240;

    // How far the content moves to be out of sight (up, at the top), in design DIPs.
    private double SlideDistance => (ContentHeight + (IsDock ? OuterGap : 0) + 4) * (IsTop ? -1 : 1);

    private readonly DispatcherTimer _hideTimer = new(); // interval: the hide-delay setting
    // Apps asking for attention, and when they last flashed. Flashing blinks on and off, so one alert is one peek.
    private readonly Dictionary<BarItem, DateTime> _flashing = [];
    private static readonly TimeSpan FlashForgotten = TimeSpan.FromSeconds(30);
    private bool _shown = true;
    private bool _clockPillShown;
    private bool _dragging;
    private DateTime _peekUntil;
    private ContextMenu? _openMenu;

    // Per monitor, fixed for the window's life: changing either rebuilds the bars.
    private readonly bool _autoHides, _overWindows;
    private bool AutoHides => _autoHides;

    /// <summary>Covers windows instead of keeping space clear: auto-hide, or a dock set to sit over windows.</summary>
    private bool CoversWindows => _autoHides || _overWindows;

    private static bool AutoHidesOn(AppBarScreen screen) => AppSettings.Current.OptionsFor(MonitorMetrics.StableId(screen.DeviceName)).AutoHide;
    private static bool OverWindowsOn(AppBarScreen screen) => IsDock && AppSettings.Current.OptionsFor(MonitorMetrics.StableId(screen.DeviceName)).OverWindows;

    // What moves: the two pills, or the whole bar.
    private FrameworkElement[] Sliders => IsDock ? [TaskPill, StatusPill] : [LayoutGrid];

    private void InitAutoHide()
    {
        if (!AutoHides) return;

        foreach (var part in Sliders)
        {
            part.RenderTransformOrigin = new Point(0.5, IsTop ? 0 : 1);
            part.RenderTransform = new TransformGroup { Children = { new ScaleTransform(), new TranslateTransform() } };
        }
        // The bar's top line lives outside the scaled content, so it gets its own slide.
        if (!IsDock) TopEdge.RenderTransform = new TranslateTransform();

        HotEdge.Visibility = Visibility.Visible;
        // Behind a fullscreen app (a game) the edge does nothing, as with the stock taskbar.
        HotEdge.MouseEnter += (_, _) => { if (BehindApp is null) ShowBar(); };
        // MouseEnter doesn't come again if WPF still thinks the cursor is over the edge from before the bar hid
        // (it hid under a menu or flyout resting there), which left the bar down until the cursor-check backstop.
        HotEdge.MouseMove += (_, _) => { if (!_shown && BehindApp is null) ShowBar(); };
        _edgeWatch.Tick += (_, _) => CheckEdge();
        Closed += (_, _) => _edgeWatch.Stop();
        MouseLeave += (_, _) => RestartHideTimer();
        _hideTimer.Tick += (_, _) =>
        {
            if (KeepsBarUp) return;
            _hideTimer.Stop();
            HideBar();
        };

        // An app asking for attention pops the bar up for a moment.
        foreach (var item in _barItems.Items) item.PropertyChanged += OnItemChanged;
        _barItems.Items.CollectionChanged += OnItemsChanged;

        HideBar(immediate: true);
    }

    private bool KeepsBarUp =>
        IsMouseOver || _dragging || _resizing || DateTime.Now < _peekUntil
        || TrayFlyout.IsOpen || Root.ContextMenu?.IsOpen == true || _openMenu?.IsOpen == true
        || _previews?.IsVisible == true || WidgetFlyout.IsOpen || StackFlyout.IsOpen || _fan is not null || OverflowFlyout.IsOpen || VolumeFlyout.IsOpen || _upForStart || NativeMenuOpen();

    /// <summary>
    /// A tray app's own menu (a standard Windows menu, owned by that app) is open on this monitor. The bar used to
    /// hide from under it, since the cursor left the bar for the menu.
    /// </summary>
    private bool NativeMenuOpen()
    {
        if (Handle == IntPtr.Zero) return false;
        var mine = MonitorFromWindow(Handle, 2);
        var menu = IntPtr.Zero;
        while ((menu = FindWindowEx(IntPtr.Zero, menu, "#32768", null)) != IntPtr.Zero)
            if (IsWindowVisible(menu) && MonitorFromWindow(menu, 2) == mine) return true;
        return false;
    }

    private void RestartHideTimer()
    {
        if (!AutoHides || !_shown) return;
        _hideTimer.Stop();
        _hideTimer.Start();
    }

    /// <summary>Shows the bar briefly, then lets it hide as usual (Win+number, apps asking for attention).</summary>
    private void PeekBar()
    {
        if (!AutoHides || BehindApp is not null) return;
        _peekUntil = DateTime.Now + PeekTime;
        ShowBar();
    }

    private void ShowBar()
    {
        RestartHideTimer();
        if (_shown) return;
        _shown = true;
        _edgeWatch.Stop();
        if (BehindApp is null && Handle != IntPtr.Zero) SetOnTop(true);
        LayoutGrid.Visibility = Visibility.Visible;
        UpdateWidgetsRunning();
        Animate(shown: true, immediate: false);
        RestartHideTimer();
    }

    private void HideBar(bool immediate = false)
    {
        _shown = false;
        _edgeWatch.Start();
        UpdateWidgetsRunning();
        Animate(shown: false, immediate);
    }

    // Backstop for the hot edge, which has been seen to stop catching the mouse after running a while (cause
    // unknown; fixed by a restart). While hidden, a cheap cursor check — no drawing — brings the bar up anyway.
    private readonly DispatcherTimer _edgeWatch = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(150) };
    private DateTime _edgeLogged;

    private void CheckEdge()
    {
        if (_shown || Handle == IntPtr.Zero || !GetCursorPos(out var p)) return;
        // Behind a real fullscreen app (a game) the edge does nothing, as with the stock taskbar, but only
        // while that app really is still there.
        if (BehindApp is not null) CheckZOrder();
        if (BehindApp is not null) return;
        var m = MonitorRect();
        bool atEdge = p.X >= m.Left && p.X < m.Right && (IsTop ? p.Y <= m.Top + 1 : p.Y >= m.Bottom - 2);
        if (!atEdge) return;

        // The hot edge missed it: note what it looked like, once a minute at most, to find the real cause.
        if (DateTime.Now - _edgeLogged > TimeSpan.FromMinutes(1))
        {
            _edgeLogged = DateTime.Now;
            GetWindowRect(Handle, out var r);
            var edge = HotEdge.IsVisible ? HotEdge.TransformToAncestor(this).TransformBounds(new Rect(HotEdge.RenderSize)) : Rect.Empty;
            Log.Error($"[autohide] edge reached without the hot edge: hwnd {r.Left},{r.Top}-{r.Right},{r.Bottom}, " +
                      $"wpf top {Top:0.#} height {Height:0.#} actual {ActualHeight:0.#}, hot edge {edge} visible {HotEdge.IsVisible}, " +
                      $"captured {System.Windows.Input.Mouse.Captured?.GetType().Name ?? "none"}, " +
                      $"under cursor {Describe(WindowFromPoint(p))}");
        }
        CheckZOrder();
        ShowBar();
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool GetCursorPos(out POINT p);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern IntPtr WindowFromPoint(POINT p);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hwnd, out RECT r);

    private struct POINT { public int X, Y; }
    private struct RECT { public int Left, Top, Right, Bottom; }

    private static TimeSpan AnimationTime(bool immediate)
    {
        var s = AppSettings.Current;
        return TimeSpan.FromMilliseconds(immediate || s.DockAnimation == DockAnimationOption.None || !Theme.Motion.Enabled
            ? 0 : BaseAnimationMs / Math.Clamp(s.AnimationSpeed, 0.25, 4));
    }

    private void Animate(bool shown, bool immediate)
    {
        var style = AppSettings.Current.DockAnimation;
        // A screen-wide strip shrinking to its middle looks odd: the bar fades instead.
        if (!IsDock && style == DockAnimationOption.Zoom) style = DockAnimationOption.Fade;
        var duration = AnimationTime(immediate);

        // Zoom overshoots a touch on the way in, so it pops rather than just grows.
        IEasingFunction ease = shown && style == DockAnimationOption.Zoom
            ? new BackEase { Amplitude = 0.35, EasingMode = EasingMode.EaseOut }
            : shown ? new QuinticEase() : new CubicEase { EasingMode = EasingMode.EaseIn };

        double opacity = shown || style is DockAnimationOption.Slide or DockAnimationOption.None ? 1 : 0;
        double slide = shown || style is not (DockAnimationOption.Slide or DockAnimationOption.None) ? 0 : SlideDistance;
        double scale = shown || style != DockAnimationOption.Zoom ? 1 : 0.4;

        UpdateBlur();
        TrackBlur(true);
        UpdateClockPill(immediate);

        var fade = new DoubleAnimation(opacity, duration) { EasingFunction = ease };
        fade.Completed += (_, _) =>
        {
            if (!_shown) LayoutGrid.Visibility = Visibility.Hidden;
            TrackBlur(false);
            UpdateBlur();
        };
        LayoutGrid.BeginAnimation(OpacityProperty, fade);

        foreach (var part in Sliders)
        {
            var parts = ((TransformGroup)part.RenderTransform).Children;
            var zoom = (ScaleTransform)parts[0];
            zoom.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(scale, duration) { EasingFunction = ease });
            zoom.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(scale, duration) { EasingFunction = ease });
            parts[1].BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(slide, duration) { EasingFunction = ease });
        }

        if (TopEdge.RenderTransform is TranslateTransform edge)
        {
            edge.BeginAnimation(TranslateTransform.YProperty,
                new DoubleAnimation(slide * _appliedScale, duration) { EasingFunction = ease });
            TopEdge.BeginAnimation(OpacityProperty, new DoubleAnimation(opacity, duration) { EasingFunction = ease });
        }
    }

    /// <summary>"Keep clock visible": a small clock in the corner while the rest is hidden, on the main bar.</summary>
    private void UpdateClockPill(bool immediate)
    {
        bool show = AutoHides && _isPrimary && AppSettings.Current.KeepClockVisible && !_shown;
        if (show == _clockPillShown) return;
        _clockPillShown = show;

        if (show) ClockPill.Visibility = Visibility.Visible;
        var fade = new DoubleAnimation(show ? 1 : 0, AnimationTime(immediate));
        fade.Completed += (_, _) =>
        {
            if (!_clockPillShown) ClockPill.Visibility = Visibility.Collapsed;
        };
        ClockPill.BeginAnimation(OpacityProperty, fade);
    }

    private void OnItemsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        foreach (BarItem item in e.OldItems ?? Array.Empty<BarItem>())
        {
            item.PropertyChanged -= OnItemChanged;
            _flashing.Remove(item);
        }
        foreach (BarItem item in e.NewItems ?? Array.Empty<BarItem>())
            item.PropertyChanged += OnItemChanged;
    }

    private void OnItemChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is not BarItem item) return;
        // Switching to the app answers it; the next alert peeks again.
        if (item.IsActive)
        {
            _flashing.Remove(item);
            return;
        }
        if (!item.IsFlashing) return;

        // Peek when an alert starts, not on every blink of it. An app quiet for a while starts a new alert.
        var now = DateTime.Now;
        bool newAlert = !_flashing.TryGetValue(item, out var last) || now - last > FlashForgotten;
        _flashing[item] = now;
        if (newAlert) PeekBar();
    }
}
