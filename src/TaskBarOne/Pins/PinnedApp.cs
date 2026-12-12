using System.Diagnostics;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Windows.Media;
using ManagedShell.Common.Helpers;
using ManagedShell.WindowsTasks;
using TaskBarOne.Shell;
using TaskBarOne.Tasks;

namespace TaskBarOne.Pins;

public enum PinKind
{
    /// <summary>A shortcut file (usually one of Windows' own taskbar pins).</summary>
    Shortcut,
    /// <summary>An installed app launched by its AppUserModelID (Store and packaged apps).</summary>
    App,
    /// <summary>A program file pinned from one of its open windows.</summary>
    Program,
}

public sealed partial class PinnedApp
{
    /// <summary>Stable identity: "lnk:&lt;file name&gt;", "app:&lt;aumid&gt;" or "exe:&lt;path&gt;".</summary>
    public string Id { get; set; } = "";
    public PinKind Kind { get; set; }
    public string Name { get; set; } = "";

    /// <summary>Shortcut path or program path; empty for <see cref="PinKind.App"/>.</summary>
    public string Path { get; set; } = "";
    public string Aumid { get; set; } = "";
    public string Target { get; set; } = "";
    public string Arguments { get; set; } = "";

    /// <summary>
    /// Device pixels icons are drawn at (icon size × scaling on the most-scaled bar). Asking the shell
    /// for exactly this lets apps supply their own small artwork instead of a shrunken large icon.
    /// </summary>
    public static int IconPixels { get; set; } = 32;

    private ImageSource? _icon;
    private int _iconPixels;

    [JsonIgnore]
    public ImageSource? Icon
    {
        get
        {
            if (_iconPixels != IconPixels)
            {
                _iconPixels = IconPixels;
                _icon = ShellInterop.GetIcon(ParsingName, IconPixels);
            }
            return _icon;
        }
    }

    [JsonIgnore]
    private string ParsingName => Kind == PinKind.App ? ShellInterop.AppsFolderPath(Aumid) : Path;

    public static PinnedApp FromShortcut(string lnkPath)
    {
        var (target, args, aumid) = ShellInterop.ReadShortcut(lnkPath);
        return new PinnedApp
        {
            Id = "lnk:" + System.IO.Path.GetFileName(lnkPath).ToLowerInvariant(),
            Kind = PinKind.Shortcut,
            Name = System.IO.Path.GetFileNameWithoutExtension(lnkPath),
            Path = lnkPath,
            Target = target,
            Arguments = args,
            Aumid = aumid,
        };
    }

    public static PinnedApp FromAumid(string aumid) => new()
    {
        Id = "app:" + aumid.ToLowerInvariant(),
        Kind = PinKind.App,
        Name = ShellInterop.GetDisplayName(ShellInterop.AppsFolderPath(aumid)) ?? aumid.Split('!').Last(),
        Aumid = aumid,
    };

    /// <summary>Pins the app an open window belongs to.</summary>
    public static PinnedApp FromWindow(ApplicationWindow window, string name)
    {
        string aumid = WindowIdentity.Aumid(window);
        if (WindowIdentity.IsPackaged(window) && aumid.Length > 0)
            return FromAumid(aumid);

        var pin = new PinnedApp
        {
            Id = "exe:" + window.WinFileName.ToLowerInvariant(),
            Kind = PinKind.Program,
            Name = name,
            Path = window.WinFileName,
            Target = window.WinFileName,
            Aumid = aumid,
        };
        pin.UseLauncher();
        return pin;
    }

    /// <summary>
    /// Some apps' windows belong to a helper that can't be started by itself: Steam's are steamwebhelper.exe, deep
    /// inside Steam's folder. Launch the app's own program instead, a same-named .exe in an enclosing folder
    /// (Steam\steam.exe). Target stays the window's program, so its windows still match this pin.
    /// </summary>
    /// <returns>Whether the pin changed.</returns>
    public bool UseLauncher()
    {
        if (Kind != PinKind.Program || FindLauncher(Path) is not { } launcher) return false;
        Path = launcher;
        Name = FileVersionInfo.GetVersionInfo(launcher).FileDescription is { Length: > 0 } description
            ? description : System.IO.Path.GetFileNameWithoutExtension(launcher);
        return true;
    }

    private static string? FindLauncher(string exe)
    {
        for (var dir = Directory.GetParent(exe); dir?.Parent is not null; dir = dir.Parent)
        {
            string candidate = System.IO.Path.Combine(dir.FullName, dir.Name + ".exe");
            if (File.Exists(candidate)) return Same(candidate, exe) ? null : candidate;
        }
        return null;
    }

    public void Launch()
    {
        try
        {
            switch (Kind)
            {
                case PinKind.App:
                    ShellHelper.StartProcess(ShellInterop.AppsFolderPath(Aumid), "", "open", "");
                    break;
                default:
                    ShellHelper.StartProcess(Path, "", "open", "");
                    break;
            }
        }
        catch (Exception ex)
        {
            Log.Error($"Couldn't launch pinned app {Id}", ex);
        }
    }

    /// <summary>Whether an open window belongs to this pinned app.</summary>
    public bool Matches(ApplicationWindow window)
    {
        string aumid = WindowIdentity.Aumid(window);
        string path = window.WinFileName ?? "";

        if (Aumid.Length > 0 && Same(Aumid, aumid)) return true;
        if (path.Length == 0) return false;
        if (Target.Length > 0 && Same(Target, path)) return true;

        // Launcher-style shortcuts, e.g. Discord: "Update.exe --processStart Discord.exe"
        // while the window belongs to ...\Discord\app-1.0.x\Discord.exe.
        if (Target.Length > 0 && ProcessStartArg().Match(Arguments) is { Success: true } m)
        {
            string dir = System.IO.Path.GetDirectoryName(Target) ?? "";
            if (Same(System.IO.Path.GetFileName(path), m.Groups[1].Value)
                && path.StartsWith(dir + "\\", StringComparison.OrdinalIgnoreCase))
                return true;
        }

        // Windows' File Explorer pin has no file target, only this ID.
        if (Same(Aumid, "Microsoft.Windows.Explorer") && Same(System.IO.Path.GetFileName(path), "explorer.exe"))
            return true;

        return false;
    }

    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    [GeneratedRegex("""--processStart\s+"?([^"\s]+)""", RegexOptions.IgnoreCase)]
    private static partial Regex ProcessStartArg();
}
