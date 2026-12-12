using System.ComponentModel;
using System.Windows.Media;
using ManagedShell.WindowsTasks;
using TBPFLAG = ManagedShell.Interop.NativeMethods.TBPFLAG;
using WindowState = ManagedShell.WindowsTasks.ApplicationWindow.WindowState;

namespace TaskBarOne.Tasks;

/// <summary>
/// A <see cref="TaskGroup"/> as one bar sees it. When a bar shows only its own monitor's apps,
/// indicators, tooltips and clicks consider just the windows on that monitor.
/// </summary>
public sealed class BarItem : INotifyPropertyChanged
{
    private readonly Func<ApplicationWindow, bool> _isOnThisBar;
    private ApplicationWindow? _activeAtPress;

    public BarItem(TaskGroup group, Func<ApplicationWindow, bool> isOnThisBar)
    {
        Group = group;
        _isOnThisBar = isOnThisBar;
        group.PropertyChanged += OnGroupChanged;
    }

    public TaskGroup Group { get; }

    /// <summary>This bar's windows of the app.</summary>
    public List<ApplicationWindow> Windows => Group.Windows.Where(_isOnThisBar).ToList();

    public ImageSource? Icon => Group.Icon;
    public string AppName => Group.AppName;
    public bool IsPinned => Group.IsPinned;
    public bool IsRunning => Windows.Count > 0;
    public bool HasManyWindows => Windows.Count > 1;
    public bool IsActive => Windows.Any(w => w.State == WindowState.Active);
    public bool IsFlashing => Windows.Any(w => w.State == WindowState.Flashing);

    // ---- Progress and badge, set by apps through ITaskbarList3 (downloads, copies, unread counts…) ----

    private ApplicationWindow? ProgressWindow =>
        Windows.FirstOrDefault(w => w.ProgressState != TBPFLAG.TBPF_NOPROGRESS);

    public bool HasProgress => ProgressWindow is not null;

    public bool IsProgressIndeterminate => ProgressWindow?.ProgressState == TBPFLAG.TBPF_INDETERMINATE;

    /// <summary>0–1. ManagedShell normalises apps' progress to 0–65535.</summary>
    public double ProgressFraction => ProgressWindow is { } w && w.ProgressState != TBPFLAG.TBPF_INDETERMINATE
        ? Math.Clamp(w.ProgressValue / 65535.0, 0, 1)
        : 1;

    public string ProgressKind => ProgressWindow?.ProgressState switch
    {
        TBPFLAG.TBPF_ERROR => "Error",
        TBPFLAG.TBPF_PAUSED => "Paused",
        _ => "Normal",
    };

    public ImageSource? OverlayIcon => Windows.Select(w => w.OverlayIcon).FirstOrDefault(i => i is not null);

    private bool _isLeaving;

    /// <summary>Set while the icon animates away; the bar drops it shortly after.</summary>
    public bool IsLeaving
    {
        get => _isLeaving;
        set
        {
            if (_isLeaving == value) return;
            _isLeaving = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsLeaving)));
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public void Detach() => Group.PropertyChanged -= OnGroupChanged;

    /// <summary>Re-evaluate after the bar's filter changed (e.g. a window moved monitor).</summary>
    public void Refresh() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));

    /// <summary>
    /// Call on mouse-down. Pressing the bar can take focus from the app before the click lands,
    /// so "is this app in front?" has to be answered at press time.
    /// </summary>
    public void NotePress() => _activeAtPress = Windows.FirstOrDefault(w => w.State == WindowState.Active);

    /// <summary>
    /// Left click. Not running here: launch it. One window: focus it, or minimize it if it's already in front.
    /// Several: bring back the one used last, or step to the next one if the app is already in front.
    /// </summary>
    public void Activate()
    {
        var active = _activeAtPress;
        _activeAtPress = null;

        var windows = Windows;
        if (windows.Count == 0)
        {
            Group.LaunchNew();
            return;
        }

        if (active is not null && !windows.Contains(active)) active = null;

        if (active is null)
            windows.OrderByDescending(Group.LastActivated).First().BringToFront();
        else if (windows.Count == 1)
            active.Minimize();
        else
            windows[(windows.IndexOf(active) + 1) % windows.Count].BringToFront();
    }

    public void CloseAll()
    {
        foreach (var w in Windows) w.Close();
    }

    private void OnGroupChanged(object? sender, PropertyChangedEventArgs e) => Refresh();
}
