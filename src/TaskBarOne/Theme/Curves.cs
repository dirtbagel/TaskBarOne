namespace TaskBarOne.Theme;

/// <summary>
/// How things move. Every curve ends at rest and none goes past its end, which is what keeps movement calm. Only numbers,
/// so it can be tested anywhere.
/// </summary>
public static class Curves
{
    /// <summary>From 0 to 1: off at once, then slower and slower. For anything arriving.</summary>
    public static double Out(double t) => t <= 0 ? 0 : t >= 1 ? 1 : 1 - Math.Pow(1 - t, 3);

    /// <summary>From 0 to 1: slow at both ends. For anything leaving, or going from one place to another.</summary>
    public static double InOut(double t) => t <= 0 ? 0 : t >= 1 ? 1 : t * t * (3 - 2 * t);

    /// <summary>From 0 up to 1 and back to 0, at rest at both ends, so hops can follow each other without a knock.</summary>
    public static double Hop(double t) => t <= 0 || t >= 1 ? 0 : Math.Pow(Math.Sin(Math.PI * t), 2);

    /// <summary>
    /// What a hand holding a mouse still should do to things: nothing. The held point stays put while the cursor is within
    /// some distance of it, and beyond that is towed along at that distance, so it never leaps to catch up.
    /// </summary>
    public static double Towed(double held, double cursor, double slack) => Math.Clamp(held, cursor - slack, cursor + slack);
}

/// <summary>
/// A value that follows a target which can change at any moment. It has a speed of its own, so it never starts, stops or
/// turns with a jerk, and it never goes past the target.
/// </summary>
/// <param name="quickness">Higher is faster: it's nearly there after 5 / quickness seconds.</param>
public struct Follower(double quickness)
{
    private double _speed;
    public double Value { get; private set; }

    /// <summary>Starts over somewhere else, at rest.</summary>
    public void Put(double value) => (Value, _speed) = (value, 0);

    /// <summary>Moves on by some milliseconds. Returns whether it has arrived.</summary>
    public bool Step(double target, double ms)
    {
        double s = ms / 1000, off = Value - target, pull = (_speed + quickness * off) * s, left = Math.Exp(-quickness * s);
        _speed = (_speed - quickness * pull) * left;
        Value = target + (off + pull) * left;
        if (Math.Abs(Value - target) > 0.002 || Math.Abs(_speed) > 0.05) return false;
        (Value, _speed) = (target, 0);
        return true;
    }
}
