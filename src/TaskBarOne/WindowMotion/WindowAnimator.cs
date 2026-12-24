using System.Diagnostics;
using System.Runtime.InteropServices;
using TaskBarOne.Settings;

namespace TaskBarOne.WindowMotion;

/// <summary>
/// Gives other apps' windows a movement of their own as they open and as they're switched to.
/// <para>
/// Windows has no way to replace its own animations, so these come on top. A window that opens really is moved: it starts a
/// little way off and slides home while Windows fades it in. Only its place changes, never its size or how it's drawn, so
/// whatever goes wrong, it's a window a few pixels from where it was. A window that's switched to isn't touched at all: a
/// live copy of it, slightly larger, settles onto it.
/// </para>
/// All of it runs on a thread of its own, in step with the screen, so neither the bar nor a slow app holds it up.
/// </summary>
internal sealed class WindowAnimator : IDisposable
{
    /// <summary>TASKBARONE_DEBUG_MOTION=1 logs each window that's animated, and why others aren't.</summary>
    private static readonly bool Debug = Environment.GetEnvironmentVariable("TASKBARONE_DEBUG_MOTION") == "1";
    private static readonly TimeSpan JustOpened = TimeSpan.FromMilliseconds(900), JustRestored = TimeSpan.FromMilliseconds(600);

    private readonly List<Slide> _slides = [];
    private readonly Dictionary<IntPtr, long> _opened = [], _restored = [];
    private readonly HashSet<IntPtr> _seen = [], _minimised = [];
    private readonly WinEventProc _proc;
    private uint _threadId;
    private IntPtr _front;
    private bool _waiting;
    private Landing? _landing;

    private sealed class Slide(IntPtr hwnd, RECT home, WindowOpening style, double scale)
    {
        public readonly IntPtr Hwnd = hwnd;
        public readonly WindowOpening Style = style;
        public readonly double Scale = scale;
        public readonly Stopwatch Clock = Stopwatch.StartNew();
        public readonly RECT Home = home;
        // Where it has been put lately. The app moves its window in its own time, so it can be a few steps behind.
        public readonly List<(int X, int Y)> Puts = [(home.Left, home.Top)];
    }

    private sealed record Landing(IntPtr Hwnd, LiveCopy Copy, RECT Frame, (int Left, int Top) Inset, bool Fills, WindowFocus Style, IntPtr Above)
    {
        public readonly Stopwatch Clock = Stopwatch.StartNew();
    }

    public WindowAnimator()
    {
        _proc = OnEvent;
        new Thread(Run) { IsBackground = true, Name = "Window motion", Priority = ThreadPriority.AboveNormal }.Start();
    }

    public void Dispose()
    {
        if (_threadId != 0) PostThreadMessage(_threadId, WM_QUIT, IntPtr.Zero, IntPtr.Zero);
    }

    private void Run()
    {
        _threadId = GetCurrentThreadId();
        // Windows that are there already aren't opening, whenever they're next uncovered (another desktop, say).
        EnumWindows((hwnd, _) =>
        {
            _seen.Add(hwnd);
            if (IsIconic(hwnd)) _minimised.Add(hwnd);
            return true;
        }, IntPtr.Zero);
        _front = GetForegroundWindow();

        var hooks = new[] { EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_MINIMIZESTART, EVENT_SYSTEM_MINIMIZEEND, EVENT_OBJECT_DESTROY, EVENT_OBJECT_SHOW, EVENT_OBJECT_UNCLOAKED }
            .Select(e => SetWinEventHook(e, e, IntPtr.Zero, _proc, 0, 0, WINEVENT_SKIPOWNPROCESS)).ToArray();
        try
        {
            while (true)
            {
                if (_slides.Count == 0 && _landing is null)
                {
                    // Events are handled inside this call, without it returning (see OnEvent).
                    _waiting = true;
                    int got = GetMessage(out var msg, IntPtr.Zero, 0, 0);
                    _waiting = false;
                    if (got <= 0) break;
                    DispatchMessage(ref msg);
                    continue;
                }
                bool quit = false;
                while (PeekMessage(out var msg, IntPtr.Zero, 0, 0, PM_REMOVE))
                {
                    if (msg.message == WM_QUIT) quit = true;
                    else DispatchMessage(ref msg);
                }
                if (quit) break;
                Step();
                // The next frame. With the screens off there are none, and this comes straight back.
                long before = Stopwatch.GetTimestamp();
                if (DwmFlush() != 0 || Stopwatch.GetElapsedTime(before).TotalMilliseconds < 1) Thread.Sleep(5);
            }
        }
        catch (Exception ex)
        {
            Log.Error("Window animations stopped", ex);
        }
        foreach (var slide in _slides) PutHome(slide);
        _landing?.Copy.Dispose();
        foreach (var hook in hooks) UnhookWinEvent(hook);
    }

    // ---- What happens to windows ----

    private void OnEvent(IntPtr hook, uint evt, IntPtr hwnd, int obj, int child, uint thread, uint time)
    {
        if (hwnd == IntPtr.Zero || obj != 0 || child != 0) return;
        try
        {
            Handle(evt, hwnd);
        }
        catch (Exception ex)
        {
            Log.Error("Couldn't animate a window", ex); // thrown on into Windows, it would end the whole program
        }
        // Something has started moving, so the wait for messages has to end.
        if (_waiting && (_slides.Count > 0 || _landing is not null)) PostThreadMessage(_threadId, WM_NULL, IntPtr.Zero, IntPtr.Zero);
    }

    private void Handle(uint evt, IntPtr hwnd)
    {
        switch (evt)
        {
            case EVENT_OBJECT_DESTROY:
                _seen.Remove(hwnd);
                _opened.Remove(hwnd);
                _restored.Remove(hwnd);
                _minimised.Remove(hwnd);
                break;
            case EVENT_SYSTEM_MINIMIZESTART:
                _minimised.Add(hwnd);
                if (_landing?.Hwnd == hwnd) EndLanding();
                break;
            case EVENT_SYSTEM_MINIMIZEEND:
                _minimised.Remove(hwnd);
                _restored[hwnd] = Stopwatch.GetTimestamp();
                break;
            case EVENT_OBJECT_SHOW:
                // The commonest event by far, for every little thing in every window: only whole windows matter.
                if (GetAncestor(hwnd, GA_ROOT) != hwnd) return;
                Opened(hwnd);
                break;
            case EVENT_OBJECT_UNCLOAKED:
                if (!_seen.Contains(hwnd)) Opened(hwnd); // Store apps are shown covered up, and uncovered when they're ready
                break;
            case EVENT_SYSTEM_FOREGROUND:
                Focused(hwnd);
                break;
        }
    }

    private void Opened(IntPtr hwnd)
    {
        var style = AppSettings.Current.WindowOpening;
        if (_slides.Any(s => s.Hwnd == hwnd)) return;
        if (WhyNot(hwnd, out var rect) is { } reason)
        {
            // Covered up for now: its turn comes when it's uncovered.
            if (reason != "cloaked") _seen.Add(hwnd);
            if (Debug && reason != "small") Log.Error($"[motion] {hwnd:X} not opened: {reason}");
            return;
        }
        _seen.Add(hwnd);
        _opened[hwnd] = Stopwatch.GetTimestamp();
        if (style == WindowOpening.Windows || !Theme.Motion.Enabled || IsSnapped(hwnd)) return;
        if (Debug) Log.Error($"[motion] {hwnd:X} opens with {style} at {rect.Left},{rect.Top} {rect.Right - rect.Left}×{rect.Bottom - rect.Top}");
        // A window that fills the screen has further edges to give away, and maybe another monitor beside it.
        _slides.Add(new Slide(hwnd, rect, style, GetDpiForWindow(hwnd) / 96.0 * (IsZoomed(hwnd) ? 0.5 : 1)));
        Step(); // at once, before the window has been seen at home
    }

    private void Focused(IntPtr hwnd)
    {
        var style = AppSettings.Current.WindowFocus;
        if (WhyNot(hwnd, out var rect) is not null) return; // a menu, Start, the desktop: the window before still counts as in front
        if (!_seen.Contains(hwnd)) Opened(hwnd); // in front before word came that it's there at all
        if (hwnd == _front) return;
        _front = hwnd;
        if (_landing is not null) EndLanding();
        // One that's opening or coming back up is moving already.
        if (style == WindowFocus.Windows || !Theme.Motion.Enabled || _minimised.Contains(hwnd) || Recently(_opened, hwnd, JustOpened) || Recently(_restored, hwnd, JustRestored)) return;
        // Clicked into: the eye is on what's under the cursor, which should stay put.
        if (ButtonDown() && GetCursorPos(out var p) && p.X >= rect.Left && p.X < rect.Right && p.Y >= rect.Top && p.Y < rect.Bottom) return;

        // The rectangle Windows gives includes a clear border for resizing; the copy is of what can be seen.
        if (DwmGetWindowAttribute(hwnd, DWMWA_EXTENDED_FRAME_BOUNDS, out RECT frame, Marshal.SizeOf<RECT>()) != 0) frame = rect;
        bool fills = IsZoomed(hwnd);
        if (LiveCopy.Of(hwnd, rounded: !fills) is not { } copy) return;
        int w = frame.Right - frame.Left, h = frame.Bottom - frame.Top;
        var inset = copy.Size.Width >= rect.Right - rect.Left ? (frame.Left - rect.Left, frame.Top - rect.Top) : (0, 0);
        if (Debug) Log.Error($"[motion] {hwnd:X} focused with {style}: frame {w}×{h}, window {rect.Right - rect.Left}×{rect.Bottom - rect.Top}, picture {copy.Size}");
        if (copy.Size.Width < w || copy.Size.Height < h)
        {
            copy.Dispose(); // a picture of something else than what's on screen
            return;
        }
        IntPtr above = GetWindow(hwnd, GW_HWNDPREV);
        _landing = new Landing(hwnd, copy, frame, inset, fills, style, above == IntPtr.Zero ? HWND_TOP : above);
        Step();
    }

    private static bool Recently(Dictionary<IntPtr, long> when, IntPtr hwnd, TimeSpan within) =>
        when.TryGetValue(hwnd, out long at) && Stopwatch.GetElapsedTime(at) < within;

    /// <summary>Why a window is left alone, or null for an ordinary app window.</summary>
    private static string? WhyNot(IntPtr hwnd, out RECT rect)
    {
        rect = default;
        long style = GetWindowLongPtr(hwnd, GWL_STYLE).ToInt64(), ex = GetWindowLongPtr(hwnd, GWL_EXSTYLE).ToInt64();
        if ((ex & (WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE)) != 0 || (style & WS_CHILD) != 0) return "not an app window";
        if ((style & WS_CAPTION) != WS_CAPTION && (style & WS_THICKFRAME) == 0) return "without a frame"; // splash screens, menus, notices
        if (GetWindow(hwnd, GW_OWNER) != IntPtr.Zero) return "belongs to another window";
        if (!GetWindowRect(hwnd, out rect) || rect.Right - rect.Left < 160 || rect.Bottom - rect.Top < 100) return "small";
        if (!IsWindowVisible(hwnd) || IsIconic(hwnd)) return "hidden";
        if (DwmGetWindowAttribute(hwnd, DWMWA_CLOAKED, out int cloaked, sizeof(int)) == 0 && cloaked != 0) return "cloaked";
        var name = new char[64];
        string cls = new(name, 0, GetClassName(hwnd, name, name.Length));
        if (cls is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "Windows.UI.Core.CoreWindow" or "XamlExplorerHostIslandWindow" or "ForegroundStaging") return "part of Windows";
        // A game or a video: full screen without a title bar.
        if ((style & WS_CAPTION) != WS_CAPTION && Covers(hwnd, rect)) return "full screen";
        if (IsHungAppWindow(hwnd)) return "not answering";
        return null;
    }

    private static bool Covers(IntPtr hwnd, RECT r)
    {
        var info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        GetMonitorInfo(MonitorFromWindow(hwnd, 2), ref info);
        var m = info.rcMonitor;
        return r.Left <= m.Left && r.Top <= m.Top && r.Right >= m.Right && r.Bottom >= m.Bottom;
    }

    // Moving a window that Windows has snapped to a side would pull it out of its place.
    private static bool IsSnapped(IntPtr hwnd)
    {
        try { return IsWindowArranged(hwnd); }
        catch (EntryPointNotFoundException) { return false; }
    }

    // ---- One frame ----

    private void Step()
    {
        for (int i = _slides.Count - 1; i >= 0; i--)
            if (!Move(_slides[i])) _slides.RemoveAt(i);
        if (_landing is { } landing && !Land(landing)) EndLanding();
    }

    /// <summary>Returns whether it still has some way to go.</summary>
    private static bool Move(Slide slide)
    {
        if (!IsWindow(slide.Hwnd) || !IsWindowVisible(slide.Hwnd) || IsIconic(slide.Hwnd) || !GetWindowRect(slide.Hwnd, out var now)) return false;
        if (!slide.Puts.Contains((now.Left, now.Top)))
        {
            // Not from here. If it's somewhere else altogether, the app chose a place for itself just after opening, as many
            // do, and it stays there. Near by, it only came out differently from what was asked.
            double far = 130 * slide.Scale;
            if (Math.Abs(now.Left - slide.Home.Left) <= far && Math.Abs(now.Top - slide.Home.Top) <= far) PutHome(slide);
            return false;
        }
        double time = slide.Clock.Elapsed.TotalMilliseconds / MotionPath.OpeningMs(slide.Style);
        if (time >= 1 || ButtonDown() && GetForegroundWindow() == slide.Hwnd)
        {
            PutHome(slide);
            return false;
        }
        var (x, y) = MotionPath.Opening(slide.Style, time);
        return PutAt(slide, slide.Home.Left + (int)Math.Round(x * slide.Scale), slide.Home.Top + (int)Math.Round(y * slide.Scale));
    }

    private static void PutHome(Slide slide) => PutAt(slide, slide.Home.Left, slide.Home.Top);

    // Fails for a program running as administrator, which this one may not touch: that window just opens as usual.
    private static bool PutAt(Slide slide, int x, int y)
    {
        if (slide.Puts[^1] == (x, y)) return true;
        slide.Puts.Add((x, y));
        return SetWindowPos(slide.Hwnd, IntPtr.Zero, x, y, 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_NOOWNERZORDER | SWP_ASYNCWINDOWPOS);
    }

    private static bool Land(Landing l)
    {
        double time = l.Clock.Elapsed.TotalMilliseconds / MotionPath.FocusMs(l.Style);
        if (time >= 1 || !IsWindowVisible(l.Hwnd) || GetForegroundWindow() != l.Hwnd) return false;
        double size = MotionPath.Focus(l.Style, time);
        int w = l.Frame.Right - l.Frame.Left, h = l.Frame.Bottom - l.Frame.Top;
        var (left, top) = l.Inset;
        if (l.Fills)
        {
            // It fills the screen, so instead of growing past the edges it's looked at from closer by.
            int cutX = (int)Math.Round(w * (1 - 1 / size) / 2), cutY = (int)Math.Round(h * (1 - 1 / size) / 2);
            l.Copy.Place(l.Frame.Left, l.Frame.Top, w, h, (left + cutX, top + cutY, left + w - cutX, top + h - cutY), l.Above);
        }
        else
        {
            int growX = (int)Math.Round(w * (size - 1) / 2), growY = (int)Math.Round(h * (size - 1) / 2);
            l.Copy.Place(l.Frame.Left - growX, l.Frame.Top - growY, w + 2 * growX, h + 2 * growY, (left, top, left + w, top + h), l.Above);
        }
        return true;
    }

    private void EndLanding()
    {
        _landing?.Copy.Dispose();
        _landing = null;
    }

    private static bool ButtonDown() => GetAsyncKeyState(1) < 0 || GetAsyncKeyState(2) < 0;

    // ---- Windows ----

    private delegate void WinEventProc(IntPtr hook, uint evt, IntPtr hwnd, int obj, int child, uint thread, uint time);
    private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr param);

    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] private struct MONITORINFO { public int cbSize; public RECT rcMonitor, rcWork; public uint dwFlags; }
    [StructLayout(LayoutKind.Sequential)] private struct MSG { public IntPtr hwnd; public uint message; public IntPtr wParam, lParam; public uint time; public POINT pt; }

    private const uint EVENT_SYSTEM_FOREGROUND = 0x3, EVENT_SYSTEM_MINIMIZESTART = 0x16, EVENT_SYSTEM_MINIMIZEEND = 0x17,
        EVENT_OBJECT_DESTROY = 0x8001, EVENT_OBJECT_SHOW = 0x8002, EVENT_OBJECT_UNCLOAKED = 0x8018, WINEVENT_SKIPOWNPROCESS = 0x2;
    private const uint WM_NULL = 0, WM_QUIT = 0x12, PM_REMOVE = 1, GA_ROOT = 2, GW_HWNDPREV = 3, GW_OWNER = 4;
    private const int GWL_STYLE = -16, GWL_EXSTYLE = -20, DWMWA_EXTENDED_FRAME_BOUNDS = 9, DWMWA_CLOAKED = 14;
    private const long WS_CHILD = 0x40000000, WS_CAPTION = 0x00C00000, WS_THICKFRAME = 0x00040000, WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000;
    private const uint SWP_NOSIZE = 0x1, SWP_NOZORDER = 0x4, SWP_NOACTIVATE = 0x10, SWP_NOOWNERZORDER = 0x200, SWP_ASYNCWINDOWPOS = 0x4000;
    private static readonly IntPtr HWND_TOP = IntPtr.Zero;

    [DllImport("user32.dll")] private static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr module, WinEventProc proc, uint pid, uint thread, uint flags);
    [DllImport("user32.dll")] private static extern bool UnhookWinEvent(IntPtr hook);
    [DllImport("user32.dll")] private static extern int GetMessage(out MSG msg, IntPtr hwnd, uint min, uint max);
    [DllImport("user32.dll")] private static extern bool PeekMessage(out MSG msg, IntPtr hwnd, uint min, uint max, uint remove);
    [DllImport("user32.dll")] private static extern IntPtr DispatchMessage(ref MSG msg);
    [DllImport("user32.dll")] private static extern bool PostThreadMessage(uint thread, uint msg, IntPtr wParam, IntPtr lParam);
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc proc, IntPtr param);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr hwnd, uint flags);
    [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr hwnd, uint which);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int index);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hwnd, [Out] char[] name, int max);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out POINT p);
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool IsZoomed(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool IsWindowArranged(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool IsHungAppWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
    [DllImport("user32.dll")] private static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFO info);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("dwmapi.dll")] private static extern int DwmFlush();
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attr, out RECT value, int size);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attr, out int value, int size);
}
