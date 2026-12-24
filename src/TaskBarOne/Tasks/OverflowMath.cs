namespace TaskBarOne.Tasks;

/// <summary>How many app icons fit. On its own so it can be tested.</summary>
internal static class OverflowMath
{
    /// <param name="room">The width there is for app icons.</param>
    /// <returns>All of them if they fit; otherwise as many as leave room for the "more" button, and at least one.</returns>
    public static int Fitting(double room, double tile, int count)
    {
        if (count * tile <= room) return count;
        return Math.Clamp((int)Math.Floor((room - tile) / tile), Math.Min(1, count), Math.Max(count - 1, 0));
    }
}
