using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Threading;
using ManagedShell;

namespace TaskBarOne.Shell;

/// <summary>
/// ManagedShell polls ten times a second to keep the stock taskbar hidden and our tray window on top, which was
/// most of the bar's idle CPU. This listens to Explorer's window events instead and runs the same checks the
/// moment Explorer shows, creates or reorders a window, leaving the polls as a slow backstop. If ManagedShell's
/// internals change and the timers can't be found, its polling is left exactly as it was.
/// </summary>
internal sealed class ShellPolling : IDisposable
{
    private static readonly TimeSpan Backstop = TimeSpan.FromSeconds(2);
    private const uint EventObjectCreate = 0x8000, EventObjectReorder = 0x8004;
    private const uint WinEventOutOfContext = 0;

    private readonly Check? _taskbar, _tray;
    private readonly WinEventProc _proc;
    private readonly char[] _className = new char[32];
    private IntPtr _hook;
    private uint _explorerPid;

    private sealed record Check(DispatcherTimer Timer, EventHandler Run);

    public ShellPolling(ShellManager shell)
    {
        _proc = OnWinEvent;
        _taskbar = Find(shell.ExplorerHelper, "taskbarMonitor", "TaskbarMonitor_Tick");
        _tray = Find(shell.TrayService, "trayMonitor", "TrayMonitor_Tick");
        if ((_taskbar is null && _tray is null) || !Hook()) return;

        if (_taskbar is not null) _taskbar.Timer.Interval = Backstop;
        if (_tray is not null) _tray.Timer.Interval = Backstop;
        // A restarted Explorer is a new process, so the backstop also moves the hook over to it.
        (_taskbar ?? _tray)!.Timer.Tick += (_, _) => { if (ExplorerPid() != _explorerPid) Hook(); };
    }

    private static Check? Find(object owner, string timerField, string tickMethod)
    {
        const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
        try
        {
            var type = owner.GetType();
            if (type.GetField(timerField, Private)?.GetValue(owner) is not DispatcherTimer timer ||
                type.GetMethod(tickMethod, Private, [typeof(object), typeof(EventArgs)]) is not { } method)
            {
                Log.Error($"ShellPolling: {type.Name}.{timerField} not found, leaving its polling as is");
                return null;
            }
            return new Check(timer, (EventHandler)Delegate.CreateDelegate(typeof(EventHandler), owner, method));
        }
        catch (Exception ex)
        {
            Log.Error($"ShellPolling: couldn't reach {owner.GetType().Name}.{timerField}", ex);
            return null;
        }
    }

    private bool Hook()
    {
        Unhook();
        _explorerPid = ExplorerPid();
        if (_explorerPid == 0) return false;
        _hook = SetWinEventHook(EventObjectCreate, EventObjectReorder, IntPtr.Zero, _proc, _explorerPid, 0, WinEventOutOfContext);
        return _hook != IntPtr.Zero;
    }

    private void OnWinEvent(IntPtr hook, uint evt, IntPtr hwnd, int idObject, int idChild, uint thread, uint time)
    {
        // Reorders are reported on the parent; everything else only matters for Explorer's own taskbars.
        if (evt != EventObjectReorder && (idObject != 0 || !IsTaskbarWindow(hwnd))) return;
        // A stopped timer means ManagedShell isn't hiding the taskbar right now (shutting down): don't fight it.
        if (_taskbar is { Timer.IsEnabled: true }) _taskbar.Run(null, EventArgs.Empty);
        if (_tray is { Timer.IsEnabled: true }) _tray.Run(null, EventArgs.Empty);
    }

    private bool IsTaskbarWindow(IntPtr hwnd)
    {
        int n = GetClassName(hwnd, _className, _className.Length);
        var name = _className.AsSpan(0, n);
        return name.SequenceEqual("Shell_TrayWnd") || name.SequenceEqual("Shell_SecondaryTrayWnd");
    }

    private static uint ExplorerPid()
    {
        GetWindowThreadProcessId(GetShellWindow(), out uint pid);
        return pid;
    }

    private void Unhook()
    {
        if (_hook != IntPtr.Zero) UnhookWinEvent(_hook);
        _hook = IntPtr.Zero;
    }

    public void Dispose() => Unhook();

    private delegate void WinEventProc(IntPtr hook, uint evt, IntPtr hwnd, int idObject, int idChild, uint thread, uint time);

    [DllImport("user32.dll")]
    private static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr module, WinEventProc proc, uint pid, uint thread, uint flags);

    [DllImport("user32.dll")]
    private static extern bool UnhookWinEvent(IntPtr hook);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hwnd, [Out] char[] name, int max);

    [DllImport("user32.dll")]
    private static extern IntPtr GetShellWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
}
