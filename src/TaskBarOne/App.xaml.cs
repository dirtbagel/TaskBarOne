using System.ComponentModel;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using ManagedShell;
using ManagedShell.AppBar;
using ManagedShell.Common.Enums;
using Microsoft.Win32;
using TaskBarOne.Display;
using TaskBarOne.Input;
using TaskBarOne.Pins;
using TaskBarOne.Settings;
using TaskBarOne.Shell;
using TaskBarOne.Status;
using TaskBarOne.Tray;
using TaskBarOne.Tasks;

namespace TaskBarOne;

public partial class App : Application
{
    private const string ShowSettingsEvent = @"Local\TaskBarOne.ShowSettings";
    private const int ASFW_ANY = -1;

    private Mutex? _singleInstance;
    private EventWaitHandle? _showSettings;
    private RegisteredWaitHandle? _showSettingsWait;
    private bool _started;
    private readonly Queue<DateTime> _recentErrors = new();
    private global::Windows.UI.ViewManagement.UISettings? _uiSettings; // kept alive for its change event
    private Color _accent;
    private ShellManager? _shell;
    private ShellPolling? _polling;
    private PinStore? _pins;
    private TaskGroups? _taskGroups;
    private StatusServices? _status;
    private Notices.TrayNotices? _notices;
    private readonly List<TaskbarWindow> _bars = new();
    private readonly DispatcherTimer _rebuildDelay = new() { Interval = TimeSpan.FromSeconds(1) };
    // And once more: after sleep, monitors can take seconds to come back, one at a time, and the last one without a word.
    private readonly DispatcherTimer _recheckDelay = new() { Interval = TimeSpan.FromSeconds(5) };
    // Re-fetching icons is slow, so a size being dragged waits until it settles.
    private readonly DispatcherTimer _iconDelay = new() { Interval = TimeSpan.FromMilliseconds(400) };
    private string _screenSignature = "";
    private bool _shuttingDown;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _singleInstance = new Mutex(true, @"Local\TaskBarOne.SingleInstance", out bool isFirst);
        if (!isFirst)
        {
            // Started again while running (Start menu, desktop icon): the running copy opens its settings, which
            // beats seemingly doing nothing. This copy was started by the user, so it may hand over the foreground.
            try
            {
                if (EventWaitHandle.TryOpenExisting(ShowSettingsEvent, out var signal))
                {
                    using (signal)
                    {
                        AllowSetForegroundWindow(ASFW_ANY);
                        signal.Set();
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Error("Couldn't ask the running TaskBarOne to open its settings", ex);
            }
            Shutdown();
            return;
        }
        _showSettings = new EventWaitHandle(false, EventResetMode.AutoReset, ShowSettingsEvent);
        _showSettingsWait = ThreadPool.RegisterWaitForSingleObject(_showSettings,
            (_, _) => Dispatcher.BeginInvoke(() => { if (!_shuttingDown) SettingsWindow.ShowSingle(); }),
            null, Timeout.Infinite, executeOnlyOnce: false);

        // A taskbar's surfaces are tiny, so the CPU draws them as fast as the GPU would, without loading the
        // graphics driver into this process (that alone is ~150 MB of working set on NVIDIA). Live window
        // previews are composited by DWM, so they're unaffected.
        System.Windows.Media.RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
        Theme.Frames.Init();
        // Every button's highlight fades, and should do so on the screen's beat.
        foreach (var moved in new[] { System.Windows.Input.Mouse.MouseEnterEvent, System.Windows.Input.Mouse.MouseLeaveEvent })
            EventManager.RegisterClassHandler(typeof(System.Windows.Controls.Primitives.ButtonBase), moved,
                new System.Windows.Input.MouseEventHandler((_, _) => { if (Theme.Motion.Enabled) Theme.Frames.Keep(240); }));

        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnFatalException;
        SessionEnding += (_, _) => Quit();

        var config = ShellManager.DefaultShellConfig;
        config.EnableTrayService = true;
        config.AutoStartTrayService = true;
        config.MultiMonAwareTasksService = true; // keeps each window's monitor up to date
        config.TaskIconSize = IconSize.Large;
        _shell = new ShellManager(config);
        TrayRepeatFilter.Install(_shell);

        // Hand the watchdog the stock taskbar's state before we change it.
        Program.StartWatchdog((int)_shell.ExplorerHelper.GetTaskbarState());

        _pins = new PinStore();
        _taskGroups = new TaskGroups(_shell.Tasks.GroupedWindows, _pins);

        _status = new StatusServices(
            _shell.NotificationArea is { } area ? new TrayIcons(area) : null,
            new VolumeStatus(), new NetworkStatus(), new BatteryStatus());

        if (_shell.NotificationArea is { } tray)
            _notices = new Notices.TrayNotices(tray, () => _bars.FirstOrDefault()?.Handle ?? IntPtr.Zero);

        BuildBars();
        _taskGroups.ButtonRect = window => _bars.Select(b => b.ButtonRect(window)).FirstOrDefault(r => r is not null);
        _shell.ExplorerHelper.HideExplorerTaskbar = true;
        _polling = new ShellPolling(_shell);

        // Monitors plugged in or removed, resolution or scaling changed: rebuild once things settle.
        _rebuildDelay.Tick += (_, _) =>
        {
            _rebuildDelay.Stop();
            CheckBars();
        };
        _recheckDelay.Tick += (_, _) =>
        {
            _recheckDelay.Stop();
            CheckBars();
        };
        _iconDelay.Tick += (_, _) =>
        {
            _iconDelay.Stop();
            UpdateIconPixels();
        };
        SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
        SystemEvents.PowerModeChanged += OnPowerModeChanged;
        SystemEvents.SessionSwitch += OnSessionSwitch;
        AppSettings.Current.PropertyChanged += OnSettingChanged;

        if (Environment.GetEnvironmentVariable("TASKBARONE_DEBUG_MEMORY") == "1")
        {
            var probe = new DispatcherTimer { Interval = TimeSpan.FromSeconds(10) };
            probe.Tick += (_, _) =>
            {
                probe.Stop();
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
                var info = GC.GetGCMemoryInfo();
                Log.Error($"[memory] managed heap {GC.GetTotalMemory(false) / 1048576.0:F1} MB, " +
                          $"committed {info.TotalCommittedBytes / 1048576.0:F1} MB, " +
                          $"private {Environment.WorkingSet / 1048576.0:F1} MB working set");
            };
            probe.Start();
        }

        // What starting up left behind goes while nothing moves yet; see Frames.Tidy.
        var tidy = new DispatcherTimer(DispatcherPriority.ApplicationIdle) { Interval = TimeSpan.FromSeconds(5) };
        tidy.Tick += (_, _) =>
        {
            tidy.Stop();
            GC.Collect();
        };
        tidy.Start();

        ListenForKeys();

        // The highlight can follow the Windows accent colour, which can change while we run.
        try
        {
            _uiSettings = new global::Windows.UI.ViewManagement.UISettings();
            _uiSettings.ColorValuesChanged += (_, _) => Dispatcher.BeginInvoke(() =>
            {
                if (_shuttingDown) return;
                bool accent = AppSettings.Current.Highlight == HighlightOption.WindowsAccent && ReadAccent() != _accent;
                bool lightOrDark = AppSettings.Current.Theme == ThemeOption.Windows && AppSettings.Current.UsesLight != Theme.ThemeResources.IsLight;
                if (accent || lightOrDark) BuildBars();
            });
        }
        catch (Exception ex)
        {
            Log.Error("Couldn't follow Windows colour changes", ex);
        }
        InitUpdates();
        _started = true;
        WelcomeWindow.ShowOnce();
    }

    private WinNumberKeys? _winKeys;

    // Win+number follows the main bar's order, which is how Windows numbers them.
    private void ListenForKeys()
    {
        _winKeys?.Dispose();
        _winKeys = new WinNumberKeys((index, shift) => _bars.FirstOrDefault()?.ActivateByIndex(index, shift),
                                     () => _bars.ForEach(b => b.OnStartKey()));
    }

    private void OnDisplaySettingsChanged(object? sender, EventArgs e) => Dispatcher.BeginInvoke(CheckSoon);

    private void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Resume) Dispatcher.BeginInvoke(ComeBack);
    }

    // Newer PCs sleep without calling it that, but they do lock.
    private void OnSessionSwitch(object sender, SessionSwitchEventArgs e)
    {
        if (e.Reason is SessionSwitchReason.SessionUnlock or SessionSwitchReason.ConsoleConnect or SessionSwitchReason.RemoteConnect)
            Dispatcher.BeginInvoke(ComeBack);
    }

    /// <summary>Awake again, or unlocked: whatever may have been lost meanwhile is picked up again.</summary>
    private void ComeBack()
    {
        if (_shuttingDown) return;
        // Windows drops a keyboard hook that was too slow to answer while the PC was falling asleep, and locking with
        // Win+L leaves the Win key held as far as the old one knows.
        ListenForKeys();
        _status?.Volume.Rebind();
        _status?.Network.Refresh();
        _status?.Battery.Refresh();
        CheckSoon();
    }

    private void CheckSoon()
    {
        if (_shuttingDown) return;
        foreach (var timer in new[] { _rebuildDelay, _recheckDelay })
        {
            timer.Stop();
            timer.Start();
        }
    }

    // New bars if the monitors changed or one has strayed; otherwise only back on top.
    private void CheckBars()
    {
        if (ScreenSignature() != _screenSignature || _bars.Any(b => !b.IsInPlace)) BuildBars();
        else _bars.ForEach(b => b.Recheck());
    }

    private void OnSettingChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(AppSettings.ShowOnAllDisplays):
            case nameof(AppSettings.MatchPhysicalSize):
            case nameof(AppSettings.Layout):
            case nameof(AppSettings.Position):
            case nameof(AppSettings.AutoHide):
            case nameof(AppSettings.Monitors):
            case nameof(AppSettings.Magnify):
            case nameof(AppSettings.Indicator):
            case nameof(AppSettings.Highlight):
                BuildBars();
                break;
            case nameof(AppSettings.Theme):
            case nameof(AppSettings.TintColor):
            case nameof(AppSettings.LightTintColor):
                // Menus and settings follow at once. The bars' text and icons only need redoing when light turns to dark.
                bool wasLight = Theme.ThemeResources.IsLight;
                ApplyThemeResources();
                if (Theme.ThemeResources.IsLight != wasLight) BuildBars();
                break;
            case nameof(AppSettings.IconSize):
                ApplyThemeResources(); // the bar's marker spacing follows the icon size
                UpdateIconPixels();
                break;
            case nameof(AppSettings.BarSize):
                _iconDelay.Stop();
                _iconDelay.Start();
                break;
        }
    }

    /// <summary>One bar per monitor (or just the main one), each sized to match the others physically.</summary>
    private void BuildBars()
    {
        if (_shell is null || _taskGroups is null || _status is null) return;

        CloseBars();
        ApplyThemeResources();

        var screens = AppBarScreen.FromAllScreens();
        AppSettings.Current.AdoptMonitorIds(screens.Select(s => (s.DeviceName, MonitorMetrics.StableId(s.DeviceName))));
        if (!AppSettings.Current.ShowOnAllDisplays) screens = screens.Where(s => s.Primary).ToList();
        if (screens.Count == 0) screens = [AppBarScreen.FromPrimaryScreen()];

        _barScales = MonitorMetrics.ContentScales(screens, AppSettings.Current.MatchPhysicalSize);
        _taskGroups.MonitorsWithBars.Clear();

        foreach (var screen in screens.OrderByDescending(s => s.Primary))
        {
            var bar = new TaskbarWindow(_shell, _taskGroups, _status, screen, screen.Primary, _barScales[screen]);
            bar.QuitRequested += (_, _) => Quit();
            bar.Show();
            _bars.Add(bar);
            _taskGroups.MonitorsWithBars.Add(screen.HMonitor);
        }

        _screenSignature = ScreenSignature();
        UpdateIconPixels();
    }

    /// <summary>
    /// Resources the bars read once as they're built (so changing these settings rebuilds the bars):
    /// the highlight colour and the open-app marker's shape.
    /// </summary>
    private void ApplyThemeResources()
    {
        var s = AppSettings.Current;
        var res = Resources;

        _accent = ReadAccent();
        Theme.ThemeResources.Apply(res, s, _accent);

        // Things that move take no time at all when Windows' animation effects are off.
        res["MoveTime"] = Theme.Motion.Enabled ? Theme.Motion.Ms(200) : new Duration(TimeSpan.Zero);
        res["HoverTileVisibility"] = s.Magnify ? Visibility.Collapsed : Visibility.Visible;

        bool dot = s.Indicator == IndicatorOption.Dot;
        res["IndicatorWidth"] = dot ? 4.0 : 6.0;
        res["IndicatorHeight"] = dot ? 4.0 : 3.0;
        res["IndicatorRadius"] = new CornerRadius(dot ? 2 : 1.5);
        res["IndicatorActiveWidth"] = dot ? 4.0 : 16.0;

        // Markers and progress sit on the screen edge; magnified icons grow away from it.
        bool top = s.Position == PositionOption.Top;
        res["MarkerAlignment"] = top ? VerticalAlignment.Top : VerticalAlignment.Bottom;
        // The bar keeps its height, so its markers move out toward the edge instead, as far as the dock grows by half
        // (TaskbarWindow.DockExtra), to clear the icons by the same amount.
        double drop = s.Layout == LayoutOption.Dock ? 0 : s.IconSize switch
        {
            IconSizeOption.Small => 2,
            IconSizeOption.Large => 4,
            _ => 3,
        };
        double edge = 1 - drop;
        res["MarkerMargin"] = new Thickness(0, top ? edge : 0, 0, top ? 0 : edge);
        res["ProgressMargin"] = new Thickness(7, top ? edge : 0, 7, top ? 0 : edge);
        res["IconOrigin"] = new Point(0.5, top ? 0 : 1);
    }

    // The light variant reads well on a dark bar and the dark one on a light bar, as on Windows' own taskbar.
    private Color ReadAccent()
    {
        try
        {
            var c = (_uiSettings ?? new global::Windows.UI.ViewManagement.UISettings())
                .GetColorValue(AppSettings.Current.UsesLight ? global::Windows.UI.ViewManagement.UIColorType.AccentDark1
                    : global::Windows.UI.ViewManagement.UIColorType.AccentLight2);
            return Color.FromRgb(c.R, c.G, c.B);
        }
        catch (Exception ex)
        {
            Log.Error("Couldn't read the Windows accent colour", ex);
            return Color.FromRgb(0x4C, 0xC2, 0xFF);
        }
    }

    private Dictionary<AppBarScreen, double> _barScales = new();

    private void CloseBars()
    {
        foreach (var bar in _bars)
        {
            bar.AllowClose = true;
            bar.Close();
        }
        _bars.Clear();
    }

    /// <summary>
    /// Icons are fetched at exactly the sizes the bars draw them, in device pixels,
    /// so apps can supply their own small artwork and nothing is blurry.
    /// </summary>
    private void UpdateIconPixels()
    {
        if (_shell is null || _taskGroups is null) return;

        IconSizes.Set(_barScales.Select(kv => PixelGrid.Icon(AppSettings.Current.IconMetrics.Icon,
            kv.Value * AppSettings.Current.BarSize * MonitorMetrics.DpiScale(kv.Key.HMonitor))));
        _shell.TasksService.TaskIconSize = IconSizes.Current[0] > 32 ? IconSize.ExtraLarge : IconSize.Large;
        _taskGroups.RefreshIcons();
    }

    // Monitor layout and scaling; display-change events also fire for things that don't affect the bars. The handle too:
    // a monitor that was off for a moment comes back the same but for that, and the bars go by it.
    private static string ScreenSignature() => string.Join("|", AppBarScreen.FromAllScreens()
        .Select(s => $"{MonitorMetrics.StableId(s.DeviceName)}:{s.Bounds}:{s.Primary}:{MonitorMetrics.DpiScale(s.HMonitor)}:{s.HMonitor}"));

    /// <summary>Closes, does something while nothing is running (such as replacing the settings), and starts again.</summary>
    internal void RestartWith(Action meanwhile)
    {
        _beforeExit = meanwhile;
        Quit(Program.StartAgain);
    }

    private Action? _beforeExit;

    /// <summary>Closes the bars and gives Windows its taskbar back.</summary>
    public void Quit(int exitCode = 0)
    {
        if (_shuttingDown) return;
        _shuttingDown = true;

        try
        {
            SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
            AppSettings.Current.PropertyChanged -= OnSettingChanged;
            SystemEvents.PowerModeChanged -= OnPowerModeChanged;
            SystemEvents.SessionSwitch -= OnSessionSwitch;
            _rebuildDelay.Stop();
            _recheckDelay.Stop();
            _iconDelay.Stop();
            _updateTimer.Stop();
            _showSettingsWait?.Unregister(null);
            _winKeys?.Dispose();
            _polling?.Dispose();

            if (_shell is not null)
            {
                _shell.AppBarManager.SignalGracefulShutdown();
                _shell.ExplorerHelper.HideExplorerTaskbar = false;
            }

            _notices?.Dispose();
            CloseBars();

            _status?.Dispose();
            _pins?.Stop();
            _taskGroups?.Dispose();
            _shell?.Dispose();
        }
        catch (Exception ex)
        {
            Log.Error("Error while shutting down", ex);
        }

        _beforeExit?.Invoke();
        _singleInstance?.ReleaseMutex();
        Shutdown(exitCode);
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Log.Error("Unhandled UI exception", e.Exception);
        e.Handled = true;

        // One slip (say, a menu action on a window that just closed) shouldn't take the taskbar away. A failed start,
        // or errors that keep coming, mean the bar is broken: then Windows gets its taskbar back.
        var now = DateTime.Now;
        _recentErrors.Enqueue(now);
        while (_recentErrors.Peek() < now - TimeSpan.FromMinutes(1)) _recentErrors.Dequeue();
        if (!_started || _recentErrors.Count >= 3) Quit();
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool AllowSetForegroundWindow(int processId);

    private void OnFatalException(object sender, UnhandledExceptionEventArgs e)
    {
        Log.Error("Fatal exception", e.ExceptionObject as Exception);
        try { if (_shell is not null) _shell.ExplorerHelper.HideExplorerTaskbar = false; } catch { }
    }
}
