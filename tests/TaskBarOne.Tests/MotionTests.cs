using TaskBarOne.Display;
using TaskBarOne.Fan;
using TaskBarOne.Settings;
using TaskBarOne.WindowMotion;

namespace TaskBarOne.Tests;

public class MotionTests
{
    [Fact]
    public void The_fan_bends_and_leans_more_the_further_out_it_is()
    {
        Assert.Equal((0, 0, 0), FanMath.At(0));
        var (near, far) = (FanMath.At(200), FanMath.At(600));
        Assert.True(far.Aside > 3 * near.Aside && far.Away > near.Away && far.Lean > near.Lean);
        Assert.InRange(far.Lean, 5, 20);
    }

    [Theory]
    [InlineData(500, 10, 8)]
    [InlineData(500, 3, 3)]
    [InlineData(20, 5, 1)] // never none at all
    [InlineData(500, 0, 0)]
    public void The_fan_holds_what_fits(double room, int entries, int shown) => Assert.Equal(shown, FanMath.Fitting(room, 60, 60, entries));

    [Fact]
    public void The_fan_ends_open_and_closed()
    {
        Assert.Equal((0, 1), (FanMath.Unfold(0), FanMath.Unfold(1)));
        Assert.Equal((1, 0), (FanMath.Fold(0), FanMath.Fold(1)));
        Assert.InRange(FanMath.Unfold(0.999), 0.99, 1.01); // no jump at the end
    }

    public static TheoryData<WindowOpening> Openings => [.. Enum.GetValues<WindowOpening>()];
    public static TheoryData<WindowFocus> Focuses => [.. Enum.GetValues<WindowFocus>()];

    // A window left a pixel out of place would be a bug people live with every day.
    [Theory, MemberData(nameof(Openings))]
    public void An_opening_window_always_ends_exactly_at_home(WindowOpening style)
    {
        Assert.Equal((0, 0), MotionPath.Opening(style, 1));
        Assert.Equal((0, 0), MotionPath.Opening(style, 7));
        var (x, y) = MotionPath.Opening(style, 0.99);
        Assert.True(Math.Abs(x) < 0.5 && Math.Abs(y) < 0.5, $"{style} jumps {x},{y} at the end");
    }

    [Theory, MemberData(nameof(Focuses))]
    public void A_window_switched_to_is_never_drawn_smaller_than_it_is(WindowFocus style)
    {
        for (double t = 0; t <= 1.1; t += 0.01) Assert.InRange(MotionPath.Focus(style, t), 1, 1.05);
        Assert.Equal(1, MotionPath.Focus(style, 1));
    }

    private static readonly MonitorMove.Box Main = new(0, 0, 2560, 1392), Second = new(2560, 0, 4480, 1032);

    [Fact]
    public void A_window_in_the_middle_or_in_a_corner_stays_there_on_another_monitor()
    {
        Assert.Equal(new MonitorMove.Box(3020, 216, 4020, 816), MonitorMove.Fit(new(780, 396, 1780, 996), Main, Second));
        Assert.Equal(new MonitorMove.Box(3480, 432, 4480, 1032), MonitorMove.Fit(new(1560, 792, 2560, 1392), Main, Second));
    }

    [Fact]
    public void A_window_too_large_for_the_other_monitor_is_made_to_fit()
    {
        Assert.Equal(Second, MonitorMove.Fit(new(100, 0, 2500, 1300), Main, Second));
        Assert.Equal(750, MonitorMove.Fit(new(780, 396, 1780, 996), Main, Second, 0.75).Width); // scaled differently
    }

    [Fact]
    public void A_window_partly_off_its_monitor_ends_up_whole()
    {
        var moved = MonitorMove.Fit(new(-300, -50, 700, 550), Main, Second);
        Assert.Equal((Second.Left, Second.Top), (moved.Left, moved.Top));
    }
}
