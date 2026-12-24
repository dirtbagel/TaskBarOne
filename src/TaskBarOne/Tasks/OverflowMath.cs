namespace TaskBarOne.Tasks;

/// <summary>How many app icons fit. On its own so it can be tested.</summary>
internal static class OverflowMath
{
    /// <param name="room">The width there is for app icons.</param>
    /// <param name="widths">Each icon's width, dividers and spacers included.</param>
    /// <param name="button">The width of the "more" button.</param>
    /// <returns>All of them if they fit; otherwise as many as leave room for the "more" button, and at least one.</returns>
    public static int Fitting(double room, IReadOnlyList<double> widths, double button)
    {
        if (widths.Sum() <= room) return widths.Count;
        double used = button;
        int fit = 0;
        while (fit < widths.Count - 1 && used + widths[fit] <= room) used += widths[fit++];
        return Math.Max(fit, Math.Min(1, widths.Count));
    }
}
