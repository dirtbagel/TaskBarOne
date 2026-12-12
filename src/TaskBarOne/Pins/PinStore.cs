using System.Text.Json;
using System.Text.Json.Serialization;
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
    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly ChangeWatcher _watch;
    private HashSet<string> _knownWindowsPins = new(StringComparer.OrdinalIgnoreCase);
    private string _windowsSignature = "";

    public List<PinnedApp> Pins { get; private set; } = new();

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
        if (Pins.RemoveAll(p => p.Id == pin.Id) > 0) Save();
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
            if (!IsPinned(pin.Id)) Pins.Add(pin);
            changed = true;
        }
        foreach (var id in _knownWindowsPins.Where(id => !currentIds.Contains(id)))
        {
            Pins.RemoveAll(p => p.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
            changed = true;
        }

        if (!changed) return;
        _knownWindowsPins = currentIds;
        Save();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void Load()
    {
        try
        {
            if (!File.Exists(FilePath)) return;
            var data = JsonSerializer.Deserialize<PinFile>(File.ReadAllText(FilePath), Json);
            if (data is null) return;
            Pins = data.Pins;
            _knownWindowsPins = new HashSet<string>(data.KnownWindowsPins, StringComparer.OrdinalIgnoreCase);

            // Pins made before helpers were recognised would never launch.
            if (Pins.Count(p => p.UseLauncher()) > 0) Save();
        }
        catch (Exception ex)
        {
            Log.Error("Couldn't read pins.json; starting from Windows' pins", ex);
        }
    }

    private void Save()
    {
        try
        {
            Directory.CreateDirectory(Log.Folder);
            var data = new PinFile { Pins = Pins, KnownWindowsPins = _knownWindowsPins.Order().ToList() };
            string tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(data, Json));
            File.Move(tmp, FilePath, overwrite: true);
        }
        catch (Exception ex)
        {
            Log.Error("Couldn't save pins.json", ex);
        }
    }

    private sealed class PinFile
    {
        public int Version { get; set; } = 1;
        public List<PinnedApp> Pins { get; set; } = new();
        /// <summary>Windows pins already imported, so a pin removed here isn't re-added.</summary>
        public List<string> KnownWindowsPins { get; set; } = new();
    }
}
