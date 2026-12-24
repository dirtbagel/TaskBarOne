namespace TaskBarOne.Theme;

/// <summary>
/// Finds the colour an app is known by from its icon: green for Spotify, orange for Firefox. The app in front lights up
/// in it. Works on plain pixels, so it can be tested anywhere.
/// </summary>
internal static class AppColour
{
    private const int Hues = 24; // 15° each: wide enough to gather an icon's shading, narrow enough to tell colours apart

    /// <summary>The icon's main colour, or null for a black, white or grey one. Pixels are B, G, R, A.</summary>
    public static Rgb? Find(ReadOnlySpan<byte> bgra)
    {
        Span<double> weight = stackalloc double[Hues], red = stackalloc double[Hues], green = stackalloc double[Hues], blue = stackalloc double[Hues];
        double solid = 0;
        for (int i = 0; i + 3 < bgra.Length; i += 4)
        {
            double alpha = bgra[i + 3] / 255.0;
            if (alpha < 0.5) continue;
            solid += alpha;
            var pixel = new Rgb(bgra[i + 2], bgra[i + 1], bgra[i]);
            var (h, s, l) = pixel.ToHsl();
            // Strong, middling colours count; near-black, near-white and grey hardly do, however much of them there is.
            double strength = alpha * s * s * (1 - Math.Abs(2 * l - 1));
            if (s < 0.2 || strength < 0.02) continue;
            int bin = (int)(h / 360 * Hues) % Hues;
            weight[bin] += strength;
            red[bin] += pixel.R * strength;
            green[bin] += pixel.G * strength;
            blue[bin] += pixel.B * strength;
        }

        // A colour's shades often straddle two bins, so each is judged together with its neighbours.
        int best = 0;
        double bestWeight = 0;
        for (int i = 0; i < Hues; i++)
        {
            double w = weight[i] + (weight[(i + 1) % Hues] + weight[(i + Hues - 1) % Hues]) / 2;
            if (w > bestWeight) (best, bestWeight) = (i, w);
        }
        if (solid == 0 || weight[best] == 0 || bestWeight < solid * 0.03) return null;
        return new Rgb((byte)(red[best] / weight[best]), (byte)(green[best] / weight[best]), (byte)(blue[best] / weight[best]));
    }

    /// <summary>The same hue, made light enough to glow on a dark bar or deep enough to show on a light one.</summary>
    public static Rgb For(Rgb colour, bool lightBar)
    {
        var (h, s, l) = colour.ToHsl();
        l = lightBar ? Math.Clamp(l, 0.30, 0.46) : Math.Clamp(l, 0.60, 0.76);
        s = Math.Clamp(s, 0.45, 0.95);
        var tuned = Rgb.FromHsl(h, s, l);
        // Blues look darker and yellows lighter than their numbers say, so the last step goes by eye-brightness.
        var bar = lightBar ? new Rgb(243, 243, 245) : new Rgb(28, 28, 30);
        for (int i = 0; i < 12 && tuned.ContrastWith(bar) < 3; i++)
            tuned = tuned.Mix(lightBar ? Rgb.Black : Rgb.White, 0.08);
        return tuned;
    }
}
