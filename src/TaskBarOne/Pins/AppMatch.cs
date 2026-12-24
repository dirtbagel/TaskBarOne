using System.Text.RegularExpressions;

namespace TaskBarOne.Pins;

/// <summary>What's known about an app from a pin: any part may be empty.</summary>
internal readonly record struct AppFacts(string Aumid, string Target, string Arguments);

/// <summary>Decides whether windows and pins belong to the same app. Only text, so the rules can be tested anywhere.</summary>
internal static partial class AppMatch
{
    /// <summary>
    /// A web app installed from Edge or Chrome. Its windows belong to the browser's program, and only the ID tells
    /// them from the browser's own ("MSEdge._crx_abc…").
    /// </summary>
    public static bool IsWebApp(string aumid) => aumid.Contains("_crx_", StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether a window with this ID and program belongs to the pinned app.</summary>
    public static bool Owns(AppFacts pin, string aumid, string path)
    {
        if (pin.Aumid.Length > 0 && Same(pin.Aumid, aumid)) return true;
        // Past here the program decides, which for a web app is the browser.
        if (path.Length == 0 || IsWebApp(aumid) || IsWebApp(pin.Aumid)) return false;
        if (pin.Target.Length > 0 && Same(pin.Target, path)) return true;

        // Launcher-style shortcuts, e.g. Discord: "Update.exe --processStart Discord.exe"
        // while the window belongs to ...\Discord\app-1.0.x\Discord.exe.
        if (pin.Target.Length > 0 && ProcessStartArg().Match(pin.Arguments) is { Success: true } m
            && Same(FileName(path), m.Groups[1].Value)
            && path.StartsWith(pin.Target[..(pin.Target.LastIndexOf('\\') + 1)], StringComparison.OrdinalIgnoreCase))
            return true;

        // Windows' File Explorer pin has no file target, only this ID.
        return Same(pin.Aumid, "Microsoft.Windows.Explorer") && Same(FileName(path), "explorer.exe");
    }

    /// <summary>
    /// Whether two pins open the same app, though made differently: one here from an open window, one in Windows as a
    /// shortcut. A shortcut with arguments of its own (another browser profile, say) is something else, and stays.
    /// </summary>
    public static bool SameApp(AppFacts a, AppFacts b)
    {
        if (a.Aumid.Length > 0 && b.Aumid.Length > 0) return Same(a.Aumid, b.Aumid);
        return IsPlain(a) && IsPlain(b) && (Owns(a, b.Aumid, b.Target) || Owns(b, a.Aumid, a.Target));

        static bool IsPlain(AppFacts pin) => pin.Arguments.Length == 0 || ProcessStartArg().IsMatch(pin.Arguments);
    }

    // Written out, since Path.GetFileName only knows "\" on Windows.
    private static string FileName(string path) => path[(path.LastIndexOf('\\') + 1)..];

    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    [GeneratedRegex("""--processStart\s+"?([^"\s]+)""", RegexOptions.IgnoreCase)]
    private static partial Regex ProcessStartArg();
}
