using TaskBarOne.Pins;

namespace TaskBarOne.Tests;

public class AppMatchTests
{
    private const string Edge = @"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe";
    private const string Proxy = @"C:\Program Files (x86)\Microsoft\Edge\Application\msedge_proxy.exe";
    private const string Firefox = @"C:\Program Files\Mozilla Firefox\firefox.exe";
    private const string WebApp = "MSEdge._crx_abcdefgh";
    private static readonly AppFacts Discord = new("", @"C:\Users\me\Discord\Update.exe", "--processStart Discord.exe");
    private const string DiscordWindow = @"C:\Users\me\Discord\app-1.0.9\Discord.exe";

    [Fact]
    public void A_web_app_has_its_own_icon_not_its_browsers()
    {
        var edgePin = new AppFacts("MSEdge", Edge, "");
        var webAppPin = new AppFacts(WebApp, Proxy, "--app-id=abcdefgh");

        Assert.True(AppMatch.Owns(edgePin, "MSEdge", Edge));
        Assert.True(AppMatch.Owns(new AppFacts("", Edge, ""), "MSEdge", Edge));
        Assert.False(AppMatch.Owns(edgePin, WebApp, Edge));
        Assert.True(AppMatch.Owns(webAppPin, WebApp, Edge));
        Assert.False(AppMatch.Owns(webAppPin, "MSEdge", Edge));
        // Pinned by an older version from one of its windows: the browser's program with the web app's ID.
        Assert.False(AppMatch.Owns(new AppFacts(WebApp, Edge, ""), "MSEdge", Edge));
    }

    [Fact]
    public void Launchers_and_explorer_still_find_their_windows()
    {
        Assert.True(AppMatch.Owns(Discord, "", DiscordWindow));
        Assert.False(AppMatch.Owns(Discord, "", @"C:\Elsewhere\Discord.exe"));
        Assert.True(AppMatch.Owns(new AppFacts("Microsoft.Windows.Explorer", "", ""), "", @"C:\Windows\explorer.exe"));
        Assert.False(AppMatch.Owns(new AppFacts("", "", ""), "", Firefox));
    }

    [Fact]
    public void The_same_app_pinned_twice_is_one_app()
    {
        var fromWindow = new AppFacts("308046B0AF4A39CB", Firefox, "");
        var shortcut = new AppFacts("", Firefox, "");

        Assert.True(AppMatch.SameApp(fromWindow, shortcut));
        Assert.True(AppMatch.SameApp(shortcut, fromWindow));
        Assert.True(AppMatch.SameApp(Discord, new AppFacts("", DiscordWindow, "")));
        Assert.True(AppMatch.SameApp(new AppFacts("", DiscordWindow, ""), Discord));
    }

    [Fact]
    public void Different_things_in_one_program_stay_apart()
    {
        var firefox = new AppFacts("", Firefox, "");
        Assert.False(AppMatch.SameApp(firefox, new AppFacts("", Firefox, "-P work")));
        Assert.False(AppMatch.SameApp(new AppFacts("", Firefox, "-P home"), new AppFacts("", Firefox, "-P work")));
        Assert.False(AppMatch.SameApp(new AppFacts("MSEdge", Edge, ""), new AppFacts(WebApp, Proxy, "--app-id=abcdefgh")));
        Assert.False(AppMatch.SameApp(new AppFacts("", "", ""), new AppFacts("", "", "")));
    }
}
