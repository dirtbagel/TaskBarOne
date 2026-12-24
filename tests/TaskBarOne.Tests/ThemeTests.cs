using TaskBarOne.Settings;
using TaskBarOne.Theme;

namespace TaskBarOne.Tests;

public class ThemeTests : TempFolder
{
    public static TheoryData<string> LookNames => [.. Look.All.Select(l => l.Name)];

    // The hardest case for a see-through bar: a wallpaper of the opposite brightness behind it.
    [Theory, MemberData(nameof(LookNames))]
    public void Every_look_is_readable_over_any_wallpaper(string name)
    {
        var look = Look.All.Single(l => l.Name == name);
        var tint = Rgb.TryParse(look.Tint)!.Value;
        Assert.Equal(look.Light, Palette.IsLight(tint));

        var worst = look.Light ? Rgb.Black : Rgb.White;
        var bar = worst.Mix(tint, look.Opacity);
        uint text = Palette.For(tint, new Rgb(76, 194, 255))["BarText"];
        var ink = bar.Mix(look.Light ? Rgb.Black : Rgb.White, (text >> 24) / 255.0);
        Assert.True(ink.ContrastWith(bar) >= 4.5, $"{ink.ContrastWith(bar):0.0}");
    }

    [Theory]
    [InlineData("#1C1C1E"), InlineData("#F3F3F5"), InlineData("#3A2216"), InlineData("#F1EAE0")]
    public void Dimmed_text_in_menus_is_readable(string hex)
    {
        var palette = Palette.For(Rgb.TryParse(hex)!.Value, new Rgb(76, 194, 255));
        uint back = palette["FlyoutBackground"], dim = palette["BarTextDim"];
        var paper = new Rgb((byte)(back >> 16), (byte)(back >> 8), (byte)back);
        var ink = paper.Mix(dim << 8 == 0 ? Rgb.Black : Rgb.White, (dim >> 24) / 255.0);
        Assert.True(ink.ContrastWith(paper) >= 4.5, $"{ink.ContrastWith(paper):0.0}");
    }

    [Fact]
    public void An_icon_with_white_and_black_on_a_colour_gives_the_colour()
    {
        var found = AppColour.Find(Pixels((30, 185, 85, 40), (255, 255, 255, 40), (0, 0, 0, 20)))!.Value;
        Assert.InRange(found.ToHsl().H, 135, 150);
    }

    [Fact]
    public void A_grey_icon_has_no_colour() =>
        Assert.Null(AppColour.Find(Pixels((200, 200, 200, 50), (40, 41, 42, 50))));

    [Fact]
    public void An_empty_icon_has_no_colour() => Assert.Null(AppColour.Find(new byte[400]));

    [Theory]
    [InlineData(20, 20, 200), InlineData(255, 230, 0), InlineData(120, 0, 20), InlineData(30, 185, 85)]
    public void App_colours_show_on_dark_and_light_bars(int r, int g, int b)
    {
        var colour = new Rgb((byte)r, (byte)g, (byte)b);
        Assert.True(AppColour.For(colour, false).ContrastWith(new Rgb(28, 28, 30)) >= 3);
        Assert.True(AppColour.For(colour, true).ContrastWith(new Rgb(243, 243, 245)) >= 3);
    }

    [Fact]
    public void Colours_survive_the_trip_through_hue_and_back()
    {
        foreach (var c in new[] { new Rgb(12, 200, 90), new Rgb(255, 0, 0), new Rgb(90, 90, 90), new Rgb(10, 20, 250) })
        {
            var (h, s, l) = c.ToHsl();
            var back = Rgb.FromHsl(h, s, l);
            Assert.True(Math.Abs(back.R - c.R) <= 1 && Math.Abs(back.G - c.G) <= 1 && Math.Abs(back.B - c.B) <= 1);
        }
    }

    [Fact]
    public void Applying_a_look_turns_it_on()
    {
        var settings = AppSettings.LoadFrom(PathOf("settings.json"));
        foreach (var look in Look.All)
        {
            look.Apply(settings);
            Assert.Single(Look.All, l => l.IsOn(settings));
            Assert.True(look.IsOn(settings));
        }
    }

    [Fact]
    public void The_old_default_highlight_becomes_the_new_one_once()
    {
        File.WriteAllText(PathOf("settings.json"), """{ "Highlight": "Blue", "BarSize": 1.1 }""");
        Assert.Equal(HighlightOption.AppColour, AppSettings.LoadFrom(PathOf("settings.json")).Highlight);
        File.WriteAllText(PathOf("settings.json"), """{ "Highlight": "Blue", "WelcomedFor": "1.0.0" }""");
        Assert.Equal(HighlightOption.Blue, AppSettings.LoadFrom(PathOf("settings.json")).Highlight);
    }

    private static byte[] Pixels(params (byte R, byte G, byte B, int Count)[] parts) =>
        [.. parts.SelectMany(p => Enumerable.Repeat(new byte[] { p.B, p.G, p.R, 255 }, p.Count)).SelectMany(x => x)];
}
