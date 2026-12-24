using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;
using Microsoft.Win32;
using TaskBarOne.Saving;

namespace TaskBarOne.Settings;

public enum IconSizeOption { Small, Medium, Large }

public enum AlignmentOption { Left, Center, Right }

/// <summary>A full-width bar, or a floating macOS-style dock that keeps clear of the screen edges.</summary>
public enum LayoutOption { Bar, Dock }

/// <summary>Which screen edge the bar or dock sits on, on every monitor.</summary>
public enum PositionOption { Bottom, Top }

/// <summary>Where a widget sits: after the app icons, or before the tray.</summary>
public enum WidgetSide { Apps, Tray }

/// <summary>One widget's choices. The list of these is the order.</summary>
public sealed record WidgetEntry(string Id, bool Enabled = false, WidgetSide Side = WidgetSide.Tray);

/// <summary>What the bar is painted with. Frosted blurs whatever is behind it.</summary>
public enum BarStyleOption { Solid, Glass, Frosted }

/// <summary>The marker under an open app: a short pill that widens for the app in front, or a dot.</summary>
public enum IndicatorOption { Pill, Dot }

/// <summary>What the app in front lights up in: its own icon's colour, blue, or the Windows accent.</summary>
public enum HighlightOption { Blue, WindowsAccent, AppColour }

/// <summary>Dark, light, or whichever Windows' own taskbar is set to.</summary>
public enum ThemeOption { Dark, Light, Windows }

/// <summary>How the auto-hiding dock comes and goes.</summary>
public enum DockAnimationOption { Slide, Fade, Zoom, None }

/// <summary>Windows 11's "Show my taskbar apps on": every bar, or the bar where the window is open.</summary>
public enum AppsOnTaskbarsOption { AllTaskbars, WhereOpen }

/// <summary>
/// One monitor's choices, keyed by a name that follows the screen (MonitorMetrics.StableId). Auto-hide works in both layouts; sitting over
/// windows (no space kept clear, on top of maximised windows) is for the dock.
/// </summary>
public sealed record MonitorOptions(string Id, bool AutoHide, bool OverWindows);

/// <summary>How a folder stack orders its files: newest first (as a Downloads stack wants), or by name.</summary>
public enum StackSort { Newest, Name }

/// <summary>How a folder stack opens: a fan swinging out of its icon, or a grid with room for more files.</summary>
public enum StackView { Fan, Grid }

/// <summary>A folder pinned to the bar after the apps. Clicking it opens out the folder's files.</summary>
public sealed record FolderStack(string Path, StackSort Sort = StackSort.Newest, StackView View = StackView.Fan);

/// <summary>What an app's window does as it opens, on top of Windows' own fade.</summary>
public enum WindowOpening { Windows, Rise, Drop, Glide, Spring }

/// <summary>What a window does when it's switched to.</summary>
public enum WindowFocus { Windows, Settle, Pop }

/// <summary>User settings, saved to settings.json on every change and applied live.</summary>
public sealed class AppSettings : INotifyPropertyChanged
{
    private static readonly string FilePath = Path.Combine(Log.Folder, "settings.json");
    private string _path = FilePath;

    public const double MinBarSize = 0.75, MaxBarSize = 1.5;

    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunValue = "TaskBarOne";

    public static AppSettings Current { get; } = LoadFrom(FilePath);

    private LayoutOption _layout = LayoutOption.Bar;
    private PositionOption _position = PositionOption.Bottom;
    private List<WidgetEntry> _widgets = [];
    private string _pingHost = "1.1.1.1";
    private BarStyleOption _barStyle = BarStyleOption.Solid;
    private double _solidOpacity = 0.96, _glassOpacity = 0.64, _frostedOpacity = 0.64;
    private string _tintColor = "#1C1C1E", _lightTintColor = "#F3F3F5";
    private ThemeOption _theme = ThemeOption.Dark;
    private string _welcomedFor = "";
    private List<string> _ignoredPlayers = [];
    private List<MonitorOptions> _monitors = [];
    private double _barSize = 1, _dockMargin = 8, _dockRoundness = 14, _hideDelay = 1;
    private IndicatorOption _indicator = IndicatorOption.Pill;
    private HighlightOption _highlight = HighlightOption.AppColour;
    private bool _magnify;
    private double _magnifyAmount = 1.6;
    private bool _autoHide;
    private bool _keepClockVisible;
    private DockAnimationOption _dockAnimation = DockAnimationOption.Slide;
    private double _animationSpeed = 1;
    private IconSizeOption _iconSize = IconSizeOption.Medium;
    private AlignmentOption _alignment = AlignmentOption.Center;
    private bool _showSeconds;
    private bool _showDate = true;
    private bool _showOnAllDisplays = true;
    private AppsOnTaskbarsOption _appsOnTaskbars = AppsOnTaskbarsOption.AllTaskbars;
    private bool _matchPhysicalSize = true;
    private List<FolderStack> _stacks = [];
    private bool _autoUpdate = true;
    private WindowOpening _windowOpening = WindowOpening.Rise;
    private WindowFocus _windowFocus = WindowFocus.Settle;

    public LayoutOption Layout { get => _layout; set => Set(ref _layout, value); }
    public PositionOption Position { get => _position; set => Set(ref _position, value); }

    /// <summary>Folder stacks in order. Replaced as a whole, never changed in place, so the change is saved and noticed.</summary>
    public List<FolderStack> Stacks { get => _stacks; set => Set(ref _stacks, value); }

    /// <summary>Widgets in order. Replaced as a whole, never changed in place, so the change is saved and noticed.</summary>
    public List<WidgetEntry> Widgets { get => _widgets; set => Set(ref _widgets, value); }

    /// <summary>System monitor: the host it pings.</summary>
    public string PingHost { get => _pingHost; set => Set(ref _pingHost, value); }
    public BarStyleOption BarStyle { get => _barStyle; set => Set(ref _barStyle, value); }

    // Each style remembers its own opacity (0–1), so switching styles doesn't lose a tuned value.
    public double SolidOpacity { get => _solidOpacity; set => Set(ref _solidOpacity, value); }
    public double GlassOpacity { get => _glassOpacity; set => Set(ref _glassOpacity, value); }
    public double FrostedOpacity { get => _frostedOpacity; set => Set(ref _frostedOpacity, value); }

    /// <summary>Per-monitor choices. Replaced as a whole, never changed in place, so the change is saved and noticed.</summary>
    public List<MonitorOptions> Monitors { get => _monitors; set => Set(ref _monitors, value); }

    /// <summary>A monitor's choices; one never set follows the old all-monitors auto-hide switch.</summary>
    public MonitorOptions OptionsFor(string id) => _monitors.FirstOrDefault(m => m.Id == id) ?? new MonitorOptions(id, AutoHide, false);

    /// <summary>
    /// Choices saved by older versions go by Windows' display number. Each moves to the screen that has that number now.
    /// Nothing is announced, since nothing a listener would see has changed.
    /// </summary>
    public void AdoptMonitorIds(IEnumerable<(string DeviceName, string Id)> screens)
    {
        bool moved = false;
        foreach (var (deviceName, id) in screens)
        {
            if (deviceName == id || _monitors.FirstOrDefault(m => m.Id == deviceName) is not { } old) continue;
            _monitors = [.. _monitors.Where(m => m.Id != deviceName && m.Id != id), old with { Id = id }];
            moved = true;
        }
        if (moved) Save();
    }

    public void SetMonitorOptions(MonitorOptions options) => Monitors = [.. _monitors.Where(m => m.Id != options.Id), options];

    /// <summary>The taskbar's colour, "#RRGGBB", while it's dark and while it's light.</summary>
    public string TintColor { get => _tintColor; set => Set(ref _tintColor, value); }
    public string LightTintColor { get => _lightTintColor; set => Set(ref _lightTintColor, value); }
    public ThemeOption Theme { get => _theme; set => Set(ref _theme, value); }

    /// <summary>Whether the light colour is the one in use.</summary>
    [JsonIgnore]
    public bool UsesLight => Theme == ThemeOption.Light || Theme == ThemeOption.Windows && WindowsIsLight();

    /// <summary>The colour in use now.</summary>
    [JsonIgnore]
    public string CurrentTint
    {
        get => UsesLight ? LightTintColor : TintColor;
        set
        {
            if (UsesLight) LightTintColor = value;
            else TintColor = value;
        }
    }

    // Windows has two of these; this is the one for its taskbar and Start, not for apps.
    private static bool WindowsIsLight()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("SystemUsesLightTheme") is 1;
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>The version whose welcome window has been seen: empty before the first.</summary>
    public string WelcomedFor { get => _welcomedFor; set => Set(ref _welcomedFor, value); }

    /// <summary>Now playing: apps it takes no notice of. Replaced as a whole, never changed in place.</summary>
    public List<string> IgnoredPlayers { get => _ignoredPlayers; set => Set(ref _ignoredPlayers, value); }

    [JsonIgnore]
    public double CurrentStyleOpacity
    {
        get => BarStyle switch
        {
            BarStyleOption.Glass => GlassOpacity,
            BarStyleOption.Frosted => FrostedOpacity,
            _ => SolidOpacity,
        };
        set
        {
            if (BarStyle == BarStyleOption.Glass) GlassOpacity = value;
            else if (BarStyle == BarStyleOption.Frosted) FrostedOpacity = value;
            else SolidOpacity = value;
        }
    }

    /// <summary>Scales the whole bar or dock (1 is the stock 48 px), on top of matching sizes across monitors.</summary>
    public double BarSize { get => _barSize; set => Set(ref _barSize, value); }

    /// <summary>Dock: distance from the screen's edges, and corner radius, in design DIPs (scaled with the dock).</summary>
    public double DockMargin { get => _dockMargin; set => Set(ref _dockMargin, value); }
    public double DockRoundness { get => _dockRoundness; set => Set(ref _dockRoundness, value); }

    public IndicatorOption Indicator { get => _indicator; set => Set(ref _indicator, value); }
    public HighlightOption Highlight { get => _highlight; set => Set(ref _highlight, value); }

    /// <summary>Dock: icons near the cursor grow, macOS-style, up to this many times their size.</summary>
    public bool Magnify { get => _magnify; set => Set(ref _magnify, value); }
    public double MagnifyAmount { get => _magnifyAmount; set => Set(ref _magnifyAmount, value); }

    /// <summary>Seconds the auto-hiding bar or dock waits after the cursor leaves.</summary>
    public double HideDelay { get => _hideDelay; set => Set(ref _hideDelay, value); }

    /// <summary>Hide until the cursor reaches the bottom edge, covering windows instead of reserving space.</summary>
    public bool AutoHide { get => _autoHide; set => Set(ref _autoHide, value); }
    public DockAnimationOption DockAnimation { get => _dockAnimation; set => Set(ref _dockAnimation, value); }

    /// <summary>Auto-hide: a small clock pill stays in the corner while the rest is hidden.</summary>
    public bool KeepClockVisible { get => _keepClockVisible; set => Set(ref _keepClockVisible, value); }

    /// <summary>1 is normal; 2 is twice as fast.</summary>
    public double AnimationSpeed { get => _animationSpeed; set => Set(ref _animationSpeed, value); }

    public IconSizeOption IconSize { get => _iconSize; set => Set(ref _iconSize, value); }
    public AlignmentOption Alignment { get => _alignment; set => Set(ref _alignment, value); }
    public bool ShowSeconds { get => _showSeconds; set => Set(ref _showSeconds, value); }
    public bool ShowDate { get => _showDate; set => Set(ref _showDate, value); }
    public bool ShowOnAllDisplays { get => _showOnAllDisplays; set => Set(ref _showOnAllDisplays, value); }
    public AppsOnTaskbarsOption AppsOnTaskbars { get => _appsOnTaskbars; set => Set(ref _appsOnTaskbars, value); }

    /// <summary>Size every bar to the same physical height as the main display's, using each monitor's real size.</summary>
    public bool MatchPhysicalSize { get => _matchPhysicalSize; set => Set(ref _matchPhysicalSize, value); }

    /// <summary>Look for new versions and download them. Installing one always waits for a click.</summary>
    public bool AutoUpdate { get => _autoUpdate; set => Set(ref _autoUpdate, value); }

    /// <summary>How apps' windows arrive. "Windows" leaves them to Windows.</summary>
    public WindowOpening WindowOpening { get => _windowOpening; set => Set(ref _windowOpening, value); }
    public WindowFocus WindowFocus { get => _windowFocus; set => Set(ref _windowFocus, value); }

    /// <summary>Kept in Windows' Run key rather than the file, so it's always the truth.</summary>
    [JsonIgnore]
    public bool StartWithWindows
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue(RunValue) is string;
        }
        set
        {
            if (Edition.IsTest) return; // it's the everyday copy's setting
            try
            {
                using var key = Registry.CurrentUser.CreateSubKey(RunKey);
                if (value) key.SetValue(RunValue, $"\"{Environment.ProcessPath}\"");
                else key.DeleteValue(RunValue, throwOnMissingValue: false);
            }
            catch (Exception ex)
            {
                Log.Error("Couldn't change start-with-Windows", ex);
            }
            Raise();
        }
    }

    /// <summary>Icon edge in DIPs, and the width of the button around it.</summary>
    [JsonIgnore]
    public (double Icon, double Tile) IconMetrics => IconSize switch
    {
        IconSizeOption.Small => (20, 36),
        IconSizeOption.Large => (30, 46),
        _ => (24, 40),
    };

    public event PropertyChangedEventHandler? PropertyChanged;

    private void Set<T>(ref T field, T value, [CallerMemberName] string name = "")
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        if (_loading) return;
        Save();
        Raise(name);
    }

    /// <summary>
    /// Tells everyone still listening. A plain Invoke also calls listeners that were removed part-way through: a
    /// change that rebuilds the bars closed the old one, which then heard about the change anyway and started its
    /// clock again, so it was never let go.
    /// </summary>
    private void Raise([CallerMemberName] string name = "")
    {
        var args = new PropertyChangedEventArgs(name);
        foreach (var listener in PropertyChanged?.GetInvocationList() ?? [])
        {
            if (PropertyChanged?.GetInvocationList().Contains(listener) == true)
                ((PropertyChangedEventHandler)listener)(this, args);
        }
    }

    /// <summary>There were no settings yet: a new installation.</summary>
    [JsonIgnore]
    public bool IsFirstRun { get; private set; }

    // Deserializing goes through the setters; this keeps them from saving the file back mid-read.
    private static bool _loading;

    internal static AppSettings LoadFrom(string path)
    {
        bool isNew = !File.Exists(path);
        AppSettings? loaded;
        bool cleanUp;
        _loading = true;
        try
        {
            loaded = SavedFile.Read<AppSettings>(path, out cleanUp);
        }
        finally
        {
            _loading = false;
        }
        loaded ??= new AppSettings();
        loaded._path = path;
        cleanUp |= loaded.ClampToRanges();
        loaded.IsFirstRun = isNew;
        // Settings from before 1.0 name the old blue highlight because it was the default. Now each app lights up in its own.
        if (!isNew && loaded._welcomedFor.Length == 0 && loaded._highlight == HighlightOption.Blue)
        {
            loaded._highlight = HighlightOption.AppColour;
            cleanUp = true;
        }
        if (cleanUp) loaded.Save();
        return loaded;
    }

    /// <summary>
    /// Brings hand-edited values back into the ranges the settings window offers: a bar five times the size, or an
    /// invisible one, helps nobody. Returns whether anything changed.
    /// </summary>
    private bool ClampToRanges()
    {
        var before = (_barSize, _dockMargin, _dockRoundness, _magnifyAmount, _hideDelay, _animationSpeed,
                      _solidOpacity, _glassOpacity, _frostedOpacity);
        _barSize = Math.Clamp(_barSize, MinBarSize, MaxBarSize);
        _dockMargin = Math.Clamp(_dockMargin, 0, 24);
        _dockRoundness = Math.Clamp(_dockRoundness, 0, 24);
        _magnifyAmount = Math.Clamp(_magnifyAmount, 1.2, 2);
        _hideDelay = Math.Clamp(_hideDelay, 0.2, 3);
        _animationSpeed = Math.Clamp(_animationSpeed, 0.5, 2);
        _solidOpacity = Math.Clamp(_solidOpacity, 0.15, 1);
        _glassOpacity = Math.Clamp(_glassOpacity, 0.15, 1);
        _frostedOpacity = Math.Clamp(_frostedOpacity, 0.15, 1);
        return before != (_barSize, _dockMargin, _dockRoundness, _magnifyAmount, _hideDelay, _animationSpeed,
                          _solidOpacity, _glassOpacity, _frostedOpacity);
    }

    private void Save() => SavedFile.Write(_path, this);
}
