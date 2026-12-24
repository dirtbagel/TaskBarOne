namespace TaskBarOne;

internal static class Log
{
    public static readonly string Folder =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Edition.DataFolderName);

    private static readonly string FilePath = Path.Combine(Folder, "error.log");
    private const long MaxBytes = 1 << 20;

    /// <summary>Set TASKBARONE_DEBUG_FULLSCREEN=1 to log the bar stepping behind and back over fullscreen apps.</summary>
    public static readonly bool DebugFullScreen = Environment.GetEnvironmentVariable("TASKBARONE_DEBUG_FULLSCREEN") == "1";

    /// <summary>A diagnostic line, written only when its switch is on, so ordinary use leaves the log for errors.</summary>
    public static void Debug(bool enabled, string message)
    {
        if (enabled) Error(message);
    }

    public static void Error(string message, Exception? ex = null)
    {
        try
        {
            Directory.CreateDirectory(Folder);
            // A log over 1 MB moves to error.old.log (replacing the previous one), so it can't grow forever.
            var info = new FileInfo(FilePath);
            if (info.Exists && info.Length > MaxBytes) File.Move(FilePath, Path.Combine(Folder, "error.old.log"), overwrite: true);
            File.AppendAllText(FilePath,
                $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {message}{(ex is null ? "" : $"\n{ex}")}\n");
        }
        catch
        {
            // Logging must never take the taskbar down.
        }
    }
}
