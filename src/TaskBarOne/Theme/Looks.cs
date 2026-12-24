using TaskBarOne.Settings;

namespace TaskBarOne.Theme;

/// <summary>A whole look in one click: light or dark, what the bar is made of, its colour and how solid it is.</summary>
internal sealed record Look(string Name, bool Light, BarStyleOption Style, string Tint, double Opacity)
{
    public static readonly Look[] All =
    [
        new("Graphite", false, BarStyleOption.Solid, "#1C1C1E", 0.96),
        new("Smoke", false, BarStyleOption.Frosted, "#202226", 0.64),
        new("Midnight", false, BarStyleOption.Frosted, "#14213D", 0.70),
        new("Daylight", true, BarStyleOption.Solid, "#F3F3F5", 0.97),
        new("Mist", true, BarStyleOption.Frosted, "#F6F7F9", 0.66),
        new("Sand", true, BarStyleOption.Solid, "#F1EAE0", 0.97),
    ];

    public void Apply(AppSettings s)
    {
        s.Theme = Light ? ThemeOption.Light : ThemeOption.Dark;
        if (Light) s.LightTintColor = Tint;
        else s.TintColor = Tint;
        s.BarStyle = Style;
        s.CurrentStyleOpacity = Opacity;
    }

    public bool IsOn(AppSettings s) =>
        s.Theme == (Light ? ThemeOption.Light : ThemeOption.Dark) && s.BarStyle == Style
        && s.CurrentTint.Equals(Tint, StringComparison.OrdinalIgnoreCase) && Math.Abs(s.CurrentStyleOpacity - Opacity) < 0.005;
}
