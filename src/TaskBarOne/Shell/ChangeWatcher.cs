using System.Runtime.InteropServices;
using System.Windows.Threading;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace TaskBarOne.Shell;

/// <summary>
/// Calls back (on the UI thread, debounced) when a registry key or a folder changes. Windows signals the
/// change, so nothing runs while idle, unlike polling.
/// </summary>
internal sealed class ChangeWatcher : IDisposable
{
    private readonly DispatcherTimer _debounce;
    private readonly List<IDisposable> _parts = new();

    public ChangeWatcher(Action onChanged, TimeSpan? debounce = null)
    {
        _debounce = new DispatcherTimer { Interval = debounce ?? TimeSpan.FromMilliseconds(400) };
        _debounce.Tick += (_, _) =>
        {
            _debounce.Stop();
            onChanged();
        };
    }

    /// <summary>Watch a key under HKEY_CURRENT_USER (values and, optionally, subkeys).</summary>
    public ChangeWatcher WatchRegistry(string subKey, bool subtree)
    {
        try
        {
            _parts.Add(new RegistryKeyWatch(subKey, subtree, Signal));
        }
        catch (Exception ex)
        {
            Log.Error($@"Couldn't watch HKCU\{subKey}", ex);
        }
        return this;
    }

    public ChangeWatcher WatchFolder(string path, string filter)
    {
        try
        {
            var fsw = new FileSystemWatcher(path, filter)
            {
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite,
                EnableRaisingEvents = true,
            };
            FileSystemEventHandler handler = (_, _) => Signal();
            fsw.Created += handler;
            fsw.Deleted += handler;
            fsw.Changed += handler;
            fsw.Renamed += (_, _) => Signal();
            _parts.Add(fsw);
        }
        catch (Exception ex)
        {
            Log.Error($"Couldn't watch {path}", ex);
        }
        return this;
    }

    public void Dispose()
    {
        _debounce.Stop();
        foreach (var part in _parts) part.Dispose();
        _parts.Clear();
    }

    // Change notifications arrive on thread-pool threads; restart the debounce on the UI thread.
    private void Signal() => _debounce.Dispatcher.BeginInvoke(() =>
    {
        _debounce.Stop();
        _debounce.Start();
    });

    /// <summary>RegNotifyChangeKeyValue, re-armed after each change, waiting on the thread pool.</summary>
    private sealed class RegistryKeyWatch : IDisposable
    {
        private readonly RegistryKey _key;
        private readonly bool _subtree;
        private readonly Action _changed;
        private readonly AutoResetEvent _event = new(false);
        private RegisteredWaitHandle? _wait;
        private volatile bool _disposed;

        public RegistryKeyWatch(string subKey, bool subtree, Action changed)
        {
            _key = Registry.CurrentUser.OpenSubKey(subKey) ?? throw new InvalidOperationException("Key not found");
            _subtree = subtree;
            _changed = changed;
            Arm();
        }

        private void Arm()
        {
            if (_disposed) return;
            int result = RegNotifyChangeKeyValue(_key.Handle, _subtree,
                REG_NOTIFY_CHANGE_NAME | REG_NOTIFY_CHANGE_LAST_SET | REG_NOTIFY_THREAD_AGNOSTIC,
                _event.SafeWaitHandle, true);
            if (result != 0) return;

            _wait = ThreadPool.RegisterWaitForSingleObject(_event, (_, _) =>
            {
                if (_disposed) return;
                _changed();
                Arm();
            }, null, Timeout.Infinite, executeOnlyOnce: true);
        }

        public void Dispose()
        {
            _disposed = true;
            _wait?.Unregister(null);
            _key.Dispose(); // closing the key ends the notification
            _event.Dispose();
        }

        private const uint REG_NOTIFY_CHANGE_NAME = 0x1, REG_NOTIFY_CHANGE_LAST_SET = 0x4, REG_NOTIFY_THREAD_AGNOSTIC = 0x10000000;

        [DllImport("advapi32.dll")]
        private static extern int RegNotifyChangeKeyValue(SafeRegistryHandle key, bool watchSubtree, uint filter,
            SafeWaitHandle evt, bool asynchronous);
    }
}
