using Jega.Core;

namespace Jega.Core.Tests;

public class ToposolidPointsTests
{
    private static List<PointMm3> Points(double y, int n) => [.. Enumerable.Range(0, n).Select(i => new PointMm3(i, y, 0))];

    [Fact]
    public void A_small_lot_goes_to_Create_whole()
    {
        Assert.Equal(8_782, ToposolidPoints.AtCreate(782 + 8_000));
    }

    [Fact]
    public void A_larger_lot_gives_Create_the_most_it_takes()
    {
        Assert.Equal(Config.Current.Terrain.MaxCreatePoints, ToposolidPoints.AtCreate(782 + 10_298));
        Assert.Equal(9_000, Config.Current.Terrain.MaxCreatePoints);
    }

    // The points sent are the edge's, then the inside's, so Create gets the edge first, and an edge over the limit has
    // its rest added before any point inside.
    [Fact]
    public void An_edge_over_the_limit_adds_the_rest_of_the_edge_first()
    {
        var (edge, inside) = (Points(0, 10_030), Points(1, 85_000));
        var sent = new LotTerrainResult(edge, inside).Sent;
        var atCreate = ToposolidPoints.AtCreate(sent.Count);
        Assert.Equal(edge.Take(9_000), sent.Take(atCreate));
        Assert.Equal(edge.Skip(9_000), sent.Skip(atCreate).Take(1_030));
        Assert.Equal(inside, sent.Skip(atCreate + 1_030));
    }

    [Fact]
    public void Exactly_at_the_limit_adds_nothing()
    {
        Assert.Equal(5, ToposolidPoints.AtCreate(5, most: 5));
        Assert.Equal(4, ToposolidPoints.AtCreate(5, most: 4));
    }

    [Fact]
    public void Create_needs_a_point()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ToposolidPoints.AtCreate(5, most: 0));
    }

    // The holes' edge points are edge points too: sent before any point inside, each point once.
    [Fact]
    public void A_lot_with_a_hole_sends_both_rings_before_the_inside()
    {
        var lines = new List<string>();
        for (var y = -1000; y <= 3000; y += 400)
        for (var x = -1000; x <= 3000; x += 400)
            lines.Add($"{x},{y},{10000 + x / 10 + y * y / 100_000}");
        PointMm[] lot = [new(0, 0), new(2400, 0), new(2400, 2400), new(0, 2400)];
        PointMm[] hole = [new(1000, 1000), new(1800, 1000), new(1800, 1800), new(1000, 1800)];
        var r = LotTerrain.Compute(TerrainGrid.Parse(string.Join('\n', lines)), lot, holes: [hole]);
        Assert.Contains(r.SentEdge, p => p.X == 1000 && p.Y == 1000);

        Assert.Equal(r.SentEdge, r.Sent.Take(r.SentEdge.Count));
        Assert.Equal(r.Inside, r.Sent.Skip(r.SentEdge.Count));
        Assert.Equal(r.SentEdge.Count + r.Inside.Count, r.Sent.Distinct().Count());
    }
}
