namespace TaskBarOne.Status;

/// <summary>Decides whose sound it is. Only text and numbers, so the rules can be tested anywhere.</summary>
internal static class AudioMatch
{
    /// <summary>
    /// Whether a program making sound belongs to an app with these windows. Often it isn't the one with the window:
    /// browsers and chat apps play through a helper process.
    /// </summary>
    /// <param name="ancestors">The programs that started it, nearest first.</param>
    public static bool Owns(uint pid, string path, IEnumerable<uint> ancestors, IReadOnlyCollection<uint> windowPids, IReadOnlyCollection<string> windowPaths)
    {
        if (windowPids.Contains(pid)) return true;
        if (path.Length == 0) return false;
        if (windowPaths.Any(w => Same(w, path)) && !IsHost(path)) return true;

        // A helper started by the app, from the app's own folder: a game started by a launcher is something else, and so is
        // everything File Explorer starts. Web views come with Windows but play for the app that shows them.
        return ancestors.Any(windowPids.Contains)
            && (Same(FileName(path), "msedgewebview2.exe") || windowPaths.Any(w => !IsHost(w) && path.StartsWith(Folder(w), StringComparison.OrdinalIgnoreCase)));
    }

    // One program, many apps.
    private static bool IsHost(string path) => FileName(path).ToLowerInvariant() is "explorer.exe" or "applicationframehost.exe" or "svchost.exe";

    private static string Folder(string path) => path[..(path.LastIndexOf('\\') + 1)] is { Length: > 3 } folder ? folder : "\0";
    private static string FileName(string path) => path[(path.LastIndexOf('\\') + 1)..];
    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
