using System.Windows.Media;
using TaskBarOne.Settings;

namespace TaskBarOne.Backdrop;

/// <summary>What the bar (or each dock pill) is painted with.</summary>
public sealed record BarBackdrop(Brush Fill, bool BlursBehind)
{
    public const string DefaultTint = "#1C1C1E";

    public static BarBackdrop From(AppSettings s)
    {
        var Base = ParseTint(s.TintColor);
        byte alpha = (byte)Math.Round(Math.Clamp(s.CurrentStyleOpacity, 0, 1) * 255);
        return s.BarStyle switch
        {
            // A lighter top fading into the base: a soft sheen, like light on glass.
            BarStyleOption.Glass => new BarBackdrop(Frozen(new LinearGradientBrush(
                [
                    new GradientStop(WithAlpha(Mix(Base, Colors.White, 0.12), alpha), 0),
                    new GradientStop(WithAlpha(Base, alpha), 0.55),
                    new GradientStop(WithAlpha(Base, alpha), 1),
                ], 90)), BlursBehind: false),
            BarStyleOption.Frosted => new BarBackdrop(Frozen(new SolidColorBrush(WithAlpha(Base, alpha))), BlursBehind: true),
            _ => new BarBackdrop(Frozen(new SolidColorBrush(WithAlpha(Base, alpha))), BlursBehind: false),
        };
    }

    /// <summary>The user's taskbar colour, "#RRGGBB"; anything unreadable falls back to the default graphite.</summary>
    public static Color ParseTint(string? hex)
    {
        try
        {
            if (hex is { Length: 7 } && hex[0] == '#' && ColorConverter.ConvertFromString(hex) is Color c) return c;
        }
        catch (FormatException) { }
        return (Color)ColorConverter.ConvertFromString(DefaultTint);
    }

    private static Color WithAlpha(Color c, byte a) => Color.FromArgb(a, c.R, c.G, c.B);

    private static Color Mix(Color a, Color b, double t) => Color.FromRgb(
        (byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));

    private static Brush Frozen(Brush b)
    {
        b.Freeze();
        return b;
    }
}
