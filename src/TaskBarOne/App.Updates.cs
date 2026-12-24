using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;
using TaskBarOne.Settings;
using TaskBarOne.Updates;

namespace TaskBarOne;

// When to look for updates, and handing over to the setup when the user asks for one.
public partial class App
{
    private static readonly TimeSpan FirstCheck = TimeSpan.FromMinutes(1), LookAgain = TimeSpan.FromHours(1), CheckEvery = TimeSpan.FromHours(24);
    private readonly DispatcherTimer _updateTimer = new(DispatcherPriority.Background) { Interval = FirstCheck };
    private DateTime _lastUpdateCheck;

    /// <summary>TASKBARONE_DEBUG_UPDATE=1 takes this copy for an old one, so whatever is published counts as newer.</summary>
    private static readonly bool DebugUpdate = Environment.GetEnvironmentVariable("TASKBARONE_DEBUG_UPDATE") == "1";

    /// <summary>Null in a test copy: the setup would replace the everyday one.</summary>
    internal static Updater? Updates { get; } = Edition.IsTest ? null
        : new Updater(DebugUpdate ? new Version(0, 0, 0) : Edition.Version, Path.Combine(Log.Folder, "updates"));

    private void InitUpdates()
    {
        if (Updates is null) return;
        _updateTimer.Tick += async (_, _) =>
        {
            _updateTimer.Interval = LookAgain;
            if (!AppSettings.Current.AutoUpdate || Updates.State == UpdateState.Ready) return;
            // A 60 MB download can wait until the game is over. A failed check is tried again an hour later.
            if (DateTime.UtcNow - _lastUpdateCheck < CheckEvery || _bars.Any(b => b.IsBehindFullScreenApp)) return;
            if (await Updates.CheckAsync()) _lastUpdateCheck = DateTime.UtcNow;
        };
        Updates.ClearInstalled();
        _updateTimer.Start();
    }

    /// <summary>
    /// Runs the downloaded setup. It closes this copy, replaces it and starts the new one; until it closes us the bar
    /// stays, so a setup that never gets going costs nothing.
    /// </summary>
    internal static async Task InstallUpdateAsync()
    {
        if (Updates is null || await Updates.TakeSetupAsync() is not { } setup) return;
        try
        {
            var process = Process.Start(new ProcessStartInfo(setup, "/SILENT /NORESTART") { UseShellExecute = false });
            if (process is null)
            {
                Updates.InstallDidNotFinish();
                return;
            }
            await process.WaitForExitAsync();
            process.Dispose();
        }
        catch (Exception ex)
        {
            Log.Error("Couldn't start the update's setup", ex);
        }
        Updates.InstallDidNotFinish(); // still here, so it didn't replace us
    }
}
