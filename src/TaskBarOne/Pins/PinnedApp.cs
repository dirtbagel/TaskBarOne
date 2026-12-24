using System.Diagnostics;
using System.Text.Json.Serialization;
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
    /// <summary>Not an app: a thin line between two sections of the bar.</summary>
    Divider,
    /// <summary>Not an app: an empty gap between two sections.</summary>
    Spacer,
}

/// <summary>Several pinned apps behind one icon. Which ones is written on the pins themselves (<see cref="PinnedApp.Folder"/>).</summary>
public sealed record PinFolder(string Id, string Name);

public sealed class PinnedApp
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

    /// <summary>The app group it's in (a <see cref="PinFolder"/>'s ID), or empty.</summary>
    public string Folder { get; set; } = "";

    /// <summary>A divider or a spacer rather than an app.</summary>
    [JsonIgnore]
    public bool IsGap => Kind is PinKind.Divider or PinKind.Spacer;

    public static PinnedApp Gap(PinKind kind) => new()
    {
        Id = $"gap:{Guid.NewGuid():N}",
        Kind = kind,
        Name = kind == PinKind.Divider ? "Divider" : "Spacer",
    };

    private ImageSource? _icon;
    private int[]? _iconSizes;

    [JsonIgnore]
    public ImageSource? Icon
    {
        get
        {
            if (IsGap) return null;
            if (_iconSizes != IconSizes.Current)
            {
                _iconSizes = IconSizes.Current;
                _icon = IconSizes.Load(ParsingName);
            }
            return _icon;
        }
    }

    /// <summary>The icon at another size than the bars use, in device pixels. Can be called from another thread.</summary>
    public ImageSource? IconAt(int px) => ShellInterop.GetIcon(ParsingName, px);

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

    public static PinnedApp FromAumid(string aumid) => FromAumid(aumid, aumid.Split('!').Last());

    private static PinnedApp FromAumid(string aumid, string fallbackName) => new()
    {
        Id = "app:" + aumid.ToLowerInvariant(),
        Kind = PinKind.App,
        Name = ShellInterop.GetDisplayName(ShellInterop.AppsFolderPath(aumid)) ?? fallbackName,
        Aumid = aumid,
    };

    /// <summary>Pins the app an open window belongs to.</summary>
    public static PinnedApp FromWindow(ApplicationWindow window, string name)
    {
        string aumid = WindowIdentity.Aumid(window);
        if (WindowIdentity.IsLaunchedById(window))
            return FromAumid(aumid, name);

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
        if (IsGap) return;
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
    public bool Matches(ApplicationWindow window) =>
        AppMatch.Owns(Facts, WindowIdentity.Aumid(window), window.WinFileName ?? "");

    /// <summary>Whether another pin opens the same app, though it was made differently.</summary>
    public bool IsSameAppAs(PinnedApp other) => AppMatch.SameApp(Facts, other.Facts);

    [JsonIgnore]
    private AppFacts Facts => new(Aumid, Target, Arguments);

    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
