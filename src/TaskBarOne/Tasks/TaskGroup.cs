using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Media;
using ManagedShell.Common.Helpers;
using ManagedShell.WindowsTasks;
using TaskBarOne.Pins;
using WindowState = ManagedShell.WindowsTasks.ApplicationWindow.WindowState;

namespace TaskBarOne.Tasks;

/// <summary>
/// One app on the taskbar: a pinned app and/or every open window that belongs to the same app.
/// Shared by all bars; each bar shows it through a <see cref="BarItem"/> limited to its own windows.
/// </summary>
public sealed class TaskGroup : INotifyPropertyChanged
{
    private static readonly bool DebugProgress = Environment.GetEnvironmentVariable("TASKBARONE_DEBUG_WINDOWS") == "1";
    private readonly Dictionary<ApplicationWindow, long> _lastActivated = new();
    private long _activationCounter;
    private PinnedApp? _pin;
    private string? _packagedName;

    public TaskGroup(string key) => Key = key;

    /// <summary>Groups unpinned windows of the same app (AppUserModelID or program path).</summary>
    public string Key { get; }

    public ObservableCollection<ApplicationWindow> Windows { get; } = new();

    public PinnedApp? Pin
    {
        get => _pin;
        set
        {
            _pin = value;
            Raise();
        }
    }

    public bool IsPinned => _pin is not null;

    public bool IsRunning => Windows.Count > 0;

    // Pinned apps keep their shortcut's icon, so the icon doesn't change when the app opens.
    public ImageSource? Icon => _pin?.Icon ?? Windows.FirstOrDefault(w => w.Icon is not null)?.Icon;

    public string AppName
    {
        get
        {
            if (_pin is not null) return _pin.Name;
            var first = Windows.FirstOrDefault();
            if (first is null) return "";

            // Packaged apps' files are often described only as "Notepad.exe"; Windows knows the real name.
            if (WindowIdentity.IsPackaged(first) && WindowIdentity.Aumid(first) is { Length: > 0 } aumid)
                return _packagedName ??= Shell.ShellInterop.GetDisplayName(Shell.ShellInterop.AppsFolderPath(aumid)) ?? first.Title;

            return !string.IsNullOrWhiteSpace(first.WinFileDescription) ? first.WinFileDescription : first.Title;
        }
    }

    /// <summary>Raised whenever anything a bar shows may have changed (windows, states, icon, titles, monitors).</summary>
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Whether a window belongs here: to the pinned app, or to the same app as the open windows.</summary>
    // A group that started as a pin keeps its "pin:" key after being unpinned, so its open windows' own key counts too;
    // otherwise the app's next window got an icon of its own.
    public bool Matches(ApplicationWindow window, string windowKey) =>
        _pin is not null ? _pin.Matches(window)
        : Key == windowKey || Windows.Any(w => WindowIdentity.GroupKey(w) == windowKey);

    public void Add(ApplicationWindow window)
    {
        Windows.Add(window);
        window.PropertyChanged += OnWindowPropertyChanged;
        if (window.State == WindowState.Active) _lastActivated[window] = ++_activationCounter;
        Raise();
    }

    public void Remove(ApplicationWindow window)
    {
        window.PropertyChanged -= OnWindowPropertyChanged;
        Windows.Remove(window);
        _lastActivated.Remove(window);
        Raise();
    }

    /// <summary>Higher = used more recently.</summary>
    public long LastActivated(ApplicationWindow window) => _lastActivated.GetValueOrDefault(window);

    /// <summary>Middle click or Shift+click: open another window of the app.</summary>
    public void LaunchNew()
    {
        if (_pin is not null)
        {
            _pin.Launch();
            return;
        }

        var first = Windows.FirstOrDefault();
        if (first is null) return;

        string aumid = WindowIdentity.Aumid(first);
        if (WindowIdentity.IsPackaged(first) && aumid.Length > 0)
            ShellHelper.StartProcess(Shell.ShellInterop.AppsFolderPath(aumid), "", "open", "");
        else if (!string.IsNullOrEmpty(first.WinFileName))
            ShellHelper.StartProcess(first.WinFileName, "", "open", "");
    }

    /// <summary>The app's ID, used for its jump list: from its pin, or from an open window.</summary>
    public string AppId
    {
        get
        {
            if (_pin is { Aumid.Length: > 0 }) return _pin.Aumid;
            return Windows.Select(WindowIdentity.Aumid).FirstOrDefault(a => a.Length > 0) ?? "";
        }
    }

    /// <summary>The icon may need reloading (icon size or scaling changed).</summary>
    public void RefreshIcon() => Raise(nameof(Icon));

    private void OnWindowPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is not ApplicationWindow window) return;

        switch (e.PropertyName)
        {
            case nameof(ApplicationWindow.State):
                if (window.State == WindowState.Active) _lastActivated[window] = ++_activationCounter;
                Raise();
                break;
            case nameof(ApplicationWindow.Icon):
            case nameof(ApplicationWindow.Title):
            case nameof(ApplicationWindow.HMonitor):
            case nameof(ApplicationWindow.ProgressState):
            case nameof(ApplicationWindow.ProgressValue):
                if (DebugProgress && e.PropertyName!.StartsWith("Progress"))
                    Log.Error($"[progress] '{window.Title}' {e.PropertyName}: state={window.ProgressState} value={window.ProgressValue}");
                Raise();
                break;
            case nameof(ApplicationWindow.OverlayIcon):
                Raise();
                break;
        }
    }

    private void Raise(string name = "") => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
