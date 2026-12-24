namespace TaskBarOne;

/// <summary>When TaskBarOne is started again after it ends: because it asked, or because it crashed.</summary>
internal static class RestartRules
{
    private const int MostInARow = 3;
    private static readonly TimeSpan LongEnough = TimeSpan.FromMinutes(5);

    public static bool ShouldStartAgain(uint exitCode, TimeSpan ranFor, int restarts)
    {
        if (exitCode == Asked) return true;
        // Crashes end with a Windows error code, which has its top bit set. Quitting (0) and Task Manager's End task (1)
        // are someone's choice. So is all ones, which PowerShell's Stop-Process and other tools end a program with. The
        // last two are Windows closing programs down as you sign out.
        bool crashed = exitCode >= 0x80000000 && exitCode is not (uint.MaxValue or 0xC000013A or 0xC0000142);
        return crashed && (restarts < MostInARow || ranFor > LongEnough);
    }

    private const uint Asked = 64; // Program.StartAgain
}
