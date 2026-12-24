using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Threading;
using ManagedShell.AppBar;

namespace TaskBarOne;

/// <summary>
/// The Start key over a fullscreen app: ManagedShell keeps the bar behind fullscreen apps, but like the stock
/// taskbar it should come up with the Start menu, then drop back once the fullscreen app is in front again.
/// An auto-hidden bar shows for the Start menu the same way.
/// </summary>
public partial class TaskbarWindow
{
    private static readonly TimeSpan StartOpenGrace = TimeSpan.FromMilliseconds(800);
    private readonly DispatcherTimer _startWatch = new() { Interval = TimeSpan.FromMilliseconds(200) };
    private FullScreenApp? _behindApp;
    private bool _upForStart;

    /// <summary>The fullscreen app the bar stepped behind, if any. Widgets rest meanwhile.</summary>
    private FullScreenApp? BehindApp
    {
        get => _behindApp;
        set
        {
            _behindApp = value;
            UpdateWidgetsRunning();
        }
    }

    /// <summary>A game or full-screen video is in front on this bar's monitor.</summary>
    public bool IsBehindFullScreenApp => BehindApp is not null;
    private DateTime _startPressedAt;

    /// <summary>Called when the Win key is tapped on its own.</summary>
    public void OnStartKey()
    {
        if (BehindApp is null && !AutoHides) return;

        _startPressedAt = DateTime.Now;
        if (!_upForStart)
        {
            _upForStart = true;
            _startWatch.Tick -= OnStartWatch;
            _startWatch.Tick += OnStartWatch;
            _startWatch.Start();
        }
        if (BehindApp is not null) SetOnTop(true);
        ShowBar();
        UpdateWidgetsRunning();
    }

    // Polls only while the bar is up for Start: done once Start (or Search) has closed.
    private void OnStartWatch(object? sender, EventArgs e)
    {
        if (DateTime.Now - _startPressedAt < StartOpenGrace || StartOrBarInFront()) return;

        _startWatch.Stop();
        _upForStart = false;
        UpdateWidgetsRunning();
        if (BehindApp is { } app && GetForegroundWindow() == app.hWnd) SetOnTop(false);
        RestartHideTimer();
    }

    private void SetOnTop(bool onTop)
    {
        Topmost = onTop;
        SetWindowPos(Handle, onTop ? HWND_TOPMOST : HWND_BOTTOM, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
        FollowBlur();
    }

    // Start, Search and the other shell flyouts are CoreWindows; our own menus and flyouts count as the bar.
    private static bool StartOrBarInFront()
    {
        var hwnd = GetForegroundWindow();
        GetWindowThreadProcessId(hwnd, out uint pid);
        if (pid == Environment.ProcessId) return true;
        var name = new StringBuilder(64);
        GetClassName(hwnd, name, name.Capacity);
        return name.ToString() == "Windows.UI.Core.CoreWindow";
    }

    /// <summary>
    /// The Start menu is on screen. It needn't be the foreground window, and its window always exists, merely
    /// cloaked while closed. EnumWindows skips shell CoreWindows, so they're walked with FindWindowEx.
    /// </summary>
    private static bool StartOpen()
    {
        var hosts = new HashSet<uint>();
        foreach (var p in System.Diagnostics.Process.GetProcessesByName("StartMenuExperienceHost"))
            using (p) hosts.Add((uint)p.Id);
        if (hosts.Count == 0) return false;

        var hwnd = IntPtr.Zero;
        while ((hwnd = FindWindowEx(IntPtr.Zero, hwnd, "Windows.UI.Core.CoreWindow", null)) != IntPtr.Zero)
        {
            GetWindowThreadProcessId(hwnd, out uint pid);
            if (hosts.Contains(pid) && IsWindowVisible(hwnd)
                && DwmGetWindowAttribute(hwnd, DWMWA_CLOAKED, out int cloaked, sizeof(int)) == 0 && cloaked == 0)
                return true;
        }
        return false;
    }

    // ---- Self-repair --------------------------------------------------------------------------------------
    // After hours of running the bar was seen stuck below other windows: behind a fullscreen app that had
    // gone (a game closed or left fullscreen without ManagedShell noticing), or simply no longer topmost.
    // Checked on every foreground change, which costs nothing in between, and from the hot-edge backstop.

    private IntPtr _foregroundHook;
    private WinEventProc? _foregroundProc; // kept alive while hooked

    private void InitZOrderRepair()
    {
        _foregroundProc = (_, _, hwnd, _, _, _, _) => Dispatcher.BeginInvoke(() =>
        {
            CheckZOrder();
            GetWindowThreadProcessId(hwnd, out uint pid);
            if (pid != Environment.ProcessId) CloseFan(); // another app came to the front
        }, DispatcherPriority.Background);
        _foregroundHook = SetWinEventHook(EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_FOREGROUND, IntPtr.Zero,
                                          _foregroundProc, 0, 0, WINEVENT_OUTOFCONTEXT);
        Closed += (_, _) =>
        {
            if (_foregroundHook != IntPtr.Zero) UnhookWinEvent(_foregroundHook);
            _foregroundHook = IntPtr.Zero;
        };
    }

    // A fullscreen app ManagedShell still counts, but that another window on this monitor is in front of
    // (a game left running behind a maximised window). ManagedShell sends no leave for it, nor a new enter
    // when it comes back to the front, so the bar tracks that itself.
    private FullScreenApp? _setAside;

    private void CheckZOrder()
    {
        if (Handle == IntPtr.Zero || _upForStart) return;
        var front = GetForegroundWindow();

        if (BehindApp is { } app)
        {
            if (!CoversMonitor(app.hWnd))
            {
                Log.Debug(Log.DebugFullScreen, $"[fullscreen] {Describe(app.hWnd)} isn't fullscreen any more but no leave came; bar back on top");
                BehindApp = _setAside = null;
            }
            else if (OtherWindowInFront(front, app.hWnd))
            {
                Log.Debug(Log.DebugFullScreen, $"[fullscreen] {Describe(front)} in front of {Describe(app.hWnd)}; bar back on top");
                BehindApp = null;
                _setAside = app;
            }
        }
        else if (_setAside is { } aside)
        {
            if (!CoversMonitor(aside.hWnd)) _setAside = null;
            else if (front == aside.hWnd)
            {
                Log.Debug(Log.DebugFullScreen, $"[fullscreen] {Describe(front)} back in front; bar behind it");
                BehindApp = aside;
                _setAside = null;
                SetOnTop(false);
                return;
            }
        }

        // Windows slides a window that's maximised over the whole screen (the bar reserves no space) above
        // topmost windows, while the bar keeps its topmost flag. So the flag proves nothing: re-assert always.
        if (BehindApp is null) SetOnTop(true);
    }

    // Another app's window, on this bar's monitor, is the active one. Start, Search and our own menus don't count.
    private bool OtherWindowInFront(IntPtr front, IntPtr app)
    {
        if (front == IntPtr.Zero || front == app || StartOrBarInFront()) return false;
        GetWindowThreadProcessId(front, out uint frontPid);
        GetWindowThreadProcessId(app, out uint appPid);
        if (frontPid == appPid) return false; // the game's own launcher or overlay
        return MonitorFromWindow(front, 2) == MonitorFromWindow(Handle, 2);
    }

    private bool CoversMonitor(IntPtr hwnd)
    {
        if (!IsWindow(hwnd) || !IsWindowVisible(hwnd) || IsIconic(hwnd) || !GetWindowRect(hwnd, out var r)) return false;
        var m = MonitorRect();
        return r.Left <= m.Left && r.Top <= m.Top && r.Right >= m.Right && r.Bottom >= m.Bottom;
    }

    // This bar's monitor, in device pixels.
    private Rect MonitorRect()
    {
        var info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        GetMonitorInfo(MonitorFromWindow(Handle, 2), ref info);
        var r = info.rcMonitor;
        return new Rect(r.Left, r.Top, Math.Max(1, r.Right - r.Left), Math.Max(1, r.Bottom - r.Top));
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MRECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFO { public int cbSize; public MRECT rcMonitor, rcWork; public uint dwFlags; }

    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
    [DllImport("user32.dll")] private static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFO info);

    private static string Describe(IntPtr hwnd)
    {
        GetWindowThreadProcessId(hwnd, out uint pid);
        if (pid == 0) return "a closed window"; // pid 0 is the Idle process, which the log used to name
        try
        {
            using var p = System.Diagnostics.Process.GetProcessById((int)pid);
            return p.ProcessName;
        }
        catch { return $"pid {pid}"; }
    }

    private delegate void WinEventProc(IntPtr hook, uint evt, IntPtr hwnd, int obj, int child, uint thread, uint time);
    private const uint EVENT_SYSTEM_FOREGROUND = 0x0003, WINEVENT_OUTOFCONTEXT = 0;
    private const int GWL_EXSTYLE = -20;
    private const long WS_EX_TOPMOST = 0x8;

    [DllImport("user32.dll")]
    private static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr module, WinEventProc proc, uint pid, uint thread, uint flags);

    [DllImport("user32.dll")]
    private static extern bool UnhookWinEvent(IntPtr hook);

    [DllImport("user32.dll")]
    private static extern bool IsWindow(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr hwnd);

    private const int DWMWA_CLOAKED = 14;

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string? title);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hwnd);

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out int value, int size);

    private static readonly IntPtr HWND_TOPMOST = new(-1), HWND_BOTTOM = new(1);
    private const uint SWP_NOSIZE = 0x1, SWP_NOMOVE = 0x2, SWP_NOACTIVATE = 0x10;

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hwnd, StringBuilder name, int max);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
}
