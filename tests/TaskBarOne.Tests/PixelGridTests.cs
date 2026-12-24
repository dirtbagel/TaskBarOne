using TaskBarOne.Tasks;

namespace TaskBarOne.Tests;

public class PixelGridTests
{
    // Every taskbar size the slider offers, at each common scaling.
    [Fact]
    public void The_start_logo_fills_its_space_to_within_a_pixel()
    {
        foreach (double dpi in new[] { 1, 1.1, 1.25, 1.5, 1.75, 2 })
        {
            for (double size = 0.75; size <= 1.5; size += 0.01)
            {
                var (square, gap) = PixelGrid.StartMark(18, dpi * size);
                Assert.True(gap >= 1 && square > gap);
                Assert.InRange(18 * dpi * size - (2 * square + gap), -0.5, 1.5);
            }
        }
    }
}
