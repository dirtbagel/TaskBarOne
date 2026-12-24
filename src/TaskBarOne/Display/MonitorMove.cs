namespace TaskBarOne.Display;

/// <summary>Where a window goes on another monitor. Only numbers, so it can be tested anywhere.</summary>
internal static class MonitorMove
{
    public readonly record struct Box(int Left, int Top, int Right, int Bottom)
    {
        public int Width => Right - Left;
        public int Height => Bottom - Top;
    }

    /// <summary>
    /// The same place in proportion: in the middle stays in the middle, against an edge stays there. Its size keeps, in
    /// inches rather than pixels when the monitors are scaled differently, unless that's more than there's room for.
    /// </summary>
    public static Box Fit(Box window, Box from, Box to, double scale = 1)
    {
        int width = Math.Min((int)Math.Round(window.Width * scale), to.Width), height = Math.Min((int)Math.Round(window.Height * scale), to.Height);
        double Along(int start, int size, int fromStart, int fromSize) =>
            fromSize - size <= 0 ? 0.5 : Math.Clamp((double)(start - fromStart) / (fromSize - size), 0, 1);
        int left = to.Left + (int)Math.Round((to.Width - width) * Along(window.Left, window.Width, from.Left, from.Width));
        int top = to.Top + (int)Math.Round((to.Height - height) * Along(window.Top, window.Height, from.Top, from.Height));
        return new Box(left, top, left + width, top + height);
    }
}
