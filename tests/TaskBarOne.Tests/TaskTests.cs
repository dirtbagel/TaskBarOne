using TaskBarOne.Shell;
using TaskBarOne.Tasks;

namespace TaskBarOne.Tests;

public class TaskTests
{
    [Theory]
    [InlineData(440, 10, 10)] // exactly
    [InlineData(439, 10, 8)]  // one too many: two make way, one of them for the button
    [InlineData(1000, 3, 3)]
    [InlineData(10, 5, 1)]    // never none at all
    [InlineData(10, 0, 0)]
    public void Apps_that_do_not_fit_are_tucked_away(double room, int apps, int shown) =>
        Assert.Equal(shown, OverflowMath.Fitting(room, Enumerable.Repeat(44.0, apps).ToList(), 44));

    [Fact]
    public void Dividers_take_less_room_than_apps() =>
        Assert.Equal(3, OverflowMath.Fitting(44 + 44 + 10 + 44, [44, 10, 44, 44, 44], 44));

    // Well-known names, listed by people who examine these files.
    [Theory]
    [InlineData("Microsoft.Windows.Explorer", "f01b4d95cf55d32a")]
    [InlineData("Chrome", "5d696d521de238c3")]
    public void Jump_list_files_are_named_as_Windows_names_them(string appId, string name) =>
        Assert.Equal(name + ".customDestinations-ms", JumpListName.For(appId));
}
