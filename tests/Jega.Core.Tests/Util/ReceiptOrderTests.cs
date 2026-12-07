namespace Jega.Core.Tests;

public class ReceiptOrderTests
{
    // Load from Address in a model with a Toposolid: the step before the work direction and floor lines, unnumbered.
    [Fact]
    public void A_lone_step_comes_before_the_next_lines_without_a_number()
    {
        var shown = ReceiptOrder.Shown(["Neighbours removed"], ["Press Refresh"], ["Work Direction …", null, "Is your floor at 0?"]);
        Assert.Equal(["Neighbours removed", "Press Refresh", "Work Direction …", "Is your floor at 0?"], shown);
    }

    [Fact]
    public void Two_steps_are_numbered()
    {
        var shown = ReceiptOrder.Shown([], ["Import by hand", "Press Refresh"], ["Is your floor at 0?"]);
        Assert.Equal(["1. Import by hand", "2. Press Refresh", "Is your floor at 0?"], shown);
    }

    [Fact]
    public void Empty_lines_are_left_out()
    {
        var shown = ReceiptOrder.Shown([null, " ", "Loaded"], [], [null]);
        Assert.Equal(["Loaded"], shown);
    }
}
