using TaskBarOne.Settings;

namespace TaskBarOne.WindowMotion;

/// <summary>How far along its way a window is at a moment. Only numbers, so it can be tested anywhere.</summary>
internal static class MotionPath
{
    public static double OpeningMs(WindowOpening style) => style switch
    {
        WindowOpening.Windows => 0,
        WindowOpening.Spring => 520,
        _ => 300,
    };

    /// <summary>Where a window is from its own place, in pixels at 100 % scaling, over time 0 to 1. It always ends at nothing.</summary>
    public static (double X, double Y) Opening(WindowOpening style, double time)
    {
        if (time >= 1) return (0, 0);
        double left = Math.Pow(1 - Math.Max(time, 0), 4); // quick, then settling gently
        return style switch
        {
            WindowOpening.Rise => (0, 64 * left),
            WindowOpening.Drop => (0, -64 * left),
            WindowOpening.Glide => (110 * left, 0),
            // Past its place and back, twice, less each time.
            WindowOpening.Spring => (0, 72 * Math.Exp(-6 * Math.Max(time, 0)) * Math.Cos(11 * Math.Max(time, 0))),
            _ => (0, 0),
        };
    }

    public static double FocusMs(WindowFocus style) => style switch
    {
        WindowFocus.Settle => 230,
        WindowFocus.Pop => 260,
        _ => 0,
    };

    /// <summary>
    /// How large a window switched to is drawn, over time 0 to 1. Never below its own size: the moving copy lies over the
    /// window itself, which would show around a smaller one.
    /// </summary>
    public static double Focus(WindowFocus style, double time)
    {
        if (time >= 1) return 1;
        time = Math.Max(time, 0);
        return style switch
        {
            WindowFocus.Settle => 1 + 0.035 * Math.Pow(1 - time, 3),
            WindowFocus.Pop => 1 + 0.028 * Math.Sin(Math.PI * Math.Sqrt(time)),
            _ => 1,
        };
    }
}
