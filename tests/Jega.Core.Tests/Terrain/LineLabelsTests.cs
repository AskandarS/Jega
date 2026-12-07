using System.Globalization;
using Jega.Core;
using static Jega.Core.Tests.LineLevelsTests;

namespace Jega.Core.Tests;

// The texts Terrain Line writes, as TerrainLines.Label wrote them in Revit (worked out by hand from its expressions).
public class LineLabelsTests
{
    // East 2 m on the slope: 10000 at the start (lowest), 10200 at the end (highest), 100 ‰ uphill as drawn.
    private static LineLevelsResult East(double offset = 0) => LineLevels.Compute(Slope(), [Piece((0, 0), (2000, 0))], offset);

    [Fact]
    public void TheFullStyleMarksHighestAndLowest()
    {
        var r = East();
        Assert.True(LineLabels.Marked(r, full: true));
        Assert.Equal(["LOW 10.00", "HIGH 10.20"], r.Vertices.Select(v => LineLabels.Level(r, v, full: true)));
        Assert.Empty(LineLabels.Between(r, full: true));
    }

    [Fact]
    public void ElevationsOnlyHasNoMarks()
    {
        var r = East();
        Assert.False(LineLabels.Marked(r, full: false));
        Assert.Equal(["10.00", "10.20"], r.Vertices.Select(v => LineLabels.Level(r, v, full: false)));
    }

    [Fact]
    public void WithAnOffsetTheLevelAndTheTerrainInBrackets()
    {
        var r = East(offset: 150);
        Assert.Equal(["LOW 10.15 (10.00)", "HIGH 10.35 (10.20)"], r.Vertices.Select(v => LineLabels.Level(r, v, full: true)));
        Assert.Equal("← 200 mm · 100 ‰", LineLabels.Fall(r, 0, forward: true));
    }

    [Fact]
    public void UnderAMillimetreOfRiseIsNotMarked()
    {
        var r = LineLevels.Compute(Slope(), [Piece((0, 0), (0, 2000))]);
        Assert.False(LineLabels.Marked(r, full: true));
        Assert.Equal("10.00", LineLabels.Level(r, r.Vertices[0], full: true));
        Assert.Equal("0 mm · 0 ‰", LineLabels.Fall(r, 0, forward: true));
    }

    [Fact]
    public void TheArrowPointsDownhillWhicheverWayTheTextReads()
    {
        var r = East();
        Assert.Equal("← 200 mm · 100 ‰", LineLabels.Fall(r, 0, forward: true));
        Assert.Equal("→ 200 mm · 100 ‰", LineLabels.Fall(r, 0, forward: false));
        var back = LineLevels.Compute(Slope(), [Piece((2000, 0), (0, 0))]);
        Assert.Equal("→ 200 mm · 100 ‰", LineLabels.Fall(back, 0, forward: true));
    }

    [Fact]
    public void TheFallIsFromTheLevelsAsWritten()
    {
        // 10004 and 10196 are written 10.00 and 10.20: 200 mm, not the 192 between them, over 1.92 m.
        var r = LineLevels.Compute(Slope(), [Piece((40, 0), (1960, 0))]);
        Assert.Equal(["LOW 10.00", "HIGH 10.20"], r.Vertices.Select(v => LineLabels.Level(r, v, full: true)));
        Assert.Equal("← 200 mm · 104 ‰", LineLabels.Fall(r, 0, forward: true));
    }

    [Fact]
    public void ALowestBetweenVerticesHasItsOwnText()
    {
        var r = LineLevels.Compute(Valley(), [Piece((-200, 0), (2200, 0))]);
        Assert.Equal(["HIGH 10.12", "10.12"], r.Vertices.Select(v => LineLabels.Level(r, v, full: true)));
        var between = Assert.Single(LineLabels.Between(r, full: true));
        Assert.Equal("LOW 10.00", LineLabels.Level(r, between, full: true));
        Assert.Equal(0, LineLabels.PieceAt(r, between.Distance));
    }

    [Fact]
    public void AVertexIsOnThePieceStartingAndTheOneEnding()
    {
        var open = LineLevels.Compute(Slope(), [Piece((0, 0), (2000, 0)), Piece((2000, 0), (2000, 1000))]);
        Assert.Equal([[0], [1, 0], [1]], Enumerable.Range(0, 3).Select(i => LineLabels.PiecesAt(open, i)));
        var closed = LineLevels.Compute(Slope(),
            [Piece((0, 0), (2000, 0)), Piece((2000, 0), (2000, 1000)), Piece((2000, 1000), (0, 1000)), Piece((0, 1000), (0, 0))]);
        Assert.Equal([[0, 3], [1, 0], [2, 1], [3, 2]], Enumerable.Range(0, 4).Select(i => LineLabels.PiecesAt(closed, i)));
    }

    [Fact]
    public void ThePieceAtADistanceAlongTheLine()
    {
        var r = LineLevels.Compute(Slope(), [Piece((0, 0), (2000, 0)), Piece((2000, 0), (2000, 1000))]);
        Assert.Equal([0, 0, 1, 1], new[] { 1999, 2000, 2500, 3500.0 }.Select(d => LineLabels.PieceAt(r, d)));
    }

    // Paper mm, as TerrainLines places them: the site plan's lot label 2.5 mm, the line's texts 2 mm.
    private const double H = 2;

    private static double Away(double x, double y, (double X, double Y, (double, double, double, double) Box) placed) =>
        Math.Sqrt((placed.X - x) * (placed.X - x) + (placed.Y - y) * (placed.Y - y));

    [Fact]
    public void AFallOnTheSitePlansLotLabelMovesClearOfItCloseBy()
    {
        var lot = Label.Bounds(100, 100, 2.5, "3pk (373 m²)", 0, false, 0);
        var fall = LineLabels.Place(100, 99, H, "← 10 mm · 2,72 ‰", 0, bottom: true, [lot]);
        Assert.False(Label.Overlap(fall.Box, lot));
        Assert.InRange(Away(100, 99, fall), 0.1, 4 * H);
    }

    [Fact]
    public void AFallOnALevelOfItsOwnLineMovesClearOfIt()
    {
        var level = LineLabels.Place(50, 50, H, "2,89", 0, bottom: false, []);
        var fall = LineLabels.Place(48, 49, H, "16 % · 2,89", 20, bottom: true, [level.Box]);
        Assert.False(Label.Overlap(fall.Box, level.Box));
        Assert.InRange(Away(48, 49, fall), 0.1, 4 * H);
    }

    // Two levels 4 mm apart on paper; a fall just under them, its line under the levels' points; two falls on one line
    // further down.
    [Theory]
    [InlineData(9.0, 1)]
    [InlineData(4.0, 2)]
    public void TheLinesOwnTextsNeverOverlap(double fallY, int falls)
    {
        var taken = new List<(double X1, double Y1, double X2, double Y2)>();
        var texts = new[] { (10.0, 10.0, "HIGH 10.20", false), (14, 10, "10.12", false), (12, fallY, "← 200 mm · 100 ‰", true), (12, fallY, "→ 5 mm · 3 ‰", true) };
        foreach (var (x, y, text, bottom) in texts.Take(2 + falls))
        {
            var placed = LineLabels.Place(x, y, H, text, 0, bottom, taken);
            Assert.InRange(Away(x, y, placed), 0, 4 * H);
            taken.Add(placed.Box);
        }
        Assert.All(taken.SelectMany((a, i) => taken.Skip(i + 1).Select(b => (a, b))), p => Assert.False(Label.Overlap(p.a, p.b)));
    }

    [Fact]
    public void ItsOwnCrossNeverMovesATextFromWhereItWasAsked()
    {
        // HIGH / LOW 2 mm over its 5 mm cross: their boxes touch, and in an empty view it stays where it was drawn.
        var cross = (-2.5, -2.5, 2.5, 2.5);
        var high = LineLabels.Place(0, 2, H, "HIGH 10.20", 0, bottom: true, [], cross);
        Assert.Equal((0.0, 2.0), (high.X, high.Y));
        // Moved by another text, it keeps clear of the cross too.
        var moved = LineLabels.Place(0, 2, H, "HIGH 10.20", 0, bottom: true, [high.Box], cross);
        Assert.False(Label.Overlap(moved.Box, cross));
        Assert.NotEqual((0.0, 2.0), (moved.X, moved.Y));
    }

    [Fact]
    public void AFallNeverMovesBackAcrossItsOwnLine()
    {
        // Its own side of the line (above) taken, the far side free: the fall stays rather than cross the line.
        var fall = LineLabels.Place(0, 0, H, "← 5 mm · 3 ‰", 0, bottom: true, [(-30, 0, 30, 20)]);
        Assert.Equal((0.0, 0.0), (fall.X, fall.Y));
    }

    [Fact]
    public void NoClearPlaceCloseByLeavesItWhereItWas()
    {
        var fall = LineLabels.Place(10, 10, H, "← 200 mm · 100 ‰", 30, bottom: true, [(-100, -100, 100, 100)]);
        Assert.Equal((10.0, 10.0), (fall.X, fall.Y));
    }

    // Where lines meet, every place close by may hold a text: the one on the fewest, not the asked one under them all.
    [Fact]
    public void NoClearPlaceTakesTheOneOnFewestTexts()
    {
        var here = Label.Bounds(10, 10, H, "1,78", 0, false, 0);
        List<(double X1, double Y1, double X2, double Y2)> taken = [(-100, -100, 100, 100), here, here, here];
        var level = LineLabels.Place(10, 10, H, "1,78", 0, bottom: false, taken);
        int On((double, double, double, double) box) => taken.Count(t => Label.Overlap(t, box));
        Assert.NotEqual((10.0, 10.0), (level.X, level.Y));
        Assert.True(On(level.Box) < On(here), $"{On(level.Box)} of {taken.Count}");
        Assert.InRange(Away(10, 10, level), 0.1, 4 * H);
    }

    // Fewer texts never weigh more than a cross: a place on one, its own or another point's, isn't taken.
    [Fact]
    public void NoClearPlaceNeverGoesOntoACross()
    {
        var here = Label.Bounds(10, 10, H, "1,78", 0, false, 0);
        var crosses = new List<(double X1, double Y1, double X2, double Y2)>();
        for (var dx = -20; dx <= 20; dx += 1)
        {
            for (var dy = -20; dy <= 20; dy += 1)
            {
                if (Math.Abs(dx) + Math.Abs(dy) > 3)
                {
                    crosses.Add((10 + dx - 0.2, 10 + dy - 0.2, 10 + dx + 0.2, 10 + dy + 0.2));
                }
            }
        }
        // Every place but the asked one has a cross on it; the asked one has two texts.
        List<(double X1, double Y1, double X2, double Y2)> taken = [here, here, .. crosses];
        var level = LineLabels.Place(10, 10, H, "1,78", 0, bottom: false, taken, crosses: crosses);
        Assert.Equal((10.0, 10.0), (level.X, level.Y));
        // Its own cross the same: the places below are the only clear ones, and all on it, so the text goes up instead.
        var own = (-100.0, -100.0, 100.0, 18.75);
        List<(double X1, double Y1, double X2, double Y2)> above = [(-100, 18.75, 100, 100), Label.Bounds(10, 20, H, "1,78", 0, false, 0)];
        var moved = LineLabels.Place(10, 20, H, "1,78", 0, bottom: false, above, own);
        Assert.NotEqual((10.0, 20.0), (moved.X, moved.Y));
        Assert.False(Label.Overlap(moved.Box, own));
    }

    [Fact]
    public void NothingThereLeavesItWhereItWas()
    {
        var level = LineLabels.Place(10, 10, H, "10.12", 0, bottom: true, []);
        Assert.Equal((10.0, 10.0), (level.X, level.Y));
        Assert.Equal(Label.Bounds(10, 10 + H / 2, H, "10.12", 0, false, 0), level.Box);
    }

    private static (double X1, double Y1, double X2, double Y2) CrossOf(double mm) => LineLabels.CrossBox(0, 0, mm);

    [Fact]
    public void ACrossBoxIsCentredOnItsPoint()
    {
        Assert.Equal((8.0, 18.0, 12.0, 22.0), LineLabels.CrossBox(10, 20, 4));
    }

    [Fact]
    public void ASiteplanTextTurnsWithTheImportAndShrinksWithTheScale()
    {
        // 400 mm tall in the DXF at 1:200 is 2 mm on paper; the import's x-axis pointing up the paper turns it 90°.
        // Left-aligned, so a turn the wrong way (-80° for 100°) gives another box.
        var t = new SiteplanDxf.PlanText(0, 0, 400, "7,41", 10, true);
        Assert.Equal(Label.Bounds(10, 20, 2, "7,41", 100, true, 0), LineLabels.SiteplanBox(t, 10, 20, 200, 0, 1));
        Assert.NotEqual(Label.Bounds(10, 20, 2, "7,41", -80, true, 0), LineLabels.SiteplanBox(t, 10, 20, 200, 0, 1));
    }

    [Theory]
    [InlineData(3, 5)]
    [InlineData(2, 3.5)]   // the defaults
    public void ALongLevelSetSidewaysClearsItsCross(double height, double crossMm)
    {
        var mm = LineLabels.Clear("HØJ 7,41", height, crossMm, -1, 0, 5);
        Assert.True(mm > 5);
        Assert.False(Label.Overlap(Label.Bounds(-mm, 0, height, "HØJ 7,41", 0, false, 0), CrossOf(crossMm)));
    }

    [Fact]
    public void TheDirectionsLengthDoesNotMatter()
    {
        Assert.Equal(LineLabels.Clear("HØJ 7,41", 3, 5, -1, 0, 5), LineLabels.Clear("HØJ 7,41", 3, 5, -4, 0, 5), 9);
        Assert.Equal(LineLabels.Clear("HØJ 7,41", 3, 5, 0.6, -0.8, 5), LineLabels.Clear("HØJ 7,41", 3, 5, 3, -4, 5), 9);
    }

    [Fact]
    public void NoDirectionGivesTheLeast()
    {
        Assert.Equal(5, LineLabels.Clear("HØJ 7,41", 3, 5, 0, 0, 5));
    }

    // Half the cross and a margin of 0.1 text height, or $least when further.
    [Theory]
    [InlineData(3, 5, 2, 2.8)]
    [InlineData(2, 3.5, 4.0 / 3, 1.95)]   // the defaults, 2 mm scaled from 3 mm
    [InlineData(3, 0, 2, 2)]
    public void HighOrLowBetweenVerticesStandsClearAboveItsCross(double height, double crossMm, double least, double expected)
    {
        var bottom = LineLabels.Above("LAV 7,02", height, crossMm, least);
        Assert.Equal(expected, bottom, 9);
        Assert.False(Label.Overlap(Label.Bounds(0, bottom + height / 2, height, "LAV 7,02", 0, false, 0), CrossOf(crossMm)));
    }

    [Fact]
    public void ALevelGoesOutOfItsCorner()
    {
        // Pieces east and north-east of the vertex: out between west and south, nearer west.
        var (x, y) = LineLabels.Outward((1, 0), (0.6, 0.8));
        Assert.Equal(-2 / Math.Sqrt(5), x, 9);
        Assert.Equal(-1 / Math.Sqrt(5), y, 9);
    }

    [Fact]
    public void ALevelAtAnEndGoesPastIt()
    {
        Assert.Equal((-1.0, 0.0), LineLabels.Outward((1, 0), null));    // the start, the line going east
        Assert.Equal((0.0, 1.0), LineLabels.Outward(null, (0, -1)));    // the end, the line coming up from the south
    }

    [Fact]
    public void ALevelAtAStraightJointGoesToTheLeft()
    {
        Assert.Equal((0.0, 1.0), LineLabels.Outward((1, 0), (-1, 0)));
        Assert.Equal((-1.0, 0.0), LineLabels.Outward((0, 1), (0, -1)));
    }

    [Theory]
    [InlineData(1, 0, 0, true)]
    [InlineData(-1, 0, 0, false)]    // drawn westwards: read eastwards, the arrow turned
    [InlineData(0, 1, 90, true)]
    [InlineData(0, -1, 90, false)]   // upright either way it was drawn: read upwards
    [InlineData(-1e-12, 1, 90, true)]  // a hair off upright doesn't flip it
    [InlineData(1e-12, -1, 90, false)]
    [InlineData(0.6, -0.8, -53.130102354, true)]
    [InlineData(-0.6, 0.8, -53.130102354, false)]
    public void AFallReadsFromBelowOrTheRight(double tx, double ty, double degrees, bool forward)
    {
        var reading = LineLabels.Reading(tx, ty);
        Assert.Equal(degrees, reading.AngleDeg, 6);
        Assert.Equal(forward, reading.Forward);
        Assert.InRange(reading.AngleDeg, -90 + 1e-9, 90 + 1e-6);
    }

    [Fact]
    public void AFallStandsOnTheSideItIsReadFrom()
    {
        var (_, _, above) = LineLabels.Reading(-1, 0);
        Assert.Equal((0.0, 1.0), above);   // read eastwards: above it, north
        (_, _, above) = LineLabels.Reading(0, -1);
        Assert.Equal((-1.0, 0.0), above);  // read upwards: to its left, west
    }

    [Fact]
    public void HighOrLowFarEnoughAlreadyKeepsItsDistance()
    {
        Assert.Equal(10, LineLabels.Above("LAV 7,02", 2, 3.5, 10), 9);
    }

    [Fact]
    public void ALevelSetUpKeepsItsDistance()
    {
        Assert.Equal(5, LineLabels.Clear("HØJ 7,41", 3, 5, 0, 1, 5));
    }

    [Fact]
    public void ALevelAtASlantClearsItsCrossOverOrUnderIt()
    {
        var s = Math.Sqrt(0.5);
        var mm = LineLabels.Clear("HØJ 7,41", 3, 5, s, -s, 5);
        Assert.InRange(mm, 5, 7);
        Assert.False(Label.Overlap(Label.Bounds(mm * s, -mm * s, 3, "HØJ 7,41", 0, false, 0), CrossOf(5)));
    }

    [Fact]
    public void ACrosslessLevelStillClearsItsPoint()
    {
        var mm = LineLabels.Clear("HØJ 7,41", 3, 0, -1, 0, 5);
        Assert.True(Label.Bounds(-mm, 0, 3, "HØJ 7,41", 0, false, 0).X2 < 0);
    }

    [Fact]
    public void AFallLongerThanItsPieceIsLeftOut()
    {
        // 3.2 m at 1:200 is 16 mm on paper; the text is about 25 mm at 3 mm.
        Assert.False(LineLabels.Fits("→ 60 mm · 19 ‰", 3, 3200.0 / 200));
        Assert.True(LineLabels.Fits("→ 60 mm · 9 ‰", 3, 6700.0 / 200));
    }

    [Fact]
    public void HighAndLowInDanish()
    {
        var da = CultureInfo.GetCultureInfo("da-DK");
        Assert.Equal(("HØJ", "LAV"), (Resources.Strings.ResourceManager.GetString("Line_High", da), Resources.Strings.ResourceManager.GetString("Line_Low", da)));
    }
}
