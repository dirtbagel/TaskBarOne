using System.Runtime.CompilerServices;
using ManagedShell.Common.Helpers;
using ManagedShell.WindowsTasks;

namespace TaskBarOne.Tasks;

/// <summary>Which app a window belongs to.</summary>
internal static class WindowIdentity
{
    private static readonly ConditionalWeakTable<ApplicationWindow, string> AumidCache = new();

    /// <summary>
    /// The window's AppUserModelID. ManagedShell leaves it empty for packaged desktop apps
    /// (Notepad, Terminal…), so fall back to asking Windows for the window's or process's ID.
    /// </summary>
    public static string Aumid(ApplicationWindow window)
    {
        if (!string.IsNullOrEmpty(window.AppUserModelID)) return window.AppUserModelID;

        return AumidCache.GetValue(window, w =>
        {
            try { return ShellHelper.GetAppUserModelIdForHandle(w.Handle) ?? ""; }
            catch { return ""; }
        });
    }

    /// <summary>Store and packaged apps, and web apps: launched and named by ID, since their program says too little.</summary>
    public static bool IsLaunchedById(ApplicationWindow window) =>
        Aumid(window) is { Length: > 0 } aumid && (IsPackaged(window) || Pins.AppMatch.IsWebApp(aumid));

    private static bool IsPackaged(ApplicationWindow window) =>
        window.IsUWP || (window.WinFileName?.Contains(@"\WindowsApps\", StringComparison.OrdinalIgnoreCase) ?? false);

    public static string GroupKey(ApplicationWindow window)
    {
        string aumid = Aumid(window);
        if (aumid.Length > 0) return aumid.ToLowerInvariant();
        if (!string.IsNullOrEmpty(window.WinFileName)) return window.WinFileName.ToLowerInvariant();
        return $"hwnd:{window.Handle}";
    }
}
