using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Threading;

namespace TaskBarOne.Theme;

/// <summary>
/// The beat everything moves to: once for each picture the screen shows, whatever its rate.
/// <para>
/// WPF has a beat of its own, but for see-through windows it falls back on an ordinary Windows timer: some 50 to 64 uneven
/// steps a second, which looks choppy on any screen and worse on a fast one. So a thread waits for the screen itself and
/// passes each beat on. It sleeps whenever nothing moves. Use from the main thread.
/// </para>
/// </summary>
internal static class Frames
{
    /// <summary>TASKBARONE_DEBUG_MOTION=1 logs how even the beat was, each time things come to rest.</summary>
    private static readonly bool Debug = Environment.GetEnvironmentVariable("TASKBARONE_DEBUG_MOTION") == "1";

    private static readonly List<Action<double>> Steps = [];
    private static readonly ManualResetEventSlim Wanted = new(false);
    private static Dispatcher? _dispatcher;
    private static int _onItsWay;
    private static long _beat, _last, _keepUntil;

    /// <summary>
    /// Once, at the start: WPF's own animations (a highlight fading in) follow the beat too, instead of holding everything
    /// up until its timer says so.
    /// </summary>
    public static void Init()
    {
        _dispatcher = Dispatcher.CurrentDispatcher;
        try
        {
            _ = RenderCapability.Tier; // reads WPF's settings, which would put this one back
            typeof(Visual).Assembly.GetType("System.Windows.Media.MediaSystem")!
                .GetField("s_animationSmoothing", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!.SetValue(null, false);
        }
        catch (Exception ex)
        {
            Log.Error("Couldn't take WPF off its own timer; animations will be less smooth", ex);
        }
        new Thread(Beat) { IsBackground = true, Name = "Frames", Priority = ThreadPriority.AboveNormal }.Start();
    }

    /// <summary>Calls back on every beat, with the milliseconds since the one before, until it's stopped.</summary>
    public static void Start(Action<double> step)
    {
        if (Steps.Contains(step)) return;
        Steps.Add(step);
        Wake();
    }

    public static void Stop(Action<double> step) => Steps.Remove(step);

    /// <summary>Keeps the beat going for a while, for the animations that are written in XAML.</summary>
    public static void Keep(double ms)
    {
        _keepUntil = Math.Max(_keepUntil, Stopwatch.GetTimestamp() + (long)(ms / 1000 * Stopwatch.Frequency));
        Wake();
    }

    private static void Wake()
    {
        if (Wanted.IsSet) return;
        (_last, _count, _longest, _busy) = (0, 0, 0, 0);
        Wanted.Set();
    }

    private static void Beat()
    {
        while (true)
        {
            Wanted.Wait();
            WaitForScreen();
            Volatile.Write(ref _beat, Stopwatch.GetTimestamp());
            // One at a time: a beat that comes while the last one is still being worked on is left out.
            if (Interlocked.Exchange(ref _onItsWay, 1) == 0) _dispatcher!.BeginInvoke(DispatcherPriority.Render, OnBeat);
        }
    }

    private static int _count;
    private static double _longest, _busy, _total;

    private static void OnBeat()
    {
        Interlocked.Exchange(ref _onItsWay, 0);
        if (!Wanted.IsSet) return; // one that was on its way when things came to rest
        long now = Volatile.Read(ref _beat), started = Stopwatch.GetTimestamp();
        // Measured from beat to beat rather than from when this got its turn, so a late turn doesn't make things stumble. After
        // a real hold-up they carry on from where they were instead of skipping ahead.
        double since = _last == 0 ? 0 : Stopwatch.GetElapsedTime(_last, now).TotalMilliseconds;
        double ms = _last == 0 ? 8 : Math.Clamp(since, 0, 40);
        if (_last == 0) _total = 0;
        else (_count, _longest, _total) = (_count + 1, Math.Max(_longest, since), _total + since);
        _last = now;

        foreach (var step in Steps.ToArray())
        {
            try
            {
                if (!Steps.Contains(step)) continue;
                long before = Stopwatch.GetTimestamp();
                var (pause, full) = Debug ? (GC.GetTotalPauseDuration(), GC.CollectionCount(2)) : default;
                step(ms);
                if (Debug && Stopwatch.GetElapsedTime(before).TotalMilliseconds is > 15 and var took) Log.Error($"[motion] {step.Method.DeclaringType?.Name}.{step.Method.Name} took {took:F0} ms, of it {(GC.GetTotalPauseDuration() - pause).TotalMilliseconds:F0} ms tidying memory ({GC.CollectionCount(2) - full} full)");
            }
            catch (Exception ex)
            {
                Steps.Remove(step); // or it would fail again on every beat
                Log.Error("An animation failed", ex);
            }
        }
        // Asks WPF for a picture now, for the animations of its own that may be running.
        CompositionTarget.Rendering += Nothing;
        CompositionTarget.Rendering -= Nothing;
        _busy = Math.Max(_busy, Stopwatch.GetElapsedTime(started).TotalMilliseconds);

        bool goesOn = Steps.Count > 0 || Stopwatch.GetTimestamp() < _keepUntil;
        Tidy(goesOn ? 4 << 20 : 1 << 20);
        if (goesOn) return;
        Wanted.Reset();
        if (Debug && _count > 5) Log.Error($"[motion] {_count} beats in {_total:F0} ms, longest {_longest:F1} ms, most work {_busy:F1} ms, memory tidied {GC.CollectionCount(0)}/{GC.CollectionCount(1)}/{GC.CollectionCount(2)} times, heap {GC.GetTotalMemory(false) / 1048576.0:F1} MB");
    }

    private static long _tidied;

    /// <summary>
    /// Clears away the crumbs the animations leave, once there are this many bytes of them. Left to itself .NET waits for as
    /// much as the processor's cache holds, tens of MB on some, then stops everything for 25 ms or more in the middle of a
    /// movement. Little and often goes unnoticed.
    /// </summary>
    private static void Tidy(long crumbs)
    {
        long made = GC.GetAllocatedBytesForCurrentThread();
        if (made - _tidied < crumbs) return;
        _tidied = made;
        GC.Collect(0, GCCollectionMode.Forced, blocking: true);
    }

    private static void Nothing(object? sender, EventArgs e) { }

    private static bool _noClock;

    private static void WaitForScreen()
    {
        long before = Stopwatch.GetTimestamp();
        // Windows 11's clock goes by the fastest screen that's showing something new.
        if (!_noClock)
        {
            try
            {
                if (DCompositionWaitForCompositorClock(0, IntPtr.Zero, 50) == 0 && Stopwatch.GetElapsedTime(before).TotalMilliseconds >= 1) return;
            }
            catch (EntryPointNotFoundException) { _noClock = true; }
        }
        // With the screens off there's nothing to wait for, and it comes straight back.
        if (DwmFlush() != 0 || Stopwatch.GetElapsedTime(before).TotalMilliseconds < 1) Thread.Sleep(8);
    }

    [DllImport("dcomp.dll")] private static extern uint DCompositionWaitForCompositorClock(uint count, IntPtr handles, uint timeout);
    [DllImport("dwmapi.dll")] private static extern int DwmFlush();
}
