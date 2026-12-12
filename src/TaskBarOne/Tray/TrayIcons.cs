using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using ManagedShell.WindowsTray;
using TaskBarOne.Shell;
using Microsoft.Win32;

namespace TaskBarOne.Tray;

/// <summary>
/// Splits the notification-area icons into the ones shown on the bar and the ones behind the "^",
/// following Windows' own choice (Settings → Personalization → Taskbar → Other system tray icons).
/// </summary>
public sealed class TrayIcons : IDisposable
{
    // TaskBarOne draws its own volume, network and battery icons; Meet Now is retired.
    private static readonly HashSet<Guid> Replaced = new[]
    {
        NotificationArea.VOLUME_GUID, NotificationArea.NETWORK_GUID,
        NotificationArea.POWER_GUID, NotificationArea.MEETNOW_GUID,
    }.Select(Guid.Parse).ToHashSet();

    // Privacy indicators are always shown, as on the stock taskbar.
    private static readonly HashSet<Guid> AlwaysShown = new[]
    {
        NotificationArea.MICROPHONE_GUID, NotificationArea.LOCATION_GUID,
    }.Select(Guid.Parse).ToHashSet();

    private const string SettingsKey = @"Control Panel\NotifyIconSettings";

    private readonly ICollectionView _all;
    private readonly ChangeWatcher _settingsWatch;
    private PromotedSet _promoted = PromotedSet.Read();

    public TrayIcons(NotificationArea area)
    {
        _all = area.AllIcons;
        ((INotifyCollectionChanged)_all).CollectionChanged += OnIconsChanged;
        Sync();

        _settingsWatch = new ChangeWatcher(() =>
        {
            var latest = PromotedSet.Read();
            if (latest.Equals(_promoted)) return;
            _promoted = latest;
            Sync();
        }).WatchRegistry(SettingsKey, subtree: true);
    }

    public ObservableCollection<NotifyIcon> Visible { get; } = new();

    public ObservableCollection<NotifyIcon> Hidden { get; } = new();

    public void Dispose()
    {
        _settingsWatch.Dispose();
        ((INotifyCollectionChanged)_all).CollectionChanged -= OnIconsChanged;
    }

    private void OnIconsChanged(object? sender, NotifyCollectionChangedEventArgs e) => Sync();

    private void Sync()
    {
        var current = _all.Cast<NotifyIcon>().Where(i => !Replaced.Contains(i.GUID)).ToList();

        foreach (var icon in Visible.Concat(Hidden).Where(i => !current.Contains(i)).ToList())
        {
            Visible.Remove(icon);
            Hidden.Remove(icon);
        }

        // Only icons that change side move, so the rest don't blink when one is shown or hidden in Windows' settings.
        foreach (var icon in current)
        {
            var (side, other) = IsShown(icon) ? (Visible, Hidden) : (Hidden, Visible);
            if (side.Contains(icon)) continue;
            other.Remove(icon);
            side.Add(icon);
        }
    }

    private bool IsShown(NotifyIcon icon) => AlwaysShown.Contains(icon.GUID) || _promoted.Contains(icon);

    /// <summary>The icons Windows has marked as promoted, by GUID or by program path + ID.</summary>
    private sealed record PromotedSet(HashSet<Guid> Guids, HashSet<string> PathUids)
    {
        public bool Contains(NotifyIcon icon) =>
            icon.GUID != Guid.Empty ? Guids.Contains(icon.GUID) : PathUids.Contains(Key(icon.Path, icon.UID));

        public bool Equals(PromotedSet? other) =>
            other is not null && Guids.SetEquals(other.Guids) && PathUids.SetEquals(other.PathUids);

        public override int GetHashCode() => Guids.Count ^ PathUids.Count;

        private static string Key(string? path, uint uid) => $"{path?.ToLowerInvariant()}|{uid}";

        public static PromotedSet Read()
        {
            var guids = new HashSet<Guid>();
            var pathUids = new HashSet<string>();
            try
            {
                using var root = Registry.CurrentUser.OpenSubKey(SettingsKey);
                if (root is null) return new(guids, pathUids);

                foreach (string name in root.GetSubKeyNames())
                {
                    using var key = root.OpenSubKey(name);
                    if (key?.GetValue("IsPromoted") is not int promoted || promoted == 0) continue;

                    if (key.GetValue("IconGuid") is string g && Guid.TryParse(g, out var guid))
                        guids.Add(guid);
                    else if (key.GetValue("ExecutablePath") is string path)
                        pathUids.Add(Key(ResolvePath(path), key.GetValue("UID") is int uid ? unchecked((uint)uid) : 0u));
                }
            }
            catch (Exception ex)
            {
                Log.Error("Couldn't read tray icon settings", ex);
            }
            return new(guids, pathUids);
        }

        // Paths are stored like "{6D809377-…}\OpenRGB\OpenRGB.exe", where the GUID is a known folder.
        private static string ResolvePath(string path)
        {
            if (path.Length > 38 && path[0] == '{' && path[37] == '}' && Guid.TryParse(path[..38], out var folder)
                && SHGetKnownFolderPath(folder, 0, IntPtr.Zero, out string? root) == 0)
                return root + path[38..];
            return Environment.ExpandEnvironmentVariables(path);
        }

        [System.Runtime.InteropServices.DllImport("shell32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        private static extern int SHGetKnownFolderPath(in Guid rfid, uint flags, IntPtr token,
            [System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.LPWStr)] out string? path);
    }
}
