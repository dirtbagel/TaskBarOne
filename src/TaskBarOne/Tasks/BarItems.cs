using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Windows.Threading;
using ManagedShell.WindowsTasks;
using TaskBarOne.Settings;

namespace TaskBarOne.Tasks;

/// <summary>
/// One bar's icons: the shared <see cref="TaskGroups"/> in the same order, limited to what belongs on this bar.
/// Every bar shows all pins. Open apps appear on every bar, or (if the user chose so) only on the bar
/// of the monitor their window is on.
/// </summary>
public sealed class BarItems : IDisposable
{
    private readonly TaskGroups _groups;
    private readonly IntPtr _monitor;
    private readonly bool _isPrimary;
    private readonly Dictionary<TaskGroup, BarItem> _items = new();
    private readonly Dictionary<string, BarItem> _folders = new();

    // Every group is watched, not just the ones shown here: a window moving onto this monitor has to be noticed.
    private readonly HashSet<TaskGroup> _watched = new();

    public BarItems(TaskGroups groups, IntPtr monitor, bool isPrimary)
    {
        _groups = groups;
        _monitor = monitor;
        _isPrimary = isPrimary;

        _groups.Groups.CollectionChanged += OnGroupsChanged;
        _groups.FoldersChanged += OnFoldersChanged;
        AppSettings.Current.PropertyChanged += OnSettingChanged;
        Rebuild();
    }

    public ObservableCollection<BarItem> Items { get; } = new();

    public void Dispose()
    {
        _groups.Groups.CollectionChanged -= OnGroupsChanged;
        _groups.FoldersChanged -= OnFoldersChanged;
        AppSettings.Current.PropertyChanged -= OnSettingChanged;
        foreach (var group in _watched) group.PropertyChanged -= OnGroupChanged;
        foreach (var item in _folders.Values) item.Detach();
        foreach (var item in _items.Values) item.Detach();
    }

    private bool OnlyThisMonitor => AppSettings.Current.AppsOnTaskbars == AppsOnTaskbarsOption.WhereOpen;

    /// <summary>Whether a window counts on this bar. Windows on a monitor without a bar count on the main one.</summary>
    private bool IsOnThisBar(ApplicationWindow window)
    {
        if (!OnlyThisMonitor) return true;

        // Ask Windows rather than trusting ApplicationWindow.HMonitor, which can lag behind a move;
        // its change notification is still what tells us to look again.
        IntPtr monitor = MonitorFromWindow(window.Handle, MONITOR_DEFAULTTONEAREST);
        if (monitor == _monitor) return true;
        return _isPrimary && !_groups.MonitorsWithBars.Contains(monitor);
    }

    private const uint MONITOR_DEFAULTTONEAREST = 2;

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);

    private bool Belongs(TaskGroup group) => group.IsPinned || group.Windows.Any(IsOnThisBar);

    private BarItem ItemFor(TaskGroup group)
    {
        if (!_items.TryGetValue(group, out var item))
        {
            item = new BarItem(group, IsOnThisBar);
            _items[group] = item;
        }
        return item;
    }

    private void OnFoldersChanged(object? sender, EventArgs e)
    {
        Rebuild();
        foreach (var folder in _folders.Values) folder.Refresh(); // it may just have a new name
    }

    /// <summary>What the bar shows, in order: each app, or once, where its first app is, the group it's in.</summary>
    private List<BarItem> Wanted()
    {
        var wanted = new List<BarItem>();
        var inside = new Dictionary<string, List<BarItem>>();
        foreach (var group in _groups.Groups.Where(Belongs))
        {
            var item = ItemFor(group);
            if (_groups.FolderOf(group) is not { } folder)
            {
                wanted.Add(item);
                continue;
            }
            if (!inside.TryGetValue(folder.Id, out var members))
            {
                inside[folder.Id] = members = [];
                if (!_folders.TryGetValue(folder.Id, out var icon))
                    _folders[folder.Id] = icon = new BarItem(folder.Id, () => NameOf(folder.Id));
                wanted.Add(icon);
            }
            members.Add(item);
        }
        foreach (var (id, members) in inside) _folders[id].SetMembers(members);
        foreach (string gone in _folders.Keys.Where(id => !inside.ContainsKey(id)).ToList())
            if (_folders.Remove(gone, out var icon)) icon.Detach();
        return wanted;
    }

    private string NameOf(string folder) =>
        _groups.Groups.Select(_groups.FolderOf).FirstOrDefault(f => f?.Id == folder)?.Name ?? "";

    private void OnGroupsChanged(object? sender, NotifyCollectionChangedEventArgs e) => Rebuild();

    private void OnGroupChanged(object? sender, PropertyChangedEventArgs e) => Rebuild();

    private void OnSettingChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(AppSettings.AppsOnTaskbars)) return;
        Rebuild();
        foreach (var item in Items) item.Refresh();
    }

    // Make Items match the shared order, keeping existing BarItems so icons don't flicker.
    private void Rebuild()
    {
        foreach (var gone in _watched.Where(g => !_groups.Groups.Contains(g)).ToList())
        {
            gone.PropertyChanged -= OnGroupChanged;
            _watched.Remove(gone);
            if (_items.Remove(gone, out var item)) item.Detach();
        }
        foreach (var group in _groups.Groups.Where(_watched.Add))
            group.PropertyChanged += OnGroupChanged;

        var wanted = Wanted();

        // Icons that go shrink away first; one that comes back before then just stays.
        foreach (var item in Items)
        {
            bool leaving = !wanted.Contains(item);
            if (leaving && !item.IsLeaving) DropLater(item);
            item.IsLeaving = leaving;
        }

        // Each wanted icon goes right after the one before it; leaving icons drift along until they're dropped.
        for (int i = 0; i < wanted.Count; i++)
        {
            int target = i == 0 ? 0 : Items.IndexOf(wanted[i - 1]) + 1;
            int current = Items.IndexOf(wanted[i]);
            if (current == target) continue;
            if (current < 0) Items.Insert(target, wanted[i]);
            else Items.Move(current, current < target ? target - 1 : target);
        }
    }

    /// <summary>The icons, without any still animating away.</summary>
    public IReadOnlyList<BarItem> Present => Items.Where(i => !i.IsLeaving).ToList();

    /// <summary>The ones Win+number counts: not dividers and spacers.</summary>
    public IReadOnlyList<BarItem> Numbered => Items.Where(i => !i.IsLeaving && !i.IsGap).ToList();

    /// <summary>The icon a window is behind, if it's on this bar.</summary>
    public BarItem? Holding(ApplicationWindow window) => Items.FirstOrDefault(i => !i.IsLeaving && i.Windows.Contains(window));

    private void DropLater(BarItem item)
    {
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(220) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            if (item.IsLeaving) Items.Remove(item);
        };
        timer.Start();
    }
}
