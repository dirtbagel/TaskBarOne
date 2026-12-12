namespace TaskBarOne;

internal static class Log
{
    public static readonly string Folder =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TaskBarOne");

    private static readonly string FilePath = Path.Combine(Folder, "error.log");
    private const long MaxBytes = 1 << 20;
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
