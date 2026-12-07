using Jega.Core;

namespace Jega.Core.Tests;

// When the lot boundary region still follows the site (LotEdgeCommand.Stale asks LotEdge.OnLot).
public class LotEdgeTests
{
    private static readonly PointMm[] Lot = [new(100_000, 50_000), new(120_000, 50_000), new(120_000, 65_000), new(100_000, 65_000)];

    private static PointMm[] Moved(IEnumerable<PointMm> ring, double dx, double dy) => [.. ring.Select(p => new PointMm(p.X + dx, p.Y + dy))];

    [Fact]
    public void All_in_place_is_on_the_lot() => Assert.True(LotEdge.OnLot(Lot, Lot));

    [Fact]
    public void Moved_5_mm_or_more_along_an_axis_is_not()
    {
        Assert.True(LotEdge.OnLot(Moved(Lot, 4.9, -4.9), Lot));
        Assert.False(LotEdge.OnLot(Moved(Lot, 5, 0), Lot));
        Assert.False(LotEdge.OnLot(Moved(Lot, 0, -5), Lot));
        Assert.False(LotEdge.OnLot(Moved(Lot, 3_000, 0), Lot));
    }

    // Per axis, not by distance: 4.9 mm both ways is 6.9 mm off and still on the corner.
    [Fact]
    public void The_tolerance_is_per_axis() => Assert.True(LotEdge.OnLot([new(100_004.9, 50_004.9)], Lot));

    // One corner is enough: a region sharing a single corner with the lot, the rest drawn elsewhere, still follows.
    [Fact]
    public void One_corner_in_common_is_enough()
    {
        PointMm[] other = [new(100_000, 50_000), new(90_000, 50_000), new(90_000, 40_000), new(100_000, 40_000)];
        Assert.True(LotEdge.OnLot(other, Lot));
    }

    // Mirrored about the lot's west side: only the two corners on it are shared, and that is enough.
    [Fact]
    public void Mirrored_shares_its_axis_corners()
    {
        var mirrored = Lot.Select(p => new PointMm(200_000 - p.X, p.Y)).ToArray();
        Assert.True(LotEdge.OnLot(mirrored, Lot));
        Assert.False(LotEdge.OnLot(Moved(mirrored, -1_000, 0), Lot));
    }

    // The holes' loops start on the holes' corners, not the lot's: the outer loop's starts carry it.
    [Fact]
    public void A_hole_s_loop_changes_nothing()
    {
        PointMm[] hole = [new(105_000, 55_000), new(108_000, 55_000), new(108_000, 58_000)];
        Assert.True(LotEdge.OnLot([.. Lot, .. hole], Lot));
        Assert.False(LotEdge.OnLot(hole, Lot));
    }

    [Fact]
    public void Nothing_drawn_or_no_corners_is_not_on_the_lot()
    {
        Assert.False(LotEdge.OnLot([], Lot));
        Assert.False(LotEdge.OnLot(Lot, []));
    }
}
