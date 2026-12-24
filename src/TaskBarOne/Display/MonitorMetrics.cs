using System.Runtime.InteropServices;
using ManagedShell.AppBar;
using Microsoft.Win32;

namespace TaskBarOne.Display;

/// <summary>Per-monitor scaling and physical size, for giving every bar the same real-world height.</summary>
internal static class MonitorMetrics
{
    /// <summary>The design height of the bar in DIPs at scale 1.</summary>
    public const double BaseHeight = 48;

    /// <summary>Windows' display scaling for a monitor (1.0 = 100 %).</summary>
    public static double DpiScale(IntPtr hmonitor) =>
        GetDpiForMonitor(hmonitor, MDT_EFFECTIVE_DPI, out uint dpi, out _) == 0 ? dpi / 96.0 : 1.0;

    /// <summary>Physical pixels per millimetre, from the monitor's EDID; null when it doesn't say.</summary>
    public static double? PixelsPerMm(AppBarScreen screen)
    {
        if (PhysicalSizeMm(screen.DeviceName) is not var (wMm, hMm)) return null;

        // Compare long side with long side so rotated monitors work.
        double longPx = Math.Max(screen.Bounds.Width, screen.Bounds.Height);
        double ppm = longPx / Math.Max(wMm, hMm);
        return ppm is > 1 and < 20 ? ppm : null; // reject obviously bogus EDIDs
    }

    /// <summary>
    /// How much to scale each bar's content so all bars are as tall, physically, as the main display's
    /// standard bar. 1.0 when sizes are unknown or matching is off.
    /// </summary>
    public static Dictionary<AppBarScreen, double> ContentScales(IReadOnlyList<AppBarScreen> screens, bool matchPhysical)
    {
        var scales = screens.ToDictionary(s => s, _ => 1.0);
        if (!matchPhysical) return scales;

        var primary = screens.FirstOrDefault(s => s.Primary);
        if (primary is null || PixelsPerMm(primary) is not { } primaryPpm) return scales;

        double barMm = BaseHeight * DpiScale(primary.HMonitor) / primaryPpm;
        foreach (var screen in screens)
        {
            if (screen == primary || PixelsPerMm(screen) is not { } ppm) continue;
            double barPx = barMm * ppm;
            scales[screen] = barPx / DpiScale(screen.HMonitor) / BaseHeight;
        }
        return scales;
    }

    /// <summary>
    /// A name for a monitor that stays the same when screens are unplugged and plugged back in: which screen it is and
    /// which socket it's on. Windows' own "\\.\DISPLAY1" is only a number, and can pass to another screen.
    /// </summary>
    public static string StableId(string deviceName) => InterfaceName(deviceName) ?? deviceName;

    // \\?\DISPLAY#GBT270D#5&2b0e…&UID4353#{e6f07b5f-…}
    private static string? InterfaceName(string deviceName)
    {
        var dd = new DISPLAY_DEVICE { cb = Marshal.SizeOf<DISPLAY_DEVICE>() };
        return EnumDisplayDevices(deviceName, 0, ref dd, EDD_GET_DEVICE_INTERFACE_NAME) && dd.DeviceID is { Length: > 0 } id ? id : null;
    }

    // EDID detailed timing descriptor #1 (offset 54) holds the image size in mm at bytes 12–14;
    // the basic block (bytes 21–22) has it in whole cm as a fallback.
    private static (int W, int H)? PhysicalSizeMm(string deviceName)
    {
        try
        {
            if (InterfaceName(deviceName)?.Split('#') is not { Length: >= 3 } parts) return null;

            using var key = Registry.LocalMachine.OpenSubKey(
                $@"SYSTEM\CurrentControlSet\Enum\DISPLAY\{parts[1]}\{parts[2]}\Device Parameters");
            if (key?.GetValue("EDID") is not byte[] edid || edid.Length < 128) return null;

            int w = edid[66] | ((edid[68] & 0xF0) << 4);
            int h = edid[67] | ((edid[68] & 0x0F) << 8);
            if (w > 0 && h > 0) return (w, h);
            if (edid[21] > 0 && edid[22] > 0) return (edid[21] * 10, edid[22] * 10);
        }
        catch (Exception ex)
        {
            Log.Error($"Couldn't read the EDID for {deviceName}", ex);
        }
        return null;
    }

    private const int MDT_EFFECTIVE_DPI = 0;
    private const uint EDD_GET_DEVICE_INTERFACE_NAME = 1;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DISPLAY_DEVICE
    {
        public int cb;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceString;
        public int StateFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceID;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceKey;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool EnumDisplayDevices(string device, uint index, ref DISPLAY_DEVICE dd, uint flags);

    [DllImport("shcore.dll")]
    private static extern int GetDpiForMonitor(IntPtr hmonitor, int dpiType, out uint dpiX, out uint dpiY);
}
