using System.Globalization;

namespace Jega.Core.Tests;

// The fingerprint decides whether a Toposolid the user worked on is kept or made again: its text must never change by
// accident. The expected hashes are SHA-256 of the text written out here by hand.
public class ToposolidInputsTests
{
    private static readonly PointMm[] Square = [new(0, 0), new(2400, 0), new(2400, 2400), new(0, 2400)];

    [Fact]
    public void TheFingerprintIsTheHashOfTheLotThePointsAndTheThickness()
    {
        // Whole mm, rounded half to even, and a negative half to "-0":
        // "0,0;2400,0;2400,2400;0,2400;|0,2,10000;2,-0,10000;|200".
        var terrain = new LotTerrainResult([new PointMm3(0.5, 1.5, 10000.4)], [new PointMm3(2.5, -0.5, 9999.5)]);
        Assert.Equal("2FF11A18D3C7376D386A0C1705E8979182E5849EC3015AC27360869B75157EE7",
            ToposolidInputs.SiteInputs(Square, terrain, 200));
    }

    [Fact]
    public void AFingerprintWithoutPoints() =>
        // "0,0;10,0;0,10;||150"
        Assert.Equal("18E8CF6EC7076542789CA83E60F857BF4E5F796DE30CAE6EA341BA1C8E2E0163",
            ToposolidInputs.SiteInputs([new(0, 0), new(10, 0), new(0, 10)], new LotTerrainResult([], []), 150));

    [Fact]
    public void TheFingerprintChangesWithTheThicknessAndAPoint()
    {
        var terrain = new LotTerrainResult([new PointMm3(0, 0, 10000)], [new PointMm3(400, 400, 10100)]);
        var moved = new LotTerrainResult([new PointMm3(0, 0, 10000)], [new PointMm3(400, 400, 10101)]);
        var print = ToposolidInputs.SiteInputs(Square, terrain, 200);
        Assert.NotEqual(print, ToposolidInputs.SiteInputs(Square, terrain, 250));
        Assert.NotEqual(print, ToposolidInputs.SiteInputs(Square, moved, 200));
    }

    // The points it is made with, not all the edge's: fewer sent is another Toposolid, all of them sent is the same.
    [Fact]
    public void TheFingerprintIsOfTheEdgePointsSent()
    {
        PointMm3[] edge = [new(0, 0, 10000), new(1200, 0, 10000), new(2400, 0, 10000)];
        var all = new LotTerrainResult(edge, []);
        var print = ToposolidInputs.SiteInputs(Square, all, 200);
        Assert.NotEqual(print, ToposolidInputs.SiteInputs(Square, all with { EdgeSent = [0, 2] }, 200));
        Assert.Equal(print, ToposolidInputs.SiteInputs(Square, all with { EdgeSent = [0, 1, 2] }, 200));
        // As an earlier Jega had it, all edge points sent, whichever are sent now.
        Assert.Equal(print, ToposolidInputs.EarlierSiteInputs(Square, all with { EdgeSent = [0, 2] }, 200, TerrainGrid.FromNodes(0, 0, 400, new double[7, 7])));
    }

    // As an earlier Jega had it inside too: every node at its spacing, row by row, however few are sent now. Its
    // default was 800 mm, so today's default is compared with 800 mm, a spacing chosen in Settings with itself.
    [Fact]
    public void The_earlier_fingerprint_has_every_node_inside_at_the_spacing_then()
    {
        var nodes = new double[12, 12];
        for (var i = 0; i < 12; i++)
        {
            for (var j = 0; j < 12; j++)
            {
                nodes[i, j] = 10_000 + 300 * Math.Sin(i / 2.0) * Math.Cos(j / 3.0);
            }
        }
        var grid = TerrainGrid.FromNodes(0, 0, 400, nodes);
        PointMm[] lot = [new(300, 300), new(4100, 300), new(4100, 4100), new(300, 4100)];
        string Then(int step) => ToposolidInputs.SiteInputs(lot, LotTerrain.Compute(grid, lot, step, thin: false) with { EdgeSent = null }, 200);
        var thinned = LotTerrain.Compute(grid, lot);
        Assert.Equal(400, thinned.InteriorStepMm);
        Assert.True(thinned.Inside.Count < LotTerrain.Compute(grid, lot, thin: false).Inside.Count);
        Assert.Equal(Then(800), ToposolidInputs.EarlierSiteInputs(lot, thinned, 200, grid));
        Assert.NotEqual(ToposolidInputs.SiteInputs(lot, thinned, 200), ToposolidInputs.EarlierSiteInputs(lot, thinned, 200, grid));
        foreach (var chosen in new[] { 800, 1200 })
        {
            Assert.Equal(Then(chosen), ToposolidInputs.EarlierSiteInputs(lot, LotTerrain.Compute(grid, lot, chosen), 200, grid));
        }
    }

    [Theory]
    [InlineData(612345.4, 6123456.6, 12.34567, "612345,6123457,12.346")]
    [InlineData(-0.4, 2.5, 0, "-0,2,0")]
    public void ThePlaceIsInvariantText(double x, double y, double angle, string expected)
    {
        var before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("da-DK");
        try
        {
            Assert.Equal(expected, ToposolidInputs.Place(x, y, angle));
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [Fact]
    public void ThePlaceIsReadBack()
    {
        Assert.Equal((612345d, 6123457d, 12.346), ToposolidInputs.ParsePlace("612345,6123457,12.346"));
        Assert.Null(ToposolidInputs.ParsePlace("612345,6123457"));
        Assert.Null(ToposolidInputs.ParsePlace("a,b,c"));
        Assert.Null(ToposolidInputs.ParsePlace(""));
    }

    [Theory]
    [InlineData("3:0,10,20", "3:0,10,20", false)]
    [InlineData("3:0,11,20", "3:0,10,20", false)]   // a centimetre: a turn's float noise
    [InlineData("3:0,12,20", "3:0,10,20", true)]    // more: changed by hand
    [InlineData("4:0,0,10,20", "3:0,10,20", true)]  // a point added
    [InlineData("0", "0", false)]                   // no points either time
    [InlineData("0", "3:0,10,20", true)]
    [InlineData("3:0,12,30", "3:811EAE4EA03D062B", false)]  // recorded as a hash of the heights
    [InlineData("3:0,12,31", "3:811EAE4EA03D062B", true)]
    public void AShapeChangedByHandIsToldFromNoise(string now, string was, bool changed) =>
        Assert.Equal(changed, ToposolidInputs.ShapeChanged(now, was));

    [Fact]
    public void AShapeChangedIsSaidInTheLog()
    {
        var lines = new List<string>();
        using (Log.Capture(lines.Add))
        {
            ToposolidInputs.ShapeChanged("3:0,13,20", "3:0,10,20");
        }
        Assert.Contains(lines, l => l.Contains("Toposolid shape changed: 3 points, a height 3 cm off"));
    }

    // The shape and the record as ToposolidRecord and ExistingToposolid wrote and read them in Revit.
    [Fact]
    public void TheShapeIsTheHeightsAboveTheLowestInCentimetresInOrder()
    {
        Assert.Equal("4:0,0,0,2", ToposolidInputs.Shape([1015.1, 1000, 1004.9, 1000.2]));
        // Half a centimetre rounds to even, as Math.Round does.
        Assert.Equal("4:0,0,2,2", ToposolidInputs.Shape([25, 0, 15, 5]));
        Assert.Equal("0", ToposolidInputs.Shape([]));
    }

    [Fact]
    public void TheShapeIsTheSameUnderDanishCulture()
    {
        var before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("da-DK");
        try
        {
            Assert.Equal("1234:0", ToposolidInputs.Shape(Enumerable.Repeat(1.0, 1234).ToList())[..6]);
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [Fact]
    public void TheRecordIsTheInputsThenTheShape()
    {
        var inputs = ToposolidInputs.Inputs("AB12", "100,-200,12.5");
        Assert.Equal("AB12@100,-200,12.5", inputs);
        Assert.Equal(("AB12", "100,-200,12.5"), ToposolidInputs.SitePlace(inputs));
        Assert.Null(ToposolidInputs.SitePlace("AB12"));
        Assert.Null(ToposolidInputs.SitePlace("A@B@C"));
        var record = ToposolidInputs.Record(inputs, "3:0,1,2");
        Assert.Equal("AB12@100,-200,12.5#3:0,1,2", record);
        Assert.Equal((inputs, (string?)"3:0,1,2"), ToposolidInputs.ParseRecord(record));
        // From before the shape was recorded, and one that can't be read: the inputs, no shape.
        Assert.Equal((inputs, (string?)null), ToposolidInputs.ParseRecord(inputs));
        Assert.Equal(("A", (string?)null), ToposolidInputs.ParseRecord("A#B#C"));
    }
}
