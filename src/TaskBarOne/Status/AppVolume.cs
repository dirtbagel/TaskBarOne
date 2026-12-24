using System.Runtime.InteropServices;
using System.Text;
using ManagedShell.WindowsTasks;
using static TaskBarOne.Status.VolumeStatus;

namespace TaskBarOne.Status;

/// <summary>
/// One app's place in Windows' volume mixer. Windows remembers the level for the app, so nothing is saved here. It's looked
/// up each time a menu opens and dropped with it.
/// </summary>
internal sealed class AppVolume
{
    private readonly List<ISimpleAudioVolume> _sessions;

    private AppVolume(List<ISimpleAudioVolume> sessions)
    {
        _sessions = sessions;
        _sessions[0].GetMasterVolume(out float level);
        Level = level;
        IsMuted = _sessions.All(s => { s.GetMute(out bool muted); return muted; });
    }

    /// <summary>0 to 1, of the volume the whole computer is at.</summary>
    public float Level { get; private set; }
    public bool IsMuted { get; private set; }

    public void Set(float level)
    {
        Level = Math.Clamp(level, 0, 1);
        ForEach(s => { var ctx = Guid.Empty; s.SetMasterVolume(Level, ref ctx); });
    }

    public void Mute(bool muted)
    {
        IsMuted = muted;
        ForEach(s => { var ctx = Guid.Empty; s.SetMute(muted, ref ctx); });
    }

    // A tab or a call can end while the menu is open; the rest still count.
    private void ForEach(Action<ISimpleAudioVolume> act)
    {
        foreach (var session in _sessions)
        {
            try { act(session); }
            catch (COMException) { }
        }
    }

    /// <summary>The app these windows belong to, on every output it plays through; null if it isn't in the mixer.</summary>
    public static AppVolume? Of(IReadOnlyCollection<ApplicationWindow> windows)
    {
        if (windows.Count == 0) return null;
        try
        {
            // A Store app's window belongs to a host, and the app itself is behind the window inside it.
            var pids = windows.SelectMany(w => new[] { PidOf(w.Handle), w.IsUWP ? PidOf(FindWindowEx(w.Handle, IntPtr.Zero, "Windows.UI.Core.CoreWindow", null)) : 0 })
                .Where(p => p != 0).ToHashSet();
            var paths = windows.Select(w => w.WinFileName ?? "").Where(p => p.Length > 0).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var parents = new Lazy<Dictionary<uint, uint>>(Parents);
            var found = new List<ISimpleAudioVolume>();
            foreach (var (pid, session) in Sessions())
                if (AudioMatch.Owns(pid, PathOf(pid), Ancestors(pid, parents), pids, paths)) found.Add(session);
            return found.Count > 0 ? new AppVolume(found) : null;
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException)
        {
            Log.Error("Couldn't read the volume mixer", ex);
            return null;
        }
    }

    private static IEnumerable<(uint Pid, ISimpleAudioVolume Session)> Sessions()
    {
        var enumerator = (IMMDeviceEnumerator)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E"))!)!;
        enumerator.EnumAudioEndpoints(EDataFlow.Render, DEVICE_STATE_ACTIVE, out var devices);
        devices.GetCount(out uint outputs);
        for (uint d = 0; d < outputs; d++)
        {
            IAudioSessionEnumerator sessions;
            int count;
            try
            {
                devices.Item(d, out var device);
                var iid = typeof(IAudioSessionManager2).GUID;
                device.Activate(ref iid, 23, IntPtr.Zero, out object manager);
                ((IAudioSessionManager2)manager).GetSessionEnumerator(out sessions);
                sessions.GetCount(out count);
            }
            catch (COMException) { continue; } // an output that went away just now

            for (int i = 0; i < count; i++)
            {
                if (sessions.GetSession(i, out var control) != 0 || control is not IAudioSessionControl2 session) continue;
                if (session.GetState(out int state) != 0 || state == AudioSessionStateExpired) continue;
                if (session.IsSystemSoundsSession() == 0) continue; // S_OK means it is
                session.GetProcessId(out uint pid); // also answers for a session several processes share
                if (pid != 0 && session is ISimpleAudioVolume volume) yield return (pid, volume);
            }
        }
    }

    // ---- Who started whom ----

    private static IEnumerable<uint> Ancestors(uint pid, Lazy<Dictionary<uint, uint>> parents)
    {
        for (int i = 0; i < 5 && parents.Value.TryGetValue(pid, out uint parent) && parent != 0; i++) yield return pid = parent;
    }

    private static Dictionary<uint, uint> Parents()
    {
        var parents = new Dictionary<uint, uint>();
        IntPtr snapshot = CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS, 0);
        if (snapshot == new IntPtr(-1)) return parents;
        var entry = new PROCESSENTRY32 { dwSize = (uint)Marshal.SizeOf<PROCESSENTRY32>() };
        for (bool more = Process32First(snapshot, ref entry); more; more = Process32Next(snapshot, ref entry))
            parents[entry.th32ProcessID] = entry.th32ParentProcessID;
        CloseHandle(snapshot);
        return parents;
    }

    private static uint PidOf(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return 0;
        GetWindowThreadProcessId(hwnd, out uint pid);
        return pid;
    }

    private static string PathOf(uint pid)
    {
        IntPtr process = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (process == IntPtr.Zero) return "";
        var path = new StringBuilder(1024);
        int length = path.Capacity;
        bool ok = QueryFullProcessImageName(process, 0, path, ref length);
        CloseHandle(process);
        return ok ? path.ToString() : "";
    }

    private const int DEVICE_STATE_ACTIVE = 1, AudioSessionStateExpired = 2;
    private const uint TH32CS_SNAPPROCESS = 2, PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;

    [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionManager2
    {
        void GetAudioSessionControl(IntPtr sessionGuid, int flags, out IntPtr control);
        void GetSimpleAudioVolume(IntPtr sessionGuid, int flags, out IntPtr volume);
        void GetSessionEnumerator(out IAudioSessionEnumerator sessions);
    }

    [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionEnumerator
    {
        void GetCount(out int count);
        [PreserveSig] int GetSession(int index, [MarshalAs(UnmanagedType.IUnknown)] out object session);
    }

    [ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionControl2
    {
        [PreserveSig] int GetState(out int state);
        void GetDisplayName(out IntPtr name);
        void SetDisplayName(IntPtr name, ref Guid eventContext);
        void GetIconPath(out IntPtr path);
        void SetIconPath(IntPtr path, ref Guid eventContext);
        void GetGroupingParam(out Guid grouping);
        void SetGroupingParam(ref Guid grouping, ref Guid eventContext);
        void RegisterAudioSessionNotification(IntPtr events);
        void UnregisterAudioSessionNotification(IntPtr events);
        void GetSessionIdentifier(out IntPtr id);
        void GetSessionInstanceIdentifier(out IntPtr id);
        [PreserveSig] int GetProcessId(out uint pid);
        [PreserveSig] int IsSystemSoundsSession();
        void SetDuckingPreference(bool optOut);
    }

    [ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ISimpleAudioVolume
    {
        void SetMasterVolume(float level, ref Guid eventContext);
        void GetMasterVolume(out float level);
        void SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid eventContext);
        void GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct PROCESSENTRY32
    {
        public uint dwSize, cntUsage, th32ProcessID;
        public IntPtr th32DefaultHeapID;
        public uint th32ModuleID, cntThreads, th32ParentProcessID;
        public int pcPriClassBase;
        public uint dwFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szExeFile;
    }

    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string? title);
    [DllImport("kernel32.dll")] private static extern IntPtr CreateToolhelp32Snapshot(uint flags, uint pid);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "Process32FirstW")] private static extern bool Process32First(IntPtr snapshot, ref PROCESSENTRY32 entry);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "Process32NextW")] private static extern bool Process32Next(IntPtr snapshot, ref PROCESSENTRY32 entry);
    [DllImport("kernel32.dll")] private static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "QueryFullProcessImageNameW")] private static extern bool QueryFullProcessImageName(IntPtr process, uint flags, StringBuilder path, ref int length);
}
