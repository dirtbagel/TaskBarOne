using System.ComponentModel;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using ManagedShell;
using ManagedShell.AppBar;
using ManagedShell.Common.Helpers;
using ManagedShell.WindowsTasks;
using TaskBarOne.Display;
using TaskBarOne.Settings;
using TaskBarOne.Status;
using TaskBarOne.Tasks;

namespace TaskBarOne;

public partial class TaskbarWindow : AppBarWindow
{
    private const int HotkeyQuitId = 1;

    private readonly DispatcherTimer _clockTimer = new();
    private readonly TaskGroups _taskGroups;
    private readonly BarItems _barItems;
    private readonly bool _isPrimary;
    private Point? _dragStart;

    public event EventHandler? QuitRequested;

    /// <param name="contentScale">Scales the whole bar (height and contents) so it matches other monitors physically.</param>
    public TaskbarWindow(ShellManager shell, TaskGroups taskGroups, StatusServices status,
                         AppBarScreen screen, bool isPrimary, double contentScale)
        : base(shell.AppBarManager, shell.ExplorerHelper, shell.FullScreenHelper,
               screen, IsTop ? AppBarEdge.Top : AppBarEdge.Bottom,
               AutoHidesOn(screen) || OverWindowsOn(screen) ? AppBarMode.None : AppBarMode.Normal,
               BarHeightFor(AutoHidesOn(screen) || OverWindowsOn(screen)) * contentScale * AppSettings.Current.BarSize)
    {
        _autoHides = AutoHidesOn(screen);
        _overWindows = OverWindowsOn(screen);
        InitializeComponent();
        _isPrimary = isPrimary;
        _monitorScale = contentScale;
        ApplyLayout();

        _taskGroups = taskGroups;
        _barItems = new BarItems(taskGroups, screen.HMonitor, isPrimary);
        TaskList.ItemsSource = _barItems.Items;

        _status = status;
        if (isPrimary) InitStatusArea();
        else HideStatusArea();

        InitPreviews();
        InitBackdrop();
        InitAutoHide();
        InitZOrderRepair();
        InitResizeGrip();
        InitMagnify();
        InitWidgets();
        InitUpdateButton();
        InitOverflow();
        InitHoldOver();

        _clockTimer.Tick += (_, _) => UpdateClock();
        ApplySettings();
        AppSettings.Current.PropertyChanged += OnSettingChanged;

        TaskArea.SizeChanged += (_, _) => PlaceTaskArea();
        StatusArea.SizeChanged += (_, _) => PlaceTaskArea();
        Root.SizeChanged += (_, _) => PlaceTaskArea();

        SourceInitialized += (_, _) =>
        {
            HookWindowMessages();
            SizeTopEdge();
        };
        DpiChanged += (_, _) => SizeTopEdge();
        Closed += (_, _) =>
        {
            AppSettings.Current.PropertyChanged -= OnSettingChanged;
            _barItems.Dispose();
            _clockTimer.Stop();
            _hideTimer.Stop();
            _startWatch.Stop();
            if (_isPrimary) UnregisterHotKey(Handle, HotkeyQuitId);
        };
    }

    // Dock mode: the space kept clear around the pills, in design DIPs (scaled with everything else).
    private Thickness DockGap
    {
        get
        {
            double m = AppSettings.Current.DockMargin;
            double inner = 4 + Headroom;
            return IsTop ? new(m, m, m, inner) : new(m, inner, m, m);
        }
    }

    // No rounder than a capsule.
    private static double DockCornerRadius => Math.Clamp(AppSettings.Current.DockRoundness, 0, ContentHeight / 2);

    private static bool IsDock => AppSettings.Current.Layout == LayoutOption.Dock;

    private static bool IsTop => AppSettings.Current.Position == PositionOption.Top;

    // The dock's gap on the screen-edge side, and on the side facing windows (where magnified icons grow).
    private double OuterGap => IsTop ? DockGap.Top : DockGap.Bottom;
    private double InnerGap => IsTop ? DockGap.Bottom : DockGap.Top;

    /// <summary>Design height of the whole window, including the dock's gaps. The space it reserves follows it.</summary>
    private double BarHeight => BarHeightFor(CoversWindows);

    // The same before the window exists: the gap on the screen side, plus 4 and any headroom on the inner side.
    private static double BarHeightFor(bool coversWindows) =>
        ContentHeight + (IsDock ? AppSettings.Current.DockMargin + 4 + HeadroomFor(coversWindows) : 0);

    // The dock grows a little with its icons, so the open-app marker keeps clear of them.
    private static double DockExtra => !IsDock ? 0 : AppSettings.Current.IconSize switch
    {
        IconSizeOption.Small => 4,
        IconSizeOption.Large => 8,
        _ => 6,
    };

    /// <summary>Design height of the bar, or of the dock's pills, before scaling.</summary>
    private static double ContentHeight => MonitorMetrics.BaseHeight + DockExtra;

    // This monitor's physical-size match; the user's taskbar size multiplies it.
    private readonly double _monitorScale;
    private double _appliedScale = 1;

    /// <summary>
    /// Everything inside is laid out at the 48-DIP design size, then scaled as one. Size and dock gaps change
    /// live: the window (and the space it reserves) is resized in place rather than rebuilt.
    /// </summary>
    private void ApplySize()
    {
        double scale = _monitorScale * AppSettings.Current.BarSize;
        if (Math.Abs(scale - _appliedScale) > 0.0001)
        {
            _appliedScale = scale;
            Root.LayoutTransform = Math.Abs(scale - 1) > 0.001 ? new ScaleTransform(scale, scale) : Transform.Identity;
            Tasks.CrispIcon.SetContentScale(Root, scale); // icons re-render at the new whole-pixel size
        }

        SizeOutlines();
        if (IsDock)
        {
            LayoutGrid.Margin = DockGap;
            StatusPill.Margin = new Thickness(DockGap.Left, 0, 0, 0);
            TaskPill.CornerRadius = StatusPill.CornerRadius = new CornerRadius(DockCornerRadius);
            double edge = Math.Max(4, OuterGap);
            ClockPill.Margin = new Thickness(0, IsTop ? edge : 0, Math.Max(4, DockGap.Right), IsTop ? 0 : edge);
        }
        else
        {
            ClockPill.Margin = new Thickness(0, IsTop ? 4 : 0, 6, IsTop ? 0 : 4);
        }

        double height = BarHeight * scale;
        if (Math.Abs(DesiredHeight - height) > 0.01)
        {
            DesiredHeight = height;
            UpdatePosition();
        }
    }

    /// <summary>Set once per window: changing the layout rebuilds the bars, since the reserved height changes too.</summary>
    private void ApplyLayout()
    {
        if (IsTop)
        {
            // The highlight line faces the windows; the auto-hide trigger and the clock pill sit on the screen edge.
            TopEdge.VerticalAlignment = VerticalAlignment.Bottom;
            HotEdge.VerticalAlignment = VerticalAlignment.Top;
            ClockPill.VerticalAlignment = VerticalAlignment.Top;
            TrayFlyout.Placement = PlacementMode.Bottom;
            TrayFlyout.VerticalOffset = 4;
            ChevronRotation.Angle = 180;
        }

        if (!IsDock) return;

        // The clear parts of a transparent window let clicks through to whatever is behind.
        TopEdge.Visibility = Visibility.Collapsed;
        foreach (var pill in new[] { TaskPill, StatusPill })
        {
            pill.SetResourceReference(Border.BorderBrushProperty, "PillEdge");
            pill.ShadowReach = 5;
            pill.SnapsToDevicePixels = true;
            // Inherited: the icons inside keep smooth sub-pixel motion for the magnify and zoom animations.
            pill.Child.SnapsToDevicePixels = false;
        }
        TaskPill.Padding = new Thickness(2, 0, 2, 0);
        StatusPill.Padding = new Thickness(4, 0, 6, 0);
        ShowDesktopSliver.CornerRadius = new CornerRadius(4);
    }

    /// <summary>
    /// With auto-hide (or the dock over windows), maximised windows fill the whole monitor, which ManagedShell takes
    /// for a fullscreen app and drops the bar behind it, so the dock would never come back. Only real fullscreen
    /// should do that.
    /// </summary>
    protected override void OnFullScreenEnter(FullScreenApp app)
    {
        if (CoversWindows && IsMaximisedApp(app.hWnd)) return;
        Log.Debug(Log.DebugFullScreen, $"[fullscreen] behind {Describe(app.hWnd)} on {Screen.DeviceName}");
        BehindApp = app;
        _setAside = null;
        base.OnFullScreenEnter(app);
    }

    // A maximised ordinary window keeps its title bar or resize border; a borderless game reports itself
    // maximised too, but has neither, and is treated as fullscreen.
    private static bool IsMaximisedApp(IntPtr hwnd)
    {
        const long WS_CAPTION = 0x00C00000, WS_THICKFRAME = 0x00040000;
        return IsZoomed(hwnd) && (GetWindowLongPtr(hwnd, -16).ToInt64() & (WS_CAPTION | WS_THICKFRAME)) != 0;
    }

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int index);

    protected override void OnFullScreenLeave()
    {
        if (BehindApp is { } app) Log.Debug(Log.DebugFullScreen, $"[fullscreen] {Describe(app.hWnd)} left, on {Screen.DeviceName}");
        BehindApp = _setAside = null;
        base.OnFullScreenLeave();
    }

    [DllImport("user32.dll")]
    private static extern bool IsZoomed(IntPtr hwnd);

    // One device pixel, whatever the monitor's scaling.
    private void SizeTopEdge()
    {
        double dpi = VisualTreeHelper.GetDpi(this).DpiScaleY;
        TopEdge.Height = 1 / dpi;
        HotEdge.Height = 2 / dpi;
        SizeOutlines();
    }

    // Pill outlines too are one device pixel (inside the scaled Root, so the scale is divided out) and snapped to
    // the pixel grid: a 1-DIP line scaled to 0.75 px on the second monitor smeared over two pixels and looked soft.
    private void SizeOutlines()
    {
        SizeTrayIcons();
        var hairline = new Thickness(1 / (_appliedScale * VisualTreeHelper.GetDpi(this).DpiScaleX));
        ClockPill.BorderThickness = hairline;
        if (IsDock) TaskPill.BorderThickness = StatusPill.BorderThickness = hairline;
    }

    /// <summary>Device pixels a tray icon is drawn at: Windows' small-icon size on this monitor.</summary>
    private int _trayIconPixels = 16;

    // Tray icons are small bitmaps made for whole pixels. Scaled with the bar (a 0.96 taskbar size drew a 16 px icon
    // at 15.4 px) they smeared, so they're sized to come out at exactly the small-icon size after the scaling.
    private void SizeTrayIcons()
    {
        double dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
        _trayIconPixels = (int)Math.Round(16 * dpi);
        Resources["TrayIconSize"] = _trayIconPixels / (dpi * _appliedScale);
    }

    /// <summary>
    /// Drawn 1:1, nearest-neighbour keeps every pixel crisp even when the bar's scaling leaves the icon between
    /// pixels. A bitmap of another size is still resampled smoothly.
    /// </summary>
    private void SetTrayIconScaling(object sender)
    {
        if (sender is not Border { Child: Image image }) return;
        bool exact = image.Source is System.Windows.Media.Imaging.BitmapSource bmp && bmp.PixelWidth == _trayIconPixels;
        RenderOptions.SetBitmapScalingMode(image, exact ? BitmapScalingMode.NearestNeighbor : BitmapScalingMode.HighQuality);
    }

    private void OnSettingChanged(object? sender, PropertyChangedEventArgs e) => ApplySettings();

    private void ApplySettings()
    {
        var s = AppSettings.Current;

        var (icon, tile) = s.IconMetrics;
        Application.Current.Resources["TaskIconSize"] = icon;
        Application.Current.Resources["TaskTileWidth"] = tile;
        Application.Current.Resources["TaskTileHeight"] = 36 + DockExtra; // the button keeps 6 clear above and below
        // The lit tile: 4 clear of a bar's edges, as in Windows 11; 6 in a dock, whose corners it follows.
        Application.Current.Resources["TileInset"] = IsDock ? new Thickness(1, 0, 1, 0) : new Thickness(1, -2, 1, -2);
        Application.Current.Resources["HoverInset"] = IsDock ? new Thickness(3, 6, 3, 6) : new Thickness(3, 4, 3, 4);

        DateText.Visibility = s.ShowDate ? Visibility.Visible : Visibility.Collapsed;
        _hideTimer.Interval = TimeSpan.FromSeconds(Math.Clamp(s.HideDelay, 0.1, 10));
        ApplySize();
        ApplyBackdrop();
        PlaceTaskArea();
        ApplyWidgets();
        ApplyStacks();
        UpdateClock();
        UpdateClockPill(immediate: false);
    }

    /// <summary>
    /// Centred means centred on the screen, as on Windows 11, not in the space left of the status area.
    /// If the icons grow into the status area, they slide left just enough to clear it.
    /// </summary>
    private void PlaceTaskArea()
    {
        TuckApps();
        var alignment = AppSettings.Current.Alignment;
        if (alignment != AlignmentOption.Center)
        {
            Grid.SetColumnSpan(TaskPill, 1);
            TaskPill.HorizontalAlignment = alignment == AlignmentOption.Left ? HorizontalAlignment.Left : HorizontalAlignment.Right;
            return;
        }

        double barWidth = LayoutGrid.ActualWidth;
        double statusWidth = StatusPill.ActualWidth + StatusPill.Margin.Left;
        double iconsWidth = TaskPill.ActualWidth;
        bool fitsCentred = barWidth == 0 || (barWidth + iconsWidth) / 2 <= barWidth - statusWidth;

        Grid.SetColumnSpan(TaskPill, fitsCentred ? 2 : 1);
        TaskPill.HorizontalAlignment = fitsCentred ? HorizontalAlignment.Center : HorizontalAlignment.Right;
    }

    // Ticks on the second only when seconds are shown; otherwise once a minute, on the minute.
    private void UpdateClock()
    {
        var now = DateTime.Now;
        bool seconds = AppSettings.Current.ShowSeconds;
        TimeText.Text = now.ToString(seconds ? "T" : "t", CultureInfo.CurrentCulture);
        ClockPillText.Text = TimeText.Text;
        DateText.Text = now.ToString("d", CultureInfo.CurrentCulture);
        ClockButton.ToolTip = now.ToString("D", CultureInfo.CurrentCulture);

        var untilNext = seconds
            ? TimeSpan.FromMilliseconds(1000 - now.Millisecond)
            : TimeSpan.FromSeconds(60 - now.Second) - TimeSpan.FromMilliseconds(now.Millisecond);
        _clockTimer.Interval = untilNext + TimeSpan.FromMilliseconds(20);
        _clockTimer.Start();
    }

    private void HookWindowMessages()
    {
        HwndSource.FromHwnd(Handle)?.AddHook(WindowHook);
        if (_isPrimary && !RegisterHotKey(Handle, HotkeyQuitId, MOD_CONTROL | MOD_ALT | MOD_SHIFT | MOD_NOREPEAT, VK_Q))
            Log.Error("Couldn't register the Ctrl+Alt+Shift+Q quit hotkey (another app may own it)");
    }

    private IntPtr WindowHook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_HOTKEY && wParam.ToInt32() == HotkeyQuitId)
        {
            handled = true;
            QuitRequested?.Invoke(this, EventArgs.Empty);
        }
        else if (msg == WM_POWERBROADCAST && _isPrimary)
        {
            _status.Battery.Refresh();
        }
        else if (msg == WM_WINDOWPOSCHANGED)
        {
            FollowBlur();
        }
        else if (msg == WM_MOUSEACTIVATE && StartButton.IsMouseOver)
        {
            // Like the stock Start button, clicking it doesn't take focus: Start keeps it, so the toggle can close it.
            handled = true;
            return MA_NOACTIVATE;
        }
        return IntPtr.Zero;
    }

    // ---- App icons ----

    private static BarItem? ItemOf(object sender) => (sender as FrameworkElement)?.DataContext as BarItem;

    private void Task_Press(object sender, MouseButtonEventArgs e)
    {
        HidePreviews();
        ItemOf(sender)?.NotePress();
        _dragStart = e.GetPosition(this);
    }

    // Drag an icon sideways to reorder. Icons move live under the cursor; the order is saved on drop.
    private void Task_MouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || _dragStart is not { } start
            || sender is not Button button || ItemOf(sender) is not { } item)
            return;

        var delta = e.GetPosition(this) - start;
        if (Math.Abs(delta.X) < SystemParameters.MinimumHorizontalDragDistance
            && Math.Abs(delta.Y) < SystemParameters.MinimumVerticalDragDistance)
            return;

        _dragStart = null;
        button.ReleaseMouseCapture();
        _dragging = true;
        DragDrop.DoDragDrop(button, new DataObject(typeof(BarItem), item), DragDropEffects.Move);
        _dragging = false;
        RestartHideTimer();
    }

    private void TaskList_DragOver(object sender, DragEventArgs e)
    {
        // Anything else (a folder from File Explorer) goes on to the pill, which can make it a stack. Held over an open
        // app, it brings that app up to be dropped into.
        if (e.Data.GetData(typeof(BarItem)) is not BarItem dragged)
        {
            HoldOver(ItemAt(e));
            return;
        }

        e.Effects = DragDropEffects.Move;
        e.Handled = true;

        for (int i = 0; i < TaskList.Items.Count; i++)
        {
            if (TaskList.ItemContainerGenerator.ContainerFromIndex(i) is not FrameworkElement container) continue;
            double x = e.GetPosition(container).X;
            if (x >= 0 && x < container.ActualWidth)
            {
                if (TaskList.Items[i] is BarItem target && target != dragged)
                    _taskGroups.Move(dragged.Group, _taskGroups.Groups.IndexOf(target.Group));
                return;
            }
        }
    }

    private BarItem? ItemAt(DragEventArgs e)
    {
        for (int i = 0; i < TaskList.Items.Count; i++)
        {
            if (TaskList.ItemContainerGenerator.ContainerFromIndex(i) is FrameworkElement container
                && e.GetPosition(container).X is var x && x >= 0 && x < container.ActualWidth)
                return TaskList.Items[i] as BarItem;
        }
        return null;
    }

    private readonly DispatcherTimer _holdOver = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private BarItem? _heldOver;

    // The same app for half a second, as on Windows' own taskbar: just passing over brings nothing up.
    private void HoldOver(BarItem? item)
    {
        if (item == _heldOver) return;
        _heldOver = item;
        _holdOver.Stop();
        if (item?.IsRunning == true) _holdOver.Start();
    }

    private void InitHoldOver()
    {
        TaskList.DragLeave += (_, _) => HoldOver(null);
        _holdOver.Tick += (_, _) =>
        {
            _holdOver.Stop();
            if (_heldOver is { IsActive: false } item) Input.WinNumberKeys.WithForegroundRights(() => item.Step(0));
        };
        Closed += (_, _) => _holdOver.Stop();
    }

    private void TaskList_Drop(object sender, DragEventArgs e)
    {
        HoldOver(null);
        if (e.Data.GetData(typeof(BarItem)) is not BarItem) return;
        _taskGroups.SaveOrder();
        e.Handled = true;
    }

    private void Task_Click(object sender, RoutedEventArgs e)
    {
        if (ItemOf(sender) is not { } item) return;

        bool another = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
        if (another || !item.IsRunning) Jump(item);
        if (another) item.Launch();
        else item.Activate();
    }

    private void Task_MouseUp(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Middle && ItemOf(sender) is { } item)
        {
            Jump(item);
            item.Launch();
            e.Handled = true;
        }
    }

    private int _wheel;

    // Scrolling on an app steps through its windows. A smooth wheel or touchpad sends many small turns; 120 is one notch.
    private void Task_Wheel(object sender, MouseWheelEventArgs e)
    {
        if (ItemOf(sender) is not { } item) return;
        e.Handled = true;
        if (Math.Sign(e.Delta) != Math.Sign(_wheel)) _wheel = 0;
        _wheel += e.Delta;
        if (Math.Abs(_wheel) < 120) return;
        int step = _wheel > 0 ? -1 : 1;
        _wheel = 0;
        HidePreviews();
        Input.WinNumberKeys.WithForegroundRights(() => item.Step(step));
    }

    private const double JumpHeight = 7; // design DIPs

    /// <summary>An app being started hops away from the screen edge, landing with a tiny rebound.</summary>
    private void Jump(BarItem item)
    {
        if (!Theme.Motion.Enabled) return;
        if (TaskList.ItemContainerGenerator.ContainerFromItem(item) is not ContentPresenter container
            || container.ContentTemplate?.FindName("JumpBox", container) is not FrameworkElement box) return;

        double up = IsTop ? JumpHeight : -JumpHeight;
        if (box.RenderTransform is not TranslateTransform hop) box.RenderTransform = hop = new TranslateTransform();

        var jump = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(300) };
        var ms = (double t) => KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(t));
        jump.KeyFrames.Add(new EasingDoubleKeyFrame(up, ms(100), new QuadraticEase { EasingMode = EasingMode.EaseOut }));
        jump.KeyFrames.Add(new EasingDoubleKeyFrame(0, ms(210), new QuadraticEase { EasingMode = EasingMode.EaseIn }));
        jump.KeyFrames.Add(new EasingDoubleKeyFrame(up * 0.2, ms(255), new QuadraticEase { EasingMode = EasingMode.EaseOut }));
        jump.KeyFrames.Add(new EasingDoubleKeyFrame(0, ms(300), new QuadraticEase { EasingMode = EasingMode.EaseIn }));
        hop.BeginAnimation(TranslateTransform.YProperty, jump);
    }

    // Built on demand so it always lists the app's current windows.
    private void Task_RightClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is not Button button || ItemOf(sender) is not { } item) return;
        e.Handled = true;
        HidePreviews();

        var group = item.Group;
        var windows = item.Windows;
        var menu = _openMenu = new ContextMenu { PlacementTarget = button, Placement = IsTop ? PlacementMode.Bottom : PlacementMode.Top };
        menu.Closed += (_, _) => RestartHideTimer();

        // What the app itself offers: a private window, a new message…
        var actions = Shell.JumpList.Actions(group.AppId);
        foreach (var action in actions)
        {
            var entry = new MenuItem { Header = MenuText(action.Name), ToolTip = action.Description.Length > 0 ? action.Description : null };
            entry.Click += (_, _) => action.Run();
            menu.Items.Add(entry);
        }
        if (actions.Count > 0) menu.Items.Add(new Separator());

        // Jump list: the app's recent files, as on the stock taskbar.
        int iconPixels = (int)Math.Round(16 * VisualTreeHelper.GetDpi(this).DpiScaleX); // drawn at exactly this many
        var recent = Shell.ShellInterop.GetRecentItems(group.AppId, 8);
        if (recent.Count > 0)
        {
            menu.Items.Add(new MenuItem { Header = "Recent", IsEnabled = false });
            foreach (var (name, path) in recent)
            {
                var entry = new MenuItem
                {
                    Header = MenuText(name),
                    ToolTip = path,
                    Icon = new Image { Source = Shell.ShellInterop.GetIcon(path, iconPixels), Width = 16, Height = 16 },
                };
                entry.Click += (_, _) => ShellHelper.StartProcess(path, "", "open", "");
                menu.Items.Add(entry);
            }
            menu.Items.Add(new Separator());
        }

        if (windows.Count > 1)
        {
            foreach (var window in windows)
            {
                var entry = new MenuItem { Header = MenuText(window.Title), IsChecked = window.State == ApplicationWindow.WindowState.Active };
                entry.Click += (_, _) => window.BringToFront();
                menu.Items.Add(entry);
            }
            menu.Items.Add(new Separator());
        }

        var launch = new MenuItem { Header = MenuText(group.AppName), Icon = new Image { Source = group.Icon, Width = 16, Height = 16 } };
        launch.Click += (_, _) => item.Launch();
        menu.Items.Add(launch);

        var pin = new MenuItem { Header = group.IsPinned ? "Unpin from taskbar" : "Pin to taskbar" };
        pin.Click += (_, _) =>
        {
            if (group.IsPinned) _taskGroups.Unpin(group);
            else _taskGroups.Pin(group);
        };
        menu.Items.Add(pin);

        if (windows.Count > 0)
        {
            menu.Items.Add(new Separator());
            var close = new MenuItem { Header = windows.Count > 1 ? "Close all windows" : "Close window" };
            close.Click += (_, _) => item.CloseAll();
            menu.Items.Add(close);
        }

        menu.IsOpen = true;
    }

    // Menu headers treat "_" as an access-key marker, so "my_file.txt" showed as "myfile.txt"; doubled, it's literal.
    private static string MenuText(string? text) => (text ?? "").Replace("_", "__");

    /// <summary>Win+number: the app at that position, as if its icon were clicked (Shift: new window).</summary>
    public void ActivateByIndex(int index, bool newWindow)
    {
        var present = _barItems.Present;
        if (index < 0 || index >= present.Count) return;
        var item = present[index];
        HidePreviews();
        PeekBar();

        if (newWindow)
        {
            item.Launch();
            return;
        }
        item.NotePress(); // keyboard doesn't take focus, so "in front" is simply the current state
        Input.WinNumberKeys.WithForegroundRights(item.Activate);
    }

    private const int WM_MOUSEACTIVATE = 0x0021;
    private static readonly IntPtr MA_NOACTIVATE = new(3);
    private bool _startWasOpen;

    // Noted at mouse-down, in case the click itself closes Start before Click fires.
    private void Start_Press(object sender, MouseButtonEventArgs e) => _startWasOpen = StartOpen();

    /// <summary>Opens Start, or closes it if it was already open, like the stock Start button.</summary>
    private void Start_Click(object sender, RoutedEventArgs e)
    {
        if (!_startWasOpen) ShellHelper.ShowStartMenu();
        else if (StartOpen()) ShellHelper.ShowStartMenu(); // still open: the same Win tap closes it
    }

    // As on Windows' own Start button: its menu of system tools (also Win+X).
    private void Start_RightClick(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        HidePreviews();
        Input.WinNumberKeys.PressWinX();
    }

    private void Clock_Click(object sender, RoutedEventArgs e) => ShellHelper.ShowNotificationCenter();

    private void TaskManager_Click(object sender, RoutedEventArgs e) => ShellHelper.StartTaskManager();

    private void Settings_Click(object sender, RoutedEventArgs e) => Settings.SettingsWindow.ShowSingle();

    private void Quit_Click(object sender, RoutedEventArgs e) => QuitRequested?.Invoke(this, EventArgs.Empty);

    private const int WM_HOTKEY = 0x0312, WM_POWERBROADCAST = 0x0218, WM_WINDOWPOSCHANGED = 0x0047;
    private const uint MOD_ALT = 0x1, MOD_CONTROL = 0x2, MOD_SHIFT = 0x4, MOD_NOREPEAT = 0x4000;
    private const uint VK_Q = 0x51;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll")]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
}
