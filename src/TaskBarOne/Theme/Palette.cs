namespace TaskBarOne.Theme;

/// <summary>
/// Every colour in the app, worked out from the taskbar's own colour. Menus, pop-ups and settings are therefore always
/// the same material as the bar, and text turns dark by itself on a light one. Values are 0xAARRGGBB.
/// </summary>
internal static class Palette
{
    /// <summary>Whether a bar of this colour needs dark text.</summary>
    public static bool IsLight(Rgb tint) => tint.Luminance > 0.25;

    public static Dictionary<string, uint> For(Rgb tint, Rgb accent)
    {
        bool light = IsLight(tint);
        // On dark, shades are thin layers of white; on light, thin layers of black.
        uint Ink(byte dark, byte onLight) => light ? (uint)onLight << 24 : (uint)dark << 24 | 0xFFFFFF;
        uint Paper(byte dark, byte onLight) => (uint)(light ? onLight : dark) << 24 | 0xFFFFFF;

        return new()
        {
            ["BarText"] = Ink(0xF5, 0xE6),
            ["BarTextDim"] = Ink(0xB4, 0xA6),
            ["Faint"] = Ink(0x40, 0x38),
            ["IdlePill"] = Ink(0x8C, 0x78),

            // Pressing is always stronger than pointing.
            ["HoverFill"] = Ink(0x1C, 0x12),
            ["PressFill"] = Ink(0x30, 0x20),
            ["FlashFill"] = 0x66E8912D,
            ["FlashAccent"] = light ? 0xFFB85C00 : 0xFFF0A040,

            // Edges catch light from above: brighter at the top than at the bottom.
            ["BarEdge"] = Ink(0x1C, 0x1C),
            ["EdgeTop"] = light ? 0xE6FFFFFF : 0x3DFFFFFF,
            ["EdgeBottom"] = Ink(0x12, 0x1E),

            ["FlyoutBackground"] = Solid(tint.Mix(Rgb.White, light ? 0.55 : 0.06)),
            ["FlyoutEdge"] = Ink(0x24, 0x20),
            ["Track"] = Ink(0x2A, 0x1E),

            ["WindowBackground"] = Solid(light ? tint.Mix(Rgb.White, 0.15) : tint),
            ["Card"] = Paper(0x10, 0xB8),
            ["CardEdge"] = Ink(0x10, 0x10),
            ["Line"] = Ink(0x14, 0x12),
            ["SegmentTrack"] = Ink(0x14, 0x0E),
            ["SegmentChosen"] = Paper(0x38, 0xFF),
            ["Field"] = Paper(0x14, 0xD0),
            ["FieldEdge"] = Ink(0x30, 0x30),
            ["SwitchEdge"] = Ink(0x90, 0x80),

            ["Accent"] = Solid(accent),
            ["OnAccent"] = Solid(accent.ContrastWith(Rgb.White) >= 4.5 ? Rgb.White : new Rgb(16, 18, 22)),
        };
    }

    private static uint Solid(Rgb c, byte alpha = 0xFF) => (uint)alpha << 24 | (uint)c.R << 16 | (uint)c.G << 8 | c.B;
}
