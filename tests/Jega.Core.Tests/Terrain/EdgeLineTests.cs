using Jega.Core;

namespace Jega.Core.Tests;

// The lot's edge as the Toposolid's boundary is measured against (ToposolidCheck): where on it a point lies, and the
// terrain's height there.
public class EdgeLineTests
{
    // A 10 m square rising 1 mm per mm of x on its south side, and a 2 m hole in it.
    private static readonly PointMm3[] Square = [new(0, 0, 0), new(5000, 0, 5000), new(10000, 0, 10000), new(10000, 10000, 10000), new(0, 10000, 0)];
    private static readonly PointMm3[] Hole = [new(4000, 4000, 100), new(6000, 4000, 100), new(6000, 6000, 300), new(4000, 6000, 300)];
    private static readonly EdgeLine Line = new([.. Square, .. Hole], [5, 4]);

    [Fact]
    public void A_spot_on_a_side_has_the_height_between_its_two_points()
    {
        var spot = Line.On(2500, 3, 10)!.Value;
        Assert.Equal((0, 2500.0, 2500.0, 3.0), (spot.Ring, Math.Round(spot.Along, 9), Math.Round(spot.Z, 9), Math.Round(spot.Off, 9)));
        Assert.Null(Line.On(2500, 11, 10));
    }

    // The ring closes back to its first point, and a hole is a ring of its own, not joined to the lot's.
    [Fact]
    public void Each_ring_closes_on_itself()
    {
        var back = Line.On(0, 4000, 10)!.Value;
        Assert.Equal((0, 36000.0, 0.0), (back.Ring, Math.Round(back.Along, 9), back.Z));
        Assert.Equal(40000, Line.Length(0));
        var hole = Line.On(4000, 5000, 10)!.Value;
        Assert.Equal((1, 7000.0, 200.0), (hole.Ring, hole.Along, hole.Z));
        Assert.Equal((1, 0.0), (Line.RingOf(5), Line.Along(5)));
        Assert.Equal(8000, Line.Length(1));
    }

    [Fact]
    public void The_nearest_side_wins_at_a_corner()
    {
        var spot = Line.On(9998, 6000, 10)!.Value;
        Assert.Equal((10000.0 + 6000, 2.0), (Math.Round(spot.Along, 9), Math.Round(spot.Off, 9)));
    }

    [Fact]
    public void The_cell_size_never_changes_what_is_found()
    {
        (double X, double Y)[] asked = [(2500, 3), (9998, 6000), (4001, 4999), (5000, 5000), (-3, 2000), (10006, 9000)];
        var found = asked.Select(a => Line.On(a.X, a.Y, 10)).ToList();
        foreach (var cell in new[] { 1.0, 7, 300, 50_000 })
        {
            var line = new EdgeLine([.. Square, .. Hole], [5, 4], cell);
            Assert.Equal(found, asked.Select(a => line.On(a.X, a.Y, 10)).ToList());
        }
    }

    [Fact]
    public void The_rings_must_be_the_edge()
    {
        Assert.Throws<ArgumentException>(() => new EdgeLine(Square, [4]));
        Assert.Equal(1, new EdgeLine(Square, [5]).Rings);
    }
}
