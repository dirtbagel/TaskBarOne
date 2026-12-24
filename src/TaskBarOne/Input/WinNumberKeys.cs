using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace TaskBarOne.Input;

/// <summary>
/// Win+1…9 (and Win+0 for the 10th) open or switch to the app in that position on the main bar;
/// Win+Shift+number opens a new window. Explorer still owns these keys for its hidden taskbar, whose order
/// no longer matches ours, so they're taken with a low-level keyboard hook before Explorer sees them.
/// The same hook reports a lone Win tap (the Start menu), so bars can come up over fullscreen apps.
/// </summary>
internal sealed class WinNumberKeys : IDisposable
{
    private readonly Action<int, bool> _onPressed;
    private readonly Action _onStartKey;
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
    private readonly LowLevelKeyboardProc _proc; // keep the delegate alive while the hook exists
    private IntPtr _hook;
    private uint _threadId;
    // Touched only on the hook's thread.
    private readonly HashSet<int> _swallowedDown = new();
    private bool _winHeld, _winCombo; // a Win press with no other key in between opens Start

    /// <param name="onPressed">Position (0-based) and whether Shift was held.</param>
    /// <param name="onStartKey">The Win key was tapped on its own, which opens the Start menu.</param>
    public WinNumberKeys(Action<int, bool> onPressed, Action onStartKey)
    {
        _onPressed = onPressed;
        _onStartKey = onStartKey;
        _proc = HookProc;

        // The hook gets its own thread. On the UI thread every key press in every app waited for the bar's
        // rendering and layout, and Windows silently removes a low-level hook that is too slow to answer.
        var ready = new ManualResetEventSlim(); // not disposed: the thread may still set it after a timed-out wait
        var thread = new Thread(() =>
        {
            _threadId = GetCurrentThreadId();
            using (var module = Process.GetCurrentProcess().MainModule!)
                _hook = SetWindowsHookEx(WH_KEYBOARD_LL, _proc, GetModuleHandle(module.ModuleName), 0);
            ready.Set();
            if (_hook == IntPtr.Zero)
            {
                Log.Error("Couldn't install the Win+number keyboard hook");
                return;
            }
            // Low-level hooks are called from within this thread's message loop.
            while (GetMessage(out _, IntPtr.Zero, 0, 0) > 0) { }
            UnhookWindowsHookEx(_hook);
        })
        {
            IsBackground = true,
            Name = "Keyboard hook",
            Priority = ThreadPriority.AboveNormal,
        };
        thread.Start();
        ready.Wait(TimeSpan.FromSeconds(2));
    }

    public void Dispose()
    {
        if (_threadId != 0) PostThreadMessage(_threadId, WM_QUIT, IntPtr.Zero, IntPtr.Zero);
    }

    // Runs for every key press system-wide, so it must stay tiny and never block.
    private IntPtr HookProc(int code, IntPtr wParam, IntPtr lParam)
    {
        if (code >= 0)
        {
            var info = Marshal.PtrToStructure<KBDLLHOOKSTRUCT>(lParam);
            int msg = wParam.ToInt32();
            int vk = (int)info.vkCode;

            bool down = msg == WM_KEYDOWN || msg == WM_SYSKEYDOWN;
            if (vk is VK_LWIN or VK_RWIN)
            {
                if (down && !_winHeld) (_winHeld, _winCombo) = (true, false);
                else if (!down && _winHeld)
                {
                    _winHeld = false;
                    if (!_winCombo) _dispatcher.BeginInvoke(_onStartKey);
                }
            }
            else if (down && _winHeld) _winCombo = true;

            // Injected keys count too (AutoHotkey, remote desktop…); the dummy key below isn't a digit.
            if (vk is >= VK_0 and <= VK_9)
            {
                if ((msg == WM_KEYDOWN || msg == WM_SYSKEYDOWN) && (IsDown(VK_LWIN) || IsDown(VK_RWIN))
                    && !IsDown(VK_CONTROL) && !IsDown(VK_MENU))
                {
                    int index = vk == VK_0 ? 9 : vk - VK_1;
                    bool shift = IsDown(VK_SHIFT);
                    _swallowedDown.Add(vk);
                    // A dummy key between Win down and up stops the Start menu opening when Win is released.
                    SendDummyKey();
                    _dispatcher.BeginInvoke(() => _onPressed(index, shift));
                    return (IntPtr)1;
                }

                if ((msg == WM_KEYUP || msg == WM_SYSKEYUP) && _swallowedDown.Remove(vk))
                    return (IntPtr)1;
            }
        }
        return CallNextHookEx(_hook, code, wParam, lParam);
    }

    /// <summary>
    /// Windows only lets the app that has the keyboard hand focus to another window. Key presses taken by
    /// the hook still belong to the foreground app, so borrow its input queue while switching windows.
    /// </summary>
    public static void WithForegroundRights(Action action)
    {
        // A zero-distance mouse move from this process counts as our input, which lifts the foreground lock.
        var nudge = new[] { new INPUT { type = INPUT_MOUSE } };
        SendInput(1, nudge, Marshal.SizeOf<INPUT>());

        uint fgThread = GetWindowThreadProcessId(GetForegroundWindow(), out _);
        uint myThread = GetCurrentThreadId();
        bool attached = fgThread != 0 && fgThread != myThread && AttachThreadInput(myThread, fgThread, true);
        try
        {
            action();
        }
        finally
        {
            if (attached) AttachThreadInput(myThread, fgThread, false);
        }
    }

    /// <summary>Presses Win+X, which opens Windows' own menu of system tools.</summary>
    public static void PressWinX()
    {
        static INPUT Key(ushort vk, uint flags = 0) => new() { type = INPUT_KEYBOARD, ki = new KEYBDINPUT { wVk = vk, dwFlags = flags } };
        var keys = new[] { Key(VK_LWIN), Key(VK_X), Key(VK_X, KEYEVENTF_KEYUP), Key(VK_LWIN, KEYEVENTF_KEYUP) };
        SendInput((uint)keys.Length, keys, Marshal.SizeOf<INPUT>());
    }

    private static bool IsDown(int vk) => (GetAsyncKeyState(vk) & 0x8000) != 0;

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    [DllImport("user32.dll")]
    private static extern bool AttachThreadInput(uint attach, uint attachTo, bool doAttach);

    private static void SendDummyKey()
    {
        var inputs = new[]
        {
            new INPUT { type = INPUT_KEYBOARD, ki = new KEYBDINPUT { wVk = VK_DUMMY } },
            new INPUT { type = INPUT_KEYBOARD, ki = new KEYBDINPUT { wVk = VK_DUMMY, dwFlags = KEYEVENTF_KEYUP } },
        };
        SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<INPUT>());
    }

    private const int WH_KEYBOARD_LL = 13;
    private const uint WM_QUIT = 0x12;

    [StructLayout(LayoutKind.Sequential)]
    private struct MSG
    {
        public IntPtr hwnd;
        public uint message;
        public IntPtr wParam, lParam;
        public uint time;
        public int x, y;
    }

    [DllImport("user32.dll")]
    private static extern int GetMessage(out MSG msg, IntPtr hwnd, uint min, uint max);

    [DllImport("user32.dll")]
    private static extern bool PostThreadMessage(uint thread, uint msg, IntPtr wParam, IntPtr lParam);
    private const int WM_KEYDOWN = 0x100, WM_KEYUP = 0x101, WM_SYSKEYDOWN = 0x104, WM_SYSKEYUP = 0x105;
    private const int VK_0 = 0x30, VK_1 = 0x31, VK_9 = 0x39;
    private const int VK_SHIFT = 0x10, VK_CONTROL = 0x11, VK_MENU = 0x12, VK_LWIN = 0x5B, VK_RWIN = 0x5C;
    private const ushort VK_X = 0x58;
    private const ushort VK_DUMMY = 0xE8; // unassigned
    private const uint INPUT_MOUSE = 0, INPUT_KEYBOARD = 1, KEYEVENTF_KEYUP = 0x2;

    private delegate IntPtr LowLevelKeyboardProc(int code, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    private struct KBDLLHOOKSTRUCT { public uint vkCode, scanCode, flags, time; public IntPtr dwExtraInfo; }

    [StructLayout(LayoutKind.Sequential)]
    private struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public IntPtr dwExtraInfo; }

    // INPUT's union is sized by MOUSEINPUT (the largest member); pad so SendInput sees the right size.
    [StructLayout(LayoutKind.Sequential)]
    private struct INPUT
    {
        public uint type;
        public KEYBDINPUT ki;
        private readonly long _pad1;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelKeyboardProc fn, IntPtr hMod, uint threadId);

    [DllImport("user32.dll")]
    private static extern bool UnhookWindowsHookEx(IntPtr hook);

    [DllImport("user32.dll")]
    private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vk);

    [DllImport("user32.dll")]
    private static extern uint SendInput(uint count, INPUT[] inputs, int size);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetModuleHandle(string name);
}
