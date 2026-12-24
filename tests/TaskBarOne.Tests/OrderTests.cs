using TaskBarOne.Tasks;

namespace TaskBarOne.Tests;

public class OrderTests
{
    [Fact]
    public void A_group_stays_together_at_its_first_app()
    {
        // Upper case: in a group named after the letter.
        var order = BarOrder.Together(["x", "A1", "y", "B1", "A2", "z", "B2"], i => char.IsUpper(i[0]) ? i[..1] : "");
        Assert.Equal(["x", "A1", "A2", "y", "B1", "B2", "z"], order);
    }

    [Theory]
    [InlineData("a", "bca")]  // nothing to go before: the end
    [InlineData("a", "bac", "c")]
    [InlineData("c", "cab", "a")]
    [InlineData("ab", "cab")] // a whole group, still in its own order
    public void Moved_items_land_before_the_other(string moved, string result, string? before = null)
    {
        string[] order = ["a", "b", "c"];
        Assert.Equal(result, string.Concat(BarOrder.Moved(order, order.Where(moved.Contains).ToList(), before)));
    }

    [Theory]
    [InlineData(0.1, true, true, "Nothing")]
    [InlineData(0.5, true, true, "Group")]
    [InlineData(0.8, true, true, "Swap")]
    [InlineData(0.8, false, true, "Nothing")] // from the right, the far side is on the left
    [InlineData(0.2, false, true, "Swap")]
    [InlineData(0.4, true, false, "Nothing")]
    [InlineData(0.6, true, false, "Swap")]
    public void Dragging_over_an_app_first_offers_a_group(double into, bool fromLeft, bool canGroup, string act) =>
        Assert.Equal(act, BarOrder.Over(into, fromLeft, canGroup).ToString());
}
