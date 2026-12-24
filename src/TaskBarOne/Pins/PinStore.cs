using TaskBarOne.Saving;
using TaskBarOne.Shell;

namespace TaskBarOne.Pins;

/// <summary>
/// TaskBarOne's own pin list, saved to pins.json. On first run it's imported from the stock taskbar;
/// after that, pins added or removed in Windows (e.g. Start → "Pin to taskbar") are picked up as soon
/// as Windows writes them. Unpinning in TaskBarOne doesn't touch Windows' pins and isn't undone by the sync.
/// </summary>
public sealed class PinStore
{
    private static readonly string FilePath = Path.Combine(Log.Folder, "pins.json");

    private readonly ChangeWatcher _watch;
    private HashSet<string> _knownWindowsPins = new(StringComparer.OrdinalIgnoreCase);
    private string _windowsSignature = "";

    public List<PinnedApp> Pins { get; private set; } = new();

    /// <summary>The app groups' names. A group exists as long as at least two pins are in it.</summary>
    public List<PinFolder> Folders { get; private set; } = new();

    /// <summary>Raised when the sync with Windows adds or removes pins.</summary>
    public event EventHandler? Changed;

    public PinStore()
    {
        Load();
        SyncFromWindows();
        _watch = new ChangeWatcher(SyncFromWindows)
            .WatchFolder(WindowsPins.Folder, "*.lnk")
            .WatchRegistry(WindowsPins.TaskbandKey, subtree: false);
    }

    public bool IsPinned(string id) => Pins.Any(p => p.Id == id);

    public void Add(PinnedApp pin)
    {
        if (IsPinned(pin.Id)) return;
        Pins.Add(pin);
        Save();
    }

    public void Remove(PinnedApp pin)
    {
        if (Pins.RemoveAll(p => p.Id == pin.Id) == 0) return;
        TidyFolders();
        Save();
    }

    public PinFolder? FolderOf(PinnedApp pin) => pin.Folder.Length == 0 ? null : Folders.FirstOrDefault(f => f.Id == pin.Folder);

    /// <summary>Puts pins in an app group, which is made if there's none by that ID yet; with no ID, takes them out of theirs.</summary>
    public void SetFolder(IEnumerable<PinnedApp> pins, string id, string name = "")
    {
        foreach (var pin in pins) pin.Folder = id;
        if (id.Length > 0 && !Folders.Any(f => f.Id == id)) Folders.Add(new PinFolder(id, name));
        TidyFolders();
        Save();
    }

    public void RenameFolder(string id, string name)
    {
        Folders = Folders.Select(f => f.Id == id ? f with { Name = name } : f).ToList();
        Save();
    }

    /// <summary>Turns a divider into a spacer, or back.</summary>
    public void SetGap(PinnedApp gap, PinKind kind)
    {
        gap.Kind = kind;
        gap.Name = kind.ToString();
        Save();
    }

    // One app alone isn't a group, and a pin can't be in one that isn't there. Returns whether anything changed.
    private bool TidyFolders()
    {
        bool changed = false;
        foreach (var pin in Pins.Where(p => p.Folder.Length > 0
                     && (p.IsGap || !Folders.Any(f => f.Id == p.Folder) || Pins.Count(q => q.Folder == p.Folder) < 2)).ToList())
        {
            pin.Folder = "";
            changed = true;
        }
        return Folders.RemoveAll(f => !Pins.Any(p => p.Folder == f.Id)) > 0 || changed;
    }

    public void SetOrder(IEnumerable<PinnedApp> ordered)
    {
        var list = ordered.ToList();
        Pins = list.Concat(Pins.Where(p => !list.Contains(p))).ToList();
        Save();
    }

    public void Stop() => _watch.Dispose();

    private void SyncFromWindows()
    {
        string signature = WindowsPins.Signature();
        if (signature == _windowsSignature) return;
        _windowsSignature = signature;

        var current = WindowsPins.Read();
        var currentIds = current.Select(p => p.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);

        bool changed = false;
        foreach (var pin in current.Where(p => !_knownWindowsPins.Contains(p.Id)))
        {
            // Pinned here already, from one of its windows: a second icon would only be confusing.
            if (!IsPinned(pin.Id) && !Pins.Any(p => p.IsSameAppAs(pin))) Pins.Add(pin);
            changed = true;
        }
        foreach (var id in _knownWindowsPins.Where(id => !currentIds.Contains(id)))
        {
            Pins.RemoveAll(p => p.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
            changed = true;
        }

        if (!changed) return;
        TidyFolders();
        _knownWindowsPins = currentIds;
        Save();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void Load()
    {
        var data = SavedFile.Read<PinFile>(FilePath, out bool cleaned);
        if (data is null) return;

        // A pin without an ID can't be matched or removed; two with the same one would show twice.
        Pins = data.Pins.Where(p => p.Id.Length > 0).DistinctBy(p => p.Id).ToList();
        // The same app pinned here and in Windows used to be saved as two icons; the first keeps its place.
        Pins = Pins.Where((p, i) => !Pins.Take(i).Any(p.IsSameAppAs)).ToList();
        cleaned |= Pins.Count != data.Pins.Count;
        _knownWindowsPins = new HashSet<string>(data.KnownWindowsPins, StringComparer.OrdinalIgnoreCase);

        // Pins made before helpers were recognised would never launch.
        cleaned |= Pins.Count(p => p.UseLauncher()) > 0;
        Folders = data.Folders.Where(f => f.Id.Length > 0).DistinctBy(f => f.Id).ToList();
        cleaned |= TidyFolders();
        if (cleaned) Save();
    }

    private void Save() =>
        SavedFile.Write(FilePath, new PinFile { Pins = Pins, Folders = Folders, KnownWindowsPins = _knownWindowsPins.Order().ToList() });

    private sealed class PinFile
    {
        public int Version { get; set; } = 1;
        public List<PinnedApp> Pins { get; set; } = new();
        /// <summary>App groups' names.</summary>
        public List<PinFolder> Folders { get; set; } = new();
        /// <summary>Windows pins already imported, so a pin removed here isn't re-added.</summary>
        public List<string> KnownWindowsPins { get; set; } = new();
    }
}
