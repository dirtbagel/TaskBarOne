using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace TaskBarOne.Pins;

/// <summary>
/// Reads the stock taskbar's pins. Shortcut pins are files in a known folder; packaged-app pins
/// exist only in the "Favorites" registry value, which also holds the order. That value's format
/// is undocumented, so it's only scanned for names: anything it doesn't place goes at the end.
/// </summary>
internal static partial class WindowsPins
{
    public static readonly string Folder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        @"Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar");

    public const string TaskbandKey =@"Software\Microsoft\Windows\CurrentVersion\Explorer\Taskband";

    /// <summary>A cheap fingerprint of the pins, used to notice changes without re-reading shortcuts.</summary>
    public static string Signature()
    {
        var sb = new StringBuilder();
        try
        {
            foreach (var f in Directory.EnumerateFiles(Folder, "*.lnk").Order())
                sb.Append(f).Append(File.GetLastWriteTimeUtc(f).Ticks).Append('|');
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }

        if (ReadFavorites() is { } blob) sb.Append(Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(blob)));
        return sb.ToString();
    }

    public static List<PinnedApp> Read()
    {
        var pins = new List<PinnedApp>();
        try
        {
            pins.AddRange(Directory.EnumerateFiles(Folder, "*.lnk").Select(PinnedApp.FromShortcut));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Error("Couldn't read Windows taskbar pins folder", ex);
        }

        var blob = ReadFavorites();
        if (blob is null) return pins.OrderBy(p => p.Name).ToList();

        // Scan the value as UTF-16 at both byte alignments; record where each name first appears.
        var position = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var aumids = new List<string>();
        void Keep(string id, int pos)
        {
            if (!position.TryGetValue(id, out int existing) || pos < existing) position[id] = pos;
        }

        foreach (int offset in new[] { 0, 1 })
        {
            string text = Encoding.Unicode.GetString(blob, offset, blob.Length - offset);
            foreach (var pin in pins)
            {
                int i = text.IndexOf(Path.GetFileName(pin.Path), StringComparison.OrdinalIgnoreCase);
                if (i >= 0) Keep(pin.Id, i * 2 + offset);
            }
            foreach (Match m in PackagedAumid().Matches(text))
            {
                Keep("app:" + m.Value.ToLowerInvariant(), m.Index * 2 + offset);
                if (!aumids.Contains(m.Value, StringComparer.OrdinalIgnoreCase)) aumids.Add(m.Value);
            }
        }

        // Packaged apps that aren't already covered by a shortcut.
        var shortcutAumids = pins.Select(p => p.Aumid).Where(a => a.Length > 0).ToHashSet(StringComparer.OrdinalIgnoreCase);
        pins.AddRange(aumids.Where(a => !shortcutAumids.Contains(a)).Select(PinnedApp.FromAumid));

        return pins.OrderBy(p => position.GetValueOrDefault(p.Id, int.MaxValue)).ThenBy(p => p.Name).ToList();
    }

    private static byte[]? ReadFavorites()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(TaskbandKey);
            return key?.GetValue("Favorites") as byte[];
        }
        catch
        {
            return null;
        }
    }

    // PackageName_PublisherId!AppId, e.g. Microsoft.WindowsNotepad_8wekyb3d8bbwe!App
    [GeneratedRegex(@"[A-Za-z0-9.\-]+_[a-z0-9]{13}![A-Za-z0-9.\-_]+")]
    private static partial Regex PackagedAumid();
}
