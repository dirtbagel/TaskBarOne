using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace TaskBarOne;

public static class Program
{
    public const string WatchdogArg = "--watchdog";
    private const string RestartedArg = "--restarted"; // followed by how many times in a row

    /// <summary>The exit code that asks the watchdog to start the app again.</summary>
    public const int StartAgain = 64;

    private static int _restarts;

    [STAThread]
    public static int Main(string[] args)
    {
        // TaskBarOne.exe --watchdog <pid> <taskbarState> <restarts so far> [--test]
        if (args.Length >= 4 && args[0] == WatchdogArg
            && int.TryParse(args[1], out int pid) && int.TryParse(args[2], out int state) && int.TryParse(args[3], out int restarts))
        {
            if (Watchdog.Run(pid, state, restarts)) Start(RestartedArg, (restarts + 1).ToString());
            return 0;
        }

        int restarted = Array.IndexOf(args, RestartedArg);
        if (restarted >= 0 && restarted + 1 < args.Length) int.TryParse(args[restarted + 1], out _restarts);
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

    /// <summary>Starts a copy of this exe that restores the stock taskbar when we exit, however we exit, and starts us again after a crash.</summary>
    public static void StartWatchdog(int originalTaskbarState) =>
        Start(WatchdogArg, Environment.ProcessId.ToString(), originalTaskbarState.ToString(), _restarts.ToString());

    private static void Start(params string[] args)
    {
        try
        {
            var start = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false, CreateNoWindow = true };
            foreach (string arg in args) start.ArgumentList.Add(arg);
            if (Edition.IsTest) start.ArgumentList.Add(Edition.TestArg);
            Process.Start(start)?.Dispose();
        }
        catch (Exception ex)
        {
            Log.Error($"Couldn't start TaskBarOne {args[0]}", ex);
        }
    }
}
