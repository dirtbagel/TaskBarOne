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
    }

    /// <summary>Moves an icon (drag to reorder). Pinned icons' order is saved.</summary>
    public void Move(TaskGroup group, int newIndex)
    {
        int oldIndex = Groups.IndexOf(group);
        if (oldIndex < 0 || newIndex < 0 || newIndex >= Groups.Count || oldIndex == newIndex) return;
        Groups.Move(oldIndex, newIndex);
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
        }
    }
}
