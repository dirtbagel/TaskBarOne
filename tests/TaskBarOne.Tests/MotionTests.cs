using TaskBarOne.Display;
using TaskBarOne.Fan;
using TaskBarOne.Theme;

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

    // Choppiness and jolts, in numbers: no step may be out of proportion, and nothing may go past its end.
    [Theory, InlineData(60), InlineData(170)]
    public void Movement_is_even_and_never_goes_too_far(int hertz)
    {
        int steps = hertz / 5; // 200 ms
        foreach (var curve in new Func<double, double>[] { Curves.Out, Curves.InOut })
        {
            Assert.Equal((0, 1), (curve(0), curve(1)));
            for (int i = 1; i <= steps; i++) Assert.InRange(curve((double)i / steps) - curve((i - 1.0) / steps), 0, 3.0 / steps);
        }
    }

    [Fact]
    public void A_hop_starts_and_ends_at_rest()
    {
        Assert.Equal((0, 0), (Curves.Hop(0), Curves.Hop(1)));
        Assert.Equal(1, Curves.Hop(0.5), 6);
        Assert.True(Curves.Hop(0.01) < 0.002 && Curves.Hop(0.99) < 0.002);
    }

    [Theory, InlineData(5.9), InlineData(16.7), InlineData(40)]
    public void A_follower_arrives_without_overshooting_and_turns_without_a_jerk(double ms)
    {
        var f = new Follower(quickness: 24);
        double before = 0, time = 0;
        while (!f.Step(1, ms))
        {
            Assert.InRange(f.Value, before, 1);
            before = f.Value;
            Assert.True((time += ms) < 700);
        }
        Assert.Equal(1, f.Value);

        // Sent back half way: it slows down first.
        f = new Follower(24);
        for (double t = 0; t < 60; t += 6) f.Step(1, 6);
        double at = f.Value;
        f.Step(0, 1);
        Assert.True(Math.Abs(f.Value - at) < 0.02);
    }

    [Fact]
    public void A_trembling_hand_moves_nothing_and_a_deliberate_move_is_followed_without_a_leap()
    {
        double held = 100;
        foreach (double wander in new[] { 101.0, 98, 103, 97, 100, 104, 96 }) held = Curves.Towed(held, wander, 4);
        Assert.Equal(100, held);

        double most = 0;
        for (double cursor = 100; cursor <= 200; cursor++)
        {
            double next = Curves.Towed(held, cursor, 4);
            (most, held) = (Math.Max(most, next - held), next);
        }
        Assert.Equal((1, 196), (most, held));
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
