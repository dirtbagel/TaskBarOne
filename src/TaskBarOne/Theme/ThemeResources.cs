using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using TaskBarOne.Settings;

namespace TaskBarOne.Theme;

/// <summary>Hands the palette to WPF: one brush per name, looked up by every window, so a new look shows at once everywhere.</summary>
internal static class ThemeResources
{
    /// <summary>Whether the bar is light, and so has dark text.</summary>
    public static bool IsLight { get; private set; }

    public static void Apply(ResourceDictionary res, AppSettings s, Color windowsAccent)
    {
        var tint = SystemParameters.HighContrast ? FromColor(SystemColors.WindowColor) : Rgb.TryParse(s.CurrentTint) ?? new Rgb(28, 28, 30);
        IsLight = Palette.IsLight(tint);
        var accent = s.Highlight == HighlightOption.WindowsAccent ? FromColor(windowsAccent)
            : IsLight ? new Rgb(0, 103, 192) : new Rgb(76, 194, 255);

        foreach (var (name, argb) in Palette.For(tint, accent)) res[name] = Brush(ToColor(argb));

        // High contrast is a promise that everything stands out: real edges, full-strength text, no see-through layers.
        if (SystemParameters.HighContrast)
        {
            foreach (var name in new[] { "BarText", "BarTextDim", "IdlePill", "BarEdge", "EdgeTop", "EdgeBottom", "FlyoutEdge", "CardEdge", "Line", "FieldEdge", "SwitchEdge" })
                res[name] = Brush(SystemColors.WindowTextColor);
            foreach (var name in new[] { "FlyoutBackground", "WindowBackground", "Card", "Field" })
                res[name] = Brush(SystemColors.WindowColor);
            res["Accent"] = Brush(SystemColors.HighlightColor);
            res["OnAccent"] = Brush(SystemColors.HighlightTextColor);
        }

        var edge = new LinearGradientBrush(((SolidColorBrush)res["EdgeTop"]).Color, ((SolidColorBrush)res["EdgeBottom"]).Color, 90);
        edge.Freeze();
        res["PillEdge"] = edge;
    }

    public static Color ToColor(uint argb) => Color.FromArgb((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb);
    public static Color ToColor(Rgb c, byte alpha = 255) => Color.FromArgb(alpha, c.R, c.G, c.B);
    public static Rgb FromColor(Color c) => new(c.R, c.G, c.B);

    public static SolidColorBrush Brush(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    // An icon's colour is worked out once and kept only as long as the icon is.
    private static readonly ConditionalWeakTable<ImageSource, object> Colours = new();
    private static readonly object Grey = new();

    /// <summary>The colour an app is known by, from its icon, or null for a colourless one.</summary>
    public static Rgb? ColourOf(ImageSource? icon)
    {
        if (icon is not BitmapSource bitmap) return null;
        var found = Colours.GetValue(icon, _ =>
        {
            try
            {
                var plain = new FormatConvertedBitmap(bitmap, PixelFormats.Bgra32, null, 0);
                var pixels = new byte[plain.PixelWidth * plain.PixelHeight * 4];
                plain.CopyPixels(pixels, plain.PixelWidth * 4, 0);
                return AppColour.Find(pixels) is { } colour ? colour : Grey;
            }
            catch (Exception ex)
            {
                Log.Error("Couldn't read an icon's colour", ex);
                return Grey;
            }
        });
        return found is Rgb rgb ? rgb : null;
    }
}
