using System.Windows.Media;
using System.Windows.Threading;

namespace TaskBarOne.Fan;

/// <summary>
/// Fetches a batch of icons away from the bar's own thread. The shell can take its time over one, and the fan would
/// stutter while it unfolds.
/// </summary>
internal static class IconLoader
{
    /// <summary>
    /// Waits a moment for the icons, since most are there at once; <paramref name="arrived"/> is told about each, now or
    /// later, on the calling thread.
    /// </summary>
    public static void Load(IReadOnlyList<Func<ImageSource?>> sources, TimeSpan patience, Action<int, ImageSource> arrived)
    {
        if (sources.Count == 0) return;
        var found = new ImageSource?[sources.Count];
        var dispatcher = Dispatcher.CurrentDispatcher;
        var ready = new CountdownEvent(sources.Count); // not disposed: the thread may still be counting after the wait
        bool late = false;
        object gate = new();

        var thread = new Thread(() =>
        {
            for (int i = 0; i < sources.Count; i++)
            {
                ImageSource? icon = null;
                try { icon = sources[i](); }
                catch (Exception ex) { Log.Error("Couldn't load an icon for the fan", ex); }
                int at = i;
                lock (gate)
                {
                    found[at] = icon;
                    if (late && icon is not null) dispatcher.BeginInvoke(() => arrived(at, icon));
                }
                ready.Signal();
            }
        })
        { IsBackground = true, Name = "Fan icons" };
        thread.SetApartmentState(ApartmentState.STA); // what the shell's icon handlers expect
        thread.Start();

        ready.Wait(patience);
        lock (gate)
        {
            late = true;
            for (int i = 0; i < found.Length; i++)
                if (found[i] is { } icon) arrived(i, icon);
        }
    }
}
