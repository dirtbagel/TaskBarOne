using System.Collections.Specialized;
using System.Reflection;
using System.Runtime.InteropServices;
using ManagedShell;
using static ManagedShell.Interop.NativeMethods;
using ManagedShell.WindowsTray;

namespace TaskBarOne.Tray;

/// <summary>
/// Some apps re-send their tray icon unchanged every second or so (Logitech G HUB does, Steam re-sends its
/// tooltip). ManagedShell builds a new image for each one, and a shown icon then repaints the bar. This sits in
/// front of ManagedShell's tray handler and drops a modify that changes nothing: same tooltip, same icon pixels,
/// same flags. Anything it doesn't fully understand (balloons, new icons, deletes) goes straight through.
/// </summary>
internal static class TrayRepeatFilter
{
    private const uint NimModify = 1, NimDelete = 2;
    private const NIF Comparable = NIF.MESSAGE | NIF.ICON | NIF.TIP | NIF.STATE | NIF.GUID | NIF.SHOWTIP;

    private sealed class Last
    {
        public uint CallbackMessage;
        public int IconHash;
        public string? Tip;
        public int State, StateMask;
    }

    private static readonly Dictionary<(IntPtr, uint, Guid), Last> Icons = new();
    private static readonly bool Debug = Environment.GetEnvironmentVariable("TASKBARONE_DEBUG_WINDOWS") == "1";
    private static int _dropped;

    public static void Install(ShellManager shell)
    {
        try
        {
            var field = typeof(TrayService).GetField("trayDelegate", BindingFlags.NonPublic | BindingFlags.Instance);
            if (field?.GetValue(shell.TrayService) is not SystrayDelegate inner)
            {
                Log.Error("TrayRepeatFilter: TrayService.trayDelegate not found, tray updates aren't filtered");
                return;
            }
            field.SetValue(shell.TrayService, (SystrayDelegate)((msg, data) => Filter(msg, data, inner)));
            // ManagedShell can drop an icon on its own (its window died); then a later modify must re-add it.
            shell.NotificationArea.TrayIcons.CollectionChanged += (_, e) =>
            {
                if (e.Action != NotifyCollectionChangedAction.Add) Icons.Clear();
            };
        }
        catch (Exception ex)
        {
            Log.Error("TrayRepeatFilter: couldn't install", ex);
        }
    }

    private static bool Filter(uint msg, SafeNotifyIconData data, SystrayDelegate inner)
    {
        var key = (data.hWnd, data.uID, (data.uFlags & NIF.GUID) != 0 ? data.guidItem : Guid.Empty);
        if (msg == NimDelete)
        {
            Icons.Remove(key);
            return inner(msg, data);
        }
        if (msg != NimModify || (data.uFlags & ~Comparable) != 0)
            return inner(msg, data);

        int iconHash = (data.uFlags & NIF.ICON) != 0 ? HashIcon(data.hIcon) : 0;
        if (Icons.TryGetValue(key, out var last) && IsRepeat(data, iconHash, last))
        {
            if (Debug && ++_dropped % 50 == 0) Log.Error($"[tray] {_dropped} unchanged updates skipped, last from '{data.szTip}'");
            return true;
        }

        bool handled = inner(msg, data);
        if (handled)
        {
            last ??= Icons[key] = new Last();
            if ((data.uFlags & NIF.MESSAGE) != 0) last.CallbackMessage = data.uCallbackMessage;
            if ((data.uFlags & NIF.ICON) != 0) last.IconHash = iconHash;
            if ((data.uFlags & NIF.TIP) != 0) last.Tip = data.szTip;
            if ((data.uFlags & NIF.STATE) != 0) (last.State, last.StateMask) = (data.dwState, data.dwStateMask);
        }
        return handled;
    }

    // Each field the message carries must match what was last applied; a field never seen counts as a change.
    private static bool IsRepeat(SafeNotifyIconData d, int iconHash, Last last) =>
        ((d.uFlags & NIF.MESSAGE) == 0 || d.uCallbackMessage == last.CallbackMessage) &&
        ((d.uFlags & NIF.ICON) == 0 || (iconHash != 0 && iconHash == last.IconHash)) &&
        ((d.uFlags & NIF.TIP) == 0 || (last.Tip is not null && d.szTip == last.Tip)) &&
        ((d.uFlags & NIF.STATE) == 0 || (d.dwState == last.State && d.dwStateMask == last.StateMask));

    /// <summary>A hash of the icon's colour and mask pixels; 0 if they can't be read.</summary>
    private static int HashIcon(IntPtr hIcon)
    {
        if (hIcon == IntPtr.Zero || !GetIconInfo(hIcon, out var info)) return 0;
        try
        {
            var hash = new HashCode();
            return AddBits(ref hash, info.hbmColor) | AddBits(ref hash, info.hbmMask) ? hash.ToHashCode() | 1 : 0;
        }
        finally
        {
            if (info.hbmColor != IntPtr.Zero) DeleteObject(info.hbmColor);
            if (info.hbmMask != IntPtr.Zero) DeleteObject(info.hbmMask);
        }
    }

    private static bool AddBits(ref HashCode hash, IntPtr hbm)
    {
        if (hbm == IntPtr.Zero || GetObject(hbm, Marshal.SizeOf<BITMAP>(), out var bm) == 0) return false;
        int size = bm.bmWidthBytes * bm.bmHeight;
        if (size <= 0 || size > 1 << 20) return false;
        var bits = new byte[size];
        if (GetBitmapBits(hbm, size, bits) != size) return false;
        hash.Add(bm.bmWidth);
        hash.Add(bm.bmHeight);
        hash.AddBytes(bits);
        return true;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ICONINFO
    {
        public bool fIcon;
        public int xHotspot, yHotspot;
        public IntPtr hbmMask, hbmColor;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAP
    {
        public int bmType, bmWidth, bmHeight, bmWidthBytes;
        public ushort bmPlanes, bmBitsPixel;
        public IntPtr bmBits;
    }

    [DllImport("user32.dll")]
    private static extern bool GetIconInfo(IntPtr hIcon, out ICONINFO info);

    [DllImport("gdi32.dll")]
    private static extern int GetObject(IntPtr h, int size, out BITMAP bm);

    [DllImport("gdi32.dll")]
    private static extern int GetBitmapBits(IntPtr hbm, int size, byte[] bits);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr h);
}
