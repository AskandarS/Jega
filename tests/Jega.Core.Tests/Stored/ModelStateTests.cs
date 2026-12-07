namespace Jega.Core.Tests;

public class ModelStateTests
{
    private static ModelState With(SiteData? site) => new(new ProjectOptions(), false, site, null, null, null, null);

    [Fact]
    public void The_origin_is_the_address_point_rounded()
    {
        var state = With(new SiteData("Skagens Museum", [], null, 595128.91, 6399156.18));
        Assert.Equal(new PointM(595129.0, 6399156.0), state.Origin);
        var at = state.AddressMm!.Value;
        Assert.Equal(-90, at.X, 6);
        Assert.Equal(180, at.Y, 6);
    }

    // A terrain of one's own: no site, or one kept without its address point.
    [Fact]
    public void Without_an_address_point_there_is_no_origin()
    {
        Assert.Null(With(null).Origin);
        Assert.Null(With(null).AddressMm);
        var noPoint = With(new SiteData("Egen", [], null, null, 6399156.18));
        Assert.Null(noPoint.Origin);
        Assert.Null(noPoint.AddressMm);
    }
}
