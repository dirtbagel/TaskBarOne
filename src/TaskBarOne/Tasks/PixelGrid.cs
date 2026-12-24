namespace TaskBarOne.Tasks;

/// <summary>Sizes in whole device pixels. One place for the rounding, so what's asked for is what's drawn.</summary>
internal static class PixelGrid
{
    /// <summary>
    /// The pixels an icon covers. Used both when asking an app for its icon and when drawing it: these once rounded
    /// differently, and a sharp icon was shrunk by a single pixel.
    /// </summary>
    public static int Icon(double size, double deviceScale) => Math.Max(1, (int)Math.Round(size * deviceScale));

    /// <summary>The Start logo's squares and the gap between them, filling the size as nearly as whole pixels allow.</summary>
    public static (int Square, int Gap) StartMark(double size, double deviceScale)
    {
        int total = Math.Max(3, (int)Math.Round(size * deviceScale));
        int gap = Math.Max(1, (int)Math.Round(total * 0.06));
        return (Math.Max(1, (int)Math.Round((total - gap) / 2.0, MidpointRounding.ToZero)), gap);
    }
}
