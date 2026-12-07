using Jega.Core;

namespace Jega.Core.Tests;

public class ProjectOriginTests
{
    [Fact]
    public void Skagens_Museum_s_address_point_to_whole_metres() =>
        Assert.Equal(new PointM(595129.0, 6399156.0), ProjectOrigin.Of(595128.91, 6399156.18));

    // A half goes up, not to the even metre (Math.Round's default).
    [Theory]
    [InlineData(595124.5, 595125.0)]
    [InlineData(595125.5, 595126.0)]
    [InlineData(595124.49, 595124.0)]
    [InlineData(595124.0, 595124.0)]
    public void A_half_goes_up(double e, double expected) =>
        Assert.Equal(new PointM(expected, expected), ProjectOrigin.Of(e, e));

    // The lot as it is kept: mm from the site's 0,0 to 0.1 mm, and back in UTM32 within that.
    [Fact]
    public void A_point_in_mm_from_the_sites_zero_and_back()
    {
        var zero = new PointM(595129.0, 6399156.0);
        var mm = ProjectOrigin.ToMm(zero, new PointM(595128.91234, 6399156.18));
        Assert.Equal((-87.7, 180.0), (mm.X, Math.Round(mm.Y, 6)));
        var back = ProjectOrigin.FromMm(zero, mm);
        Assert.Equal(595128.9123, back.X, 4);
        Assert.Equal(6399156.18, back.Y, 6);
    }

    // The conversions between m and mm to the bit, float noise and all.
    [Fact]
    public void The_conversions_between_metres_and_mm_to_the_bit()
    {
        var zero = new PointM(595129.0, 6399156.0);
        Assert.Equal(new PointMm(-89.99999996740371, 179.99999970197678), ProjectOrigin.AddressMm(595128.91, 6399156.18));
        Assert.Equal(new PointMm(-87.7, 180.0), ProjectOrigin.ToMm(zero, new PointM(595128.91234, 6399156.18)));
        Assert.Equal(new PointM(595128.91234000004, 6399156.18004), ProjectOrigin.FromMm(zero, new PointMm(-87.66, 180.04)));
    }
}
