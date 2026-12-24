using System.Text.Json.Nodes;
using TaskBarOne.Saving;

namespace TaskBarOne.Tests;

public class BackupTests : TempFolder
{
    [Fact]
    public void Settings_and_pins_come_back_as_they_were()
    {
        File.WriteAllText(PathOf("settings.json"), """{ "BarSize": 1.2, "Theme": "Light" }""");
        File.WriteAllText(PathOf("pins.json"), """{ "Version": 1, "Pins": [] }""");
        Backup.Write(Folder, "1.0.0", PathOf("backup.json"));
        File.WriteAllText(PathOf("settings.json"), "{}");
        File.Delete(PathOf("pins.json"));

        Backup.Restore(Backup.Read(PathOf("backup.json"))!, Folder);

        Assert.Equal(1.2, (double)JsonNode.Parse(File.ReadAllText(PathOf("settings.json")))!["BarSize"]!);
        Assert.Equal(1, (int)JsonNode.Parse(File.ReadAllText(PathOf("pins.json")))!["Version"]!);
    }

    [Theory]
    [InlineData("not json"), InlineData("[1]"), InlineData("""{ "settings.json": {} }"""), InlineData("""{ "TaskBarOne": "1.0.0", "settings.json": 5 }""")]
    public void Other_files_are_not_taken_for_backups(string content)
    {
        File.WriteAllText(PathOf("other.json"), content);
        Assert.Null(Backup.Read(PathOf("other.json")));
    }
}

public class RestartTests
{
    [Theory]
    [InlineData(0u, 0, 0, false)]           // quit
    [InlineData(1u, 0, 0, false)]           // Task Manager's End task
    [InlineData(uint.MaxValue, 0, 0, false)] // Stop-Process
    [InlineData(64u, 0, 9, true)]           // asked for, after a restore
    [InlineData(0xE0434352u, 0, 0, true)]   // a crash
    [InlineData(0xC0000005u, 0, 2, true)]
    [InlineData(0xC0000005u, 0, 3, false)]  // crashing over and over
    [InlineData(0xC0000005u, 60, 3, true)]  // it ran for an hour first
    [InlineData(0xC000013Au, 0, 0, false)]  // signing out
    public void Only_crashes_and_requests_start_it_again(uint exitCode, int minutes, int restarts, bool again) =>
        Assert.Equal(again, RestartRules.ShouldStartAgain(exitCode, TimeSpan.FromMinutes(minutes), restarts));
}
