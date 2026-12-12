using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace TaskBarOne;

public static class Program
{
    public const string WatchdogArg = "--watchdog";

    [STAThread]
    public static int Main(string[] args)
    {
        // TaskBarOne.exe --watchdog <pid> <taskbarState>
        if (args.Length == 3 && args[0] == WatchdogArg
            && int.TryParse(args[1], out int pid) && int.TryParse(args[2], out int state))
        {
            return Watchdog.Run(pid, state);
        }

        return RunTaskbar();
    }

    // Kept out of Main so the watchdog process never loads WPF.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int RunTaskbar()
    {
        var app = new App();
        app.InitializeComponent();
        return app.Run();
    }

    /// <summary>Starts a copy of this exe that restores the stock taskbar when we exit, however we exit.</summary>
    public static void StartWatchdog(int originalTaskbarState)
    {
        try
        {
            string exe = Environment.ProcessPath!;
            Process.Start(new ProcessStartInfo(exe)
            {
                ArgumentList = { WatchdogArg, Environment.ProcessId.ToString(), originalTaskbarState.ToString() },
                UseShellExecute = false,
                CreateNoWindow = true,
            });
        }
        catch (Exception ex)
        {
            Log.Error("Couldn't start the watchdog", ex);
        }
    }
}
