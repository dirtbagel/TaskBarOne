using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using ManagedShell.WindowsTasks;
using TaskBarOne.Pins;

namespace TaskBarOne.Tasks;

/// <summary>
/// The bar's icons: pinned apps in pin order, then unpinned open apps in the order they opened.
/// Each open window joins its pinned app if it has one, otherwise a group for its app.
/// </summary>
public sealed class TaskGroups : IDisposable
{
    private readonly ICollectionView _windows;
    private readonly PinStore _pins;
    private readonly Dictionary<ApplicationWindow, TaskGroup> _groupOf = new();

    /// <summary>Set TASKBARONE_DEBUG_WINDOWS=1 to log what's known about each window as it appears.</summary>
    private static readonly bool DebugWindows = Environment.GetEnvironmentVariable("TASKBARONE_DEBUG_WINDOWS") == "1";

    public TaskGroups(ICollectionView windows, PinStore pins)
    {
        _windows = windows;
        _pins = pins;

        SyncPins();
        SyncWindows();

        ((INotifyCollectionChanged)_windows).CollectionChanged += OnWindowsChanged;
        _pins.Changed += OnPinsChanged;
    }

    public ObservableCollection<TaskGroup> Groups { get; } = new();

    /// <summary>Monitors that currently have a bar; windows elsewhere are shown on the main bar.</summary>
    public HashSet<IntPtr> MonitorsWithBars { get; } = new();

    /// <summary>
    /// Where a window's icon is on screen, in device pixels. Windows asks when a window is minimised or comes back, and has
    /// it fly to and from there; without an answer it goes to a corner.
    /// </summary>
    public Func<ApplicationWindow, System.Windows.Rect?>? ButtonRect { get; set; }

    public void RefreshIcons()
    {
        foreach (var group in Groups) group.RefreshIcon();
    }

    public void Pin(TaskGroup group)
    {
        if (group.IsPinned || group.Windows.FirstOrDefault() is not { } window) return;

        var pin = PinnedApp.FromWindow(window, group.AppName);
        _pins.Add(pin);
        group.Pin = pin;
        SaveOrder();
    }

    public void Unpin(TaskGroup group)
    {
        if (group.Pin is not { } pin) return;

        _pins.Remove(pin);
        group.Pin = null;
        if (!group.IsRunning) Groups.Remove(group);
        FoldersDone(); // its app group may be down to one
    }

    /// <summary>Moves an icon, or all the apps behind one, before another (drag to reorder); to the end without one.</summary>
    public void Move(IReadOnlyList<TaskGroup> moved, TaskGroup? before) => Arrange(BarOrder.Moved(Groups, moved, before));

    private void Arrange(List<TaskGroup> order)
    {
        for (int i = 0; i < order.Count; i++)
        {
            int now = Groups.IndexOf(order[i]);
            if (now >= 0 && now != i) Groups.Move(now, i);
        }
    }

    // ---- App groups: several apps behind one icon ----

    /// <summary>App groups were made, renamed or taken apart.</summary>
    public event EventHandler? FoldersChanged;

    public PinFolder? FolderOf(TaskGroup app) => app.Pin is { } pin ? _pins.FolderOf(pin) : null;

    /// <summary>Puts an app behind the same icon as another, making a group of the two if that one isn't in one. Both end up pinned.</summary>
    public void PutTogether(TaskGroup app, TaskGroup with)
    {
        if (app == with || app.Pin?.IsGap == true || with.Pin?.IsGap == true) return;
        Pin(app);
        Pin(with);
        if (app.Pin is not { } pin || with.Pin is not { } other) return; // its window closed just now

        string id = other.Folder.Length > 0 ? other.Folder : Guid.NewGuid().ToString("N");
        var last = Groups.Last(g => g == with || g.Pin?.Folder == id);
        Move([app], Groups.SkipWhile(g => g != last).Skip(1).FirstOrDefault(g => g != app));
        _pins.SetFolder([other, pin], id);
        FoldersDone();
    }

    /// <summary>Takes one app out of its group, to just after it.</summary>
    public void TakeOut(TaskGroup app)
    {
        if (app.Pin is not { Folder.Length: > 0 } pin) return;
        var last = Groups.Last(g => g.Pin?.Folder == pin.Folder);
        Move([app], Groups.SkipWhile(g => g != last).Skip(1).FirstOrDefault(g => g != app));
        _pins.SetFolder([pin], "");
        FoldersDone();
    }

    /// <summary>Takes a group apart; its apps stay on the bar.</summary>
    public void TakeApart(string folder)
    {
        _pins.SetFolder(Groups.Where(g => g.Pin?.Folder == folder).Select(g => g.Pin!).ToList(), "");
        FoldersDone();
    }

    public void Rename(string folder, string name)
    {
        _pins.RenameFolder(folder, name);
        FoldersDone();
    }

    private void FoldersDone()
    {
        Arrange(BarOrder.Together(Groups, g => g.Pin?.Folder ?? ""));
        SaveOrder();
        FoldersChanged?.Invoke(this, EventArgs.Empty);
    }

    // ---- Dividers and spacers ----

    /// <summary>Adds a divider or spacer after the last pinned app, to be dragged where it's wanted.</summary>
    public void AddGap(PinKind kind)
    {
        _pins.Add(PinnedApp.Gap(kind));
        SyncPins();
        SaveOrder();
    }

    public void SetGap(TaskGroup gap, PinKind kind)
    {
        if (gap.Pin is not { IsGap: true } pin) return;
        _pins.SetGap(pin, kind);
        gap.Pin = pin; // tells the bars
    }

    public void SaveOrder() => _pins.SetOrder(Groups.Where(g => g.IsPinned).Select(g => g.Pin!));

    public void Dispose()
    {
        ((INotifyCollectionChanged)_windows).CollectionChanged -= OnWindowsChanged;
        _pins.Changed -= OnPinsChanged;
    }

    private void OnWindowsChanged(object? sender, NotifyCollectionChangedEventArgs e) => SyncWindows();

    private void OnPinsChanged(object? sender, EventArgs e) => SyncPins();

    private void SyncPins()
    {
        // Pins removed (in Windows, while we were running).
        foreach (var group in Groups.Where(g => g.IsPinned && !_pins.IsPinned(g.Pin!.Id)).ToList())
        {
            group.Pin = null;
            if (!group.IsRunning) Groups.Remove(group);
        }

        // New pins: adopt a matching open app, or add a new icon after the last pinned one.
        foreach (var pin in _pins.Pins.Where(p => Groups.All(g => g.Pin?.Id != p.Id)))
        {
            var running = Groups.FirstOrDefault(g => !g.IsPinned && g.Windows.Any(pin.Matches));
            if (running is not null)
            {
                running.Pin = pin;
                continue;
            }

            int lastPinned = Groups.Select((g, i) => g.IsPinned ? i : -1).DefaultIfEmpty(-1).Max();
            Groups.Insert(lastPinned + 1, new TaskGroup("pin:" + pin.Id) { Pin = pin });
        }

        Arrange(BarOrder.Together(Groups, g => g.Pin?.Folder ?? ""));
        FoldersChanged?.Invoke(this, EventArgs.Empty);
    }

    // Window counts are small, so a full diff on every change is simpler than tracking each event type.
    private void SyncWindows()
    {
        var current = _windows.Cast<ApplicationWindow>().ToHashSet();

        foreach (var (window, group) in _groupOf.Where(kv => !current.Contains(kv.Key)).ToList())
        {
            group.Remove(window);
            _groupOf.Remove(window);
            if (!group.IsRunning && !group.IsPinned) Groups.Remove(group);
        }

        foreach (var window in current.Where(w => !_groupOf.ContainsKey(w)))
        {
            string key = WindowIdentity.GroupKey(window);
            if (DebugWindows)
                Log.Error($"[window] hwnd={window.Handle} monitor={window.HMonitor} uwp={window.IsUWP} aumid='{WindowIdentity.Aumid(window)}' path='{window.WinFileName}' title='{window.Title}' → key '{key}'");
            var group = Groups.FirstOrDefault(g => g.IsPinned && g.Matches(window, key))
                        ?? Groups.FirstOrDefault(g => !g.IsPinned && g.Matches(window, key));
            if (group is null)
            {
                group = new TaskGroup(key);
                Groups.Add(group);
            }
            group.Add(window);
            _groupOf[window] = group;
            window.GetButtonRect += (ref ManagedShell.Interop.NativeMethods.ShortRect rect) =>
            {
                if (ButtonRect?.Invoke(window) is not { } r) return;
                (rect.Left, rect.Top, rect.Right, rect.Bottom) = ((short)r.Left, (short)r.Top, (short)r.Right, (short)r.Bottom);
            };
        }
    }
}
