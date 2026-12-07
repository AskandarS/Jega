using Jega.Core;

namespace Jega.Core.Tests;

public class TolerancesTests
{
    // Code that measures in metres divides the mm by 1000: the same double as the metres written out, to the bit.
    [Fact]
    public void In_metres_they_are_the_numbers_written_out()
    {
        Assert.Equal(0.001, Tolerances.SamePlaceMm / 1000);
        Assert.Equal(0.005, Tolerances.ShownMoveMm / 1000);
        Assert.Equal(0.01, Tolerances.SharedEdgeMm / 1000);
        Assert.Equal(0.05, Tolerances.RoofOnBuildingMm / 1000);
    }
}
