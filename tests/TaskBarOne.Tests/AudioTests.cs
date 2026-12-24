using TaskBarOne.Status;

namespace TaskBarOne.Tests;

public class AudioTests
{
    private const string Firefox = @"C:\Program Files\Mozilla Firefox\firefox.exe", Steam = @"C:\Program Files (x86)\Steam\steam.exe",
        Explorer = @"C:\Windows\explorer.exe";

    [Fact]
    public void An_apps_own_sound_is_its_own() => Assert.True(AudioMatch.Owns(10, "", [], [10], [Firefox]));

    [Fact]
    public void So_is_its_helpers()
    {
        Assert.True(AudioMatch.Owns(11, Firefox, [], [10], [Firefox]));
        Assert.True(AudioMatch.Owns(11, @"C:\Program Files\Mozilla Firefox\plugin-container.exe", [10], [10], [Firefox]));
        Assert.True(AudioMatch.Owns(11, @"C:\Program Files (x86)\Microsoft\EdgeWebView\msedgewebview2.exe", [12, 10], [10], [Steam]));
    }

    [Fact]
    public void What_an_app_merely_started_is_not()
    {
        Assert.False(AudioMatch.Owns(11, @"D:\Games\Portal\portal.exe", [10], [10], [Steam]));
        Assert.False(AudioMatch.Owns(11, Firefox, [10], [10], [Explorer]));
        Assert.False(AudioMatch.Owns(11, @"C:\Windows\System32\thing.exe", [10], [10], [Explorer]));
        Assert.False(AudioMatch.Owns(11, "", [10], [10], [Steam]));
    }
}
