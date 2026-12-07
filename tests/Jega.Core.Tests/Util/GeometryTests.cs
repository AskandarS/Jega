namespace Jega.Core.Tests;

// The geometry the fetching and the drawing share, so they agree on a lot's box and what stands on it.
public class GeometryTests
{
    private static List<PointM> Ring(params (double X, double Y)[] points) => [.. points.Select(p => new PointM(p.X, p.Y))];

    private static readonly List<PointM> Lot = Ring((100, 200), (120, 200), (120, 230), (100, 230), (100, 200));

    [Fact]
    public void Bounds_is_the_smallest_box_round_the_points()
    {
        Assert.Equal((100.0, 200.0, 120.0, 230.0), Geometry.Bounds(Lot));
        Assert.Equal((-3.0, 1.0, 5.0, 7.0), Geometry.Bounds(Ring((5, 1), (-3, 7), (0, 2))));
    }

    [Fact]
    public void Open_drops_the_closing_point_only()
    {
        Assert.Equal(Lot[..4], Geometry.Open(Lot));
        var open = Lot[..4];
        var again = Geometry.Open(open);
        Assert.Equal(open, again);
        Assert.NotSame(open, again);
        Assert.Equal([new PointM(1, 2)], Geometry.Open(Ring((1, 2))));
    }

    // Callers tell outlines from holes and turn rings by the sign, so it is part of the answer.
    [Fact]
    public void Area_is_positive_counter_clockwise_and_negative_clockwise()
    {
        Assert.Equal(600, Geometry.Area(Lot), 9);
        Assert.Equal(-600, Geometry.Area(Enumerable.Reverse(Lot).ToList()), 9);
        Assert.Equal(600, Geometry.Area(Lot[..4]), 9);
        Assert.Equal(600_000_000, Geometry.Area(Lot[..4].Select(p => new PointMm(p.X * 1000, p.Y * 1000)).ToList()), 3);
        var hole = Ring((105, 205), (105, 215), (115, 215), (115, 205), (105, 205));
        Assert.Equal(500, Geometry.Area([Lot, hole]), 9);
    }

    // A building is the lot's when its middle is: one hanging over the edge still is, one in a hole (another parcel) isn't.
    [Fact]
    public void A_building_is_on_the_lot_when_its_middle_is()
    {
        List<PointM> Square(double x, double y, double side) => Ring((x, y), (x + side, y), (x + side, y + side), (x, y + side), (x, y));
        List<List<PointM>> lot = [Lot, Square(110, 220, 8)];
        Assert.True(Geometry.OnLot(Square(102, 203, 6), lot));
        Assert.True(Geometry.OnLot(Square(115, 203, 8), lot));
        Assert.False(Geometry.OnLot(Square(112, 222, 4), lot));
        Assert.False(Geometry.OnLot(Square(125, 205, 6), lot));
    }

    [Fact]
    public void A_window_is_the_lot_s_box_plus_the_margin_or_round_the_point_without_one()
    {
        Assert.Equal((90.0, 190.0, 130.0, 240.0), SiteContext.Window(Lot, 110, 215, 10));
        Assert.Equal((100.0, 205.0, 120.0, 225.0), SiteContext.Window(null, 110, 215, 10));
    }

    // Rings cut to the box (0, 0, 10, 10), the points in the order the cut gives them: the drawing's lots and areas
    // and the roofs' pieces are cut alike.
    private static readonly Dictionary<string, (List<PointM> Ring, List<PointM> Cut)> Clips = new()
    {
        ["inside"] = (Ring((2, 2), (8, 2), (5, 8)), Ring((2, 2), (8, 2), (5, 8))),
        ["outside"] = (Ring((20, 20), (30, 20), (25, 30)), []),
        ["the box itself"] = (Ring((0, 0), (10, 0), (10, 10), (0, 10)), Ring((0, 0), (10, 0), (10, 10), (0, 10))),
        ["over an edge"] = (Ring((5, 2), (15, 2), (15, 8), (5, 8)), Ring((5, 2), (10, 2), (10, 8), (5, 8))),
        ["over a corner"] = (Ring((5, 5), (15, 5), (15, 15), (5, 15)), Ring((5, 10), (5, 5), (10, 5), (10, 10))),
        ["slanting over a corner"] = (Ring((2, 2), (14, 2), (2, 14)), Ring((2, 10), (2, 2), (10, 2), (10, 6), (6, 10))),
        ["round the box"] = (Ring((-5, -5), (15, -5), (15, 15), (-5, 15)), Ring((0, 10), (0, 0), (10, 0), (10, 10))),
        ["touching a corner"] = (Ring((10, 10), (14, 10), (10, 14)), Ring((10, 10), (10, 10), (10, 10), (10, 10))),
    };

    public static TheoryData<string> ClipCases => [.. Clips.Keys];

    [Theory]
    [MemberData(nameof(ClipCases))]
    public void A_ring_is_cut_to_the_box(string name)
    {
        var (ring, cut) = Clips[name];
        AssertClose(cut, Geometry.ClipRing(ring, (0, 0, 10, 10)));
    }

    private static void AssertClose(List<PointM> expected, List<PointM> actual)
    {
        Assert.Equal(expected.Count, actual.Count);
        for (var i = 0; i < expected.Count; i++)
        {
            Assert.Equal(expected[i].X, actual[i].X, 1e-9);
            Assert.Equal(expected[i].Y, actual[i].Y, 1e-9);
        }
    }
}
