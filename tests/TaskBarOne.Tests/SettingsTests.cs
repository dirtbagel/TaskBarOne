using TaskBarOne.Settings;

namespace TaskBarOne.Tests;

public class SettingsTests : TempFolder
{
    private AppSettings Load(string json)
    {
        File.WriteAllText(PathOf("settings.json"), json);
        return AppSettings.LoadFrom(PathOf("settings.json"));
    }

    [Theory]
    [InlineData("\"IconSize\": \"Huge\"")]
    [InlineData("\"IconSize\": 99")]
    [InlineData("\"BarStyle\": \"Mica\"")]
    [InlineData("\"DockMargin\": \"wide\"")]
    [InlineData("\"Magnify\": null")]
    [InlineData("\"Stacks\": null")]
    [InlineData("\"PingHost\": null")]
    [InlineData("\"Widgets\": \"none\"")]
    public void One_bad_value_costs_only_itself(string bad)
    {
        string original = $$"""{ "Layout": "Dock", {{bad}}, "BarSize": 1.2 }""";
        var settings = Load(original);

        Assert.Equal(LayoutOption.Dock, settings.Layout);
        Assert.Equal(1.2, settings.BarSize);
        Assert.Equal(IconSizeOption.Medium, settings.IconSize);
        Assert.Equal(BarStyleOption.Solid, settings.BarStyle);
        Assert.Equal("1.1.1.1", settings.PingHost);
        Assert.Empty(settings.Stacks);
        Assert.Equal(original, File.ReadAllText(PathOf("settings.damaged.json")));
    }

    [Fact]
    public void A_list_keeps_its_good_entries()
    {
        var settings = Load("""
            { "Stacks": [ { "Path": "C:\\One" }, { "Path": "C:\\Two", "Sort": "Size" }, { "Path": null }, {}, null, 7,
                          { "Path": "C:\\Three", "Sort": "Name" } ] }
            """);

        Assert.Equal([new FolderStack(@"C:\One"), new FolderStack(@"C:\Three", StackSort.Name)], settings.Stacks);
    }

    [Theory]
    [InlineData("{ \"Layout\": \"Dock\", \"BarSi")]
    [InlineData("")]
    [InlineData("[]")]
    public void An_unreadable_file_is_kept_before_starting_afresh(string broken)
    {
        Assert.Equal(LayoutOption.Bar, Load(broken).Layout);
        Assert.Equal(broken, File.ReadAllText(PathOf("settings.damaged.json")));
    }

    [Fact]
    public void A_good_file_is_left_alone()
    {
        Load("""{ "Layout": "Dock" }""").BarSize = 1.3;

        var again = AppSettings.LoadFrom(PathOf("settings.json"));
        Assert.Equal(LayoutOption.Dock, again.Layout);
        Assert.Equal(1.3, again.BarSize);
        Assert.False(File.Exists(PathOf("settings.damaged.json")));
    }

    [Fact]
    public void A_retired_setting_is_dropped_quietly()
    {
        Assert.Equal(LayoutOption.Dock, Load("""{ "Layout": "Dock", "SomethingOld": 1 }""").Layout);
        Assert.DoesNotContain("SomethingOld", File.ReadAllText(PathOf("settings.json")));
        Assert.False(File.Exists(PathOf("settings.damaged.json")));
    }

    // As when a setting rebuilds the bars: the app hears first and closes the old bar, which must then hear nothing.
    [Fact]
    public void A_listener_removed_during_a_change_is_not_told_about_it()
    {
        var settings = Load("{}");
        int heard = 0;
        void ClosedBar(object? sender, System.ComponentModel.PropertyChangedEventArgs e) => heard++;
        settings.PropertyChanged += (_, _) => settings.PropertyChanged -= ClosedBar;
        settings.PropertyChanged += ClosedBar;

        settings.Position = PositionOption.Top;

        Assert.Equal(0, heard);
    }

    [Fact]
    public void Monitor_choices_move_from_the_display_number_to_the_screen_itself()
    {
        var settings = Load("""{ "Monitors": [ { "Id": "\\\\.\\DISPLAY1", "AutoHide": true, "OverWindows": false } ] }""");

        settings.AdoptMonitorIds([(@"\\.\DISPLAY1", "main"), (@"\\.\DISPLAY2", "second")]);
        settings.AdoptMonitorIds([(@"\\.\DISPLAY1", "second"), (@"\\.\DISPLAY2", "main")]); // replugged: numbers swapped

        Assert.True(settings.OptionsFor("main").AutoHide);
        Assert.False(settings.OptionsFor("second").AutoHide);
        Assert.True(AppSettings.LoadFrom(PathOf("settings.json")).OptionsFor("main").AutoHide);
    }
}
