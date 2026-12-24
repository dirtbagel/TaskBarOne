namespace TaskBarOne.Fan;

/// <summary>The fan's shape and movement. Only numbers, so it can be tested anywhere.</summary>
internal static class FanMath
{
    /// <summary>The circle the fan is a piece of, in DIPs: large, so a full fan leans about 14° at its tip.</summary>
    public const double Radius = 2400;

    /// <summary>
    /// A point along the fan, measured from the icon it opens from: how far it has bent sideways, how far it is from the
    /// bar, and how much it leans, in degrees.
    /// </summary>
    public static (double Aside, double Away, double Lean) At(double along)
    {
        double turn = along / Radius;
        return (Radius * (1 - Math.Cos(turn)), Radius * Math.Sin(turn), turn * 180 / Math.PI);
    }

    /// <summary>How many entries fit in the room there is, the first of them <paramref name="first"/> from the icon.</summary>
    public static int Fitting(double room, double first, double step, int count) =>
        Math.Clamp((int)Math.Floor((room - first) / step) + 1, Math.Min(1, count), count);

    /// <summary>
    /// Opening, from 0 to 1 over time 0 to 1: quick off the mark, a touch too far, and back. Far entries have further to
    /// go in the same time, which is what makes it unfold rather than just appear.
    /// </summary>
    public static double Unfold(double time) => time <= 0 ? 0 : time >= 1 ? 1 : 1 - Math.Exp(-6.6 * time) * Math.Cos(5.6 * time);

    /// <summary>Closing, from 1 to 0: slow to leave, then gone.</summary>
    public static double Fold(double time) => time <= 0 ? 1 : time >= 1 ? 0 : 1 - time * time;
}
