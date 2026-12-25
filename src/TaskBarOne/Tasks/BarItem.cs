using System.ComponentModel;
using System.Windows.Media;
using System.Windows.Threading;
using ManagedShell.WindowsTasks;
using TaskBarOne.Settings;
using TaskBarOne.Theme;
using TBPFLAG = ManagedShell.Interop.NativeMethods.TBPFLAG;
using WindowState = ManagedShell.WindowsTasks.ApplicationWindow.WindowState;
using TaskBarOne.WindowMotion;

namespace TaskBarOne.Tasks;

/// <summary>
/// A <see cref="TaskGroup"/> as one bar sees it. When a bar shows only its own monitor's apps,
/// indicators, tooltips and clicks consider just the windows on that monitor.
/// It can also stand for an app group (several apps behind one icon, with a BarItem for each inside), or for a divider or
/// spacer, which is a pin that isn't an app.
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

    /// <summary>An app group.</summary>
    public BarItem(string folder, Func<string> name)
    {
        FolderId = folder;
        _folderName = name;
        _isOnThisBar = _ => true;
        Group = null!; // until it has members, which is at once
    }

    /// <summary>The app; for an app group, its first.</summary>
    public TaskGroup Group { get; private set; }

    /// <summary>All the apps behind this icon.</summary>
    public IReadOnlyList<TaskGroup> Groups => IsFolder ? Members.Select(m => m.Group).ToList() : [Group];

    /// <summary>This bar's windows of the app.</summary>
    public List<ApplicationWindow> Windows => IsFolder ? Members.SelectMany(m => m.Windows).ToList() : Group.Windows.Where(_isOnThisBar).ToList();

    public ImageSource? Icon => IsFolder ? FolderIcon() : Group.Icon;
    public string AppName => IsFolder ? FolderName : Group.AppName;
    public bool IsPinned => Group.IsPinned;
    public bool IsRunning => Windows.Count > 0;
    public bool HasManyWindows => !IsFolder && Windows.Count > 1;

    // ---- App groups, dividers and spacers ----

    private readonly Func<string>? _folderName;
    private (ImageSource?[] From, bool Light, int Size, ImageSource Icon)? _folderIcon;

    public string FolderId { get; } = "";
    public bool IsFolder => FolderId.Length > 0;
    public IReadOnlyList<BarItem> Members { get; private set; } = [];

    // Without a name of its own, a group goes by what's in it.
    private string FolderName => _folderName!() is { Length: > 0 } name ? name : string.Join(", ", Members.Select(m => m.AppName));

    public void SetMembers(List<BarItem> members)
    {
        if (members.SequenceEqual(Members)) return;
        foreach (var member in Members) member.PropertyChanged -= OnMemberChanged;
        Members = members;
        foreach (var member in Members) member.PropertyChanged += OnMemberChanged;
        if (members.Count > 0) Group = members[0].Group;
        Refresh();
    }

    private void OnMemberChanged(object? sender, PropertyChangedEventArgs e) => Refresh();

    // Asked for with every change to any of its apps, so it's only drawn again when a picture in it changed.
    private ImageSource? FolderIcon()
    {
        var from = Members.Take(4).Select(m => m.Icon).ToArray();
        int size = IconSizes.Current[0];
        if (_folderIcon is { } known && known.Light == ThemeResources.IsLight && known.Size == size && known.From.SequenceEqual(from)) return known.Icon;
        var icon = Tasks.FolderIcon.Draw(from, size);
        _folderIcon = (from, ThemeResources.IsLight, size, icon);
        return icon;
    }

    public bool IsDivider => !IsFolder && Group.Pin?.Kind == Pins.PinKind.Divider;
    public bool IsSpacer => !IsFolder && Group.Pin?.Kind == Pins.PinKind.Spacer;

    /// <summary>A divider or spacer: nothing to open, point at or count.</summary>
    public bool IsGap => IsDivider || IsSpacer;

    private bool _isDropTarget;

    /// <summary>An icon is being held over this one, to be put behind it.</summary>
    public bool IsDropTarget
    {
        get => _isDropTarget;
        set
        {
            if (_isDropTarget == value) return;
            _isDropTarget = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsDropTarget)));
        }
    }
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

    // ---- The app's colour ----

    private (ImageSource? Icon, bool Light, Brush Marker, Brush Tile)? _colours;

    /// <summary>The marker under the app in front, in the app's own colour or the chosen highlight.</summary>
    public Brush MarkerBrush => Colours.Marker;

    /// <summary>The tile the app in front stands on: the same colour, faint, a little stronger at the top.</summary>
    public Brush TileBrush => Colours.Tile;

    private (ImageSource? Icon, bool Light, Brush Marker, Brush Tile) Colours
    {
        get
        {
            // A group's own picture is a mix; the app in use in it says more.
            var icon = IsFolder ? (Members.FirstOrDefault(m => m.IsActive) ?? Members.FirstOrDefault(m => m.IsRunning))?.Icon : Icon;
            if (_colours is { } known && known.Icon == icon && known.Light == ThemeResources.IsLight) return known;

            var accent = ((SolidColorBrush)System.Windows.Application.Current.Resources["Accent"]).Color;
            bool own = AppSettings.Current.Highlight == HighlightOption.AppColour && !System.Windows.SystemParameters.HighContrast;
            // An app with a grey icon lights up in plain white, or black on a light bar.
            var colour = !own ? ThemeResources.FromColor(accent)
                : ThemeResources.ColourOf(icon) is { } found ? AppColour.For(found, ThemeResources.IsLight)
                : ThemeResources.IsLight ? new Rgb(60, 60, 66) : new Rgb(225, 225, 230);
            var tile = new LinearGradientBrush(ThemeResources.ToColor(colour, 0x4C), ThemeResources.ToColor(colour, 0x26), 90);
            tile.Freeze();
            var made = (icon, ThemeResources.IsLight, (Brush)ThemeResources.Brush(ThemeResources.ToColor(colour)), (Brush)tile);
            _colours = made;
            return made;
        }
    }

    // ---- Starting, and running out of room ----

    private bool _isLaunching, _isTucked;
    private DispatcherTimer? _launchGivesUp;

    /// <summary>Started from here, and its window hasn't appeared yet.</summary>
    public bool IsLaunching => _isLaunching || IsFolder && Members.Any(m => m.IsLaunching);

    /// <summary>The bar has no room for it; it's in the overflow pop-up.</summary>
    public bool IsTucked
    {
        get => _isTucked;
        set
        {
            if (_isTucked == value) return;
            _isTucked = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsTucked)));
        }
    }

    private void NoteLaunch()
    {
        _launchGivesUp ??= new DispatcherTimer(TimeSpan.FromSeconds(10), DispatcherPriority.Background, (_, _) => EndLaunch(), Dispatcher.CurrentDispatcher);
        _launchGivesUp.Stop();
        _launchGivesUp.Start();
        _isLaunching = true;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsLaunching)));
    }

    private void EndLaunch()
    {
        _launchGivesUp?.Stop();
        if (!_isLaunching) return;
        _isLaunching = false;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsLaunching)));
    }

    /// <summary>Opens a new window of the app, showing that it's on its way if it's the first.</summary>
    public void Launch()
    {
        if (IsFolder || IsGap) return;
        if (!IsRunning) NoteLaunch();
        Group.LaunchNew();
    }

    /// <summary>Goes to the app's next or previous window; from another app, to the one used last.</summary>
    public void Step(int by)
    {
        var windows = Windows;
        if (windows.Count == 0 || IsFolder) return;
        int at = windows.FindIndex(w => w.State == WindowState.Active);
        if (at < 0) WindowSwitch.To(windows.OrderByDescending(Group.LastActivated).First());
        else if (windows.Count > 1) WindowSwitch.To(windows[(at + by + windows.Count) % windows.Count]);
    }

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

    /// <summary>What a screen reader calls it.</summary>
    public override string ToString() => AppName;

    public event PropertyChangedEventHandler? PropertyChanged;

    public void Detach()
    {
        if (!IsFolder) Group.PropertyChanged -= OnGroupChanged;
        foreach (var member in Members) member.PropertyChanged -= OnMemberChanged;
        _launchGivesUp?.Stop();
    }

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
        if (IsFolder || IsGap) return; // the bar opens a group
        var active = _activeAtPress;
        _activeAtPress = null;

        var windows = Windows;
        if (windows.Count == 0)
        {
            Launch();
            return;
        }

        if (active is not null && !windows.Contains(active)) active = null;

        if (active is null)
            WindowSwitch.To(windows.OrderByDescending(Group.LastActivated).First());
        else if (windows.Count == 1)
            active.Minimize();
        else
            WindowSwitch.To(windows[(windows.IndexOf(active) + 1) % windows.Count]);
    }

    public void CloseAll()
    {
        foreach (var w in Windows) w.Close();
    }

    private void OnGroupChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_isLaunching && IsRunning) EndLaunch();
        Refresh();
    }
}
