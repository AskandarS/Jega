using Jega.Core;

namespace Jega.Core.Tests;

// The chains TerrainLines.Chains made in Revit, worked out by hand from its loop.
public class LineChainsTests
{
    private static List<List<(int Line, bool Reversed)>> Join(double tolerance, params (double X1, double Y1, double X2, double Y2)[] lines) =>
        LineChains.Join(lines.Select(l => (new PointMm(l.X1, l.Y1), new PointMm(l.X2, l.Y2))).ToList(), tolerance);

    [Fact]
    public void AnOpenChainStartsAtAFreeStart() =>
        Assert.Equal([[(1, false), (0, false)]], Join(1, (2000, 0, 2000, 1000), (0, 0, 2000, 0)));

    [Fact]
    public void ALineDrawnTheOtherWayIsReversed() =>
        Assert.Equal([[(0, false), (1, true)]], Join(1, (0, 0, 2000, 0), (2000, 1000, 2000, 0)));

    [Fact]
    public void WithNoFreeStartItStartsAtAFreeEndReversed() =>
        Assert.Equal([[(0, true), (1, false)]], Join(1, (2000, 0, 0, 0), (2000, 0, 2000, 1000)));

    [Fact]
    public void AClosedChainRunsRoundOnce() =>
        Assert.Equal([[(0, false), (1, false), (2, false), (3, false)]],
            Join(1, (0, 0, 2000, 0), (2000, 0, 2000, 1000), (2000, 1000, 0, 1000), (0, 1000, 0, 0)));

    [Fact]
    public void ABranchSplitsIntoSeparateChains() =>
        Assert.Equal([[(0, true), (1, false)], [(2, false)]],
            Join(1, (0, 0, 1000, 0), (0, 0, 0, 1000), (0, 0, -1000, 0)));

    [Fact]
    public void TheSamePointWithinTheTolerancePerAxis()
    {
        Assert.Single(Join(1, (0, 0, 2000, 0), (2000.9, 0.9, 2000, 1000)));
        Assert.Equal(2, Join(1, (0, 0, 2000, 0), (2001.5, 0, 2000, 1000)).Count);
    }
}
