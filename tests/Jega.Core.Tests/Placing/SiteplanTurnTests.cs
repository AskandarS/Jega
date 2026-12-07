using Jega.Core;

namespace Jega.Core.Tests;

// The site plan's turn for its view and whether the project has turned, as SiteplanRedraw (TurnFor, Unfitting),
// AddressCommand and WorkDirectionCommand work them out in Revit.
public class SiteplanTurnTests
{
    [Fact]
    public void TurnedForProjectNorthOnlyWithThePaperStraight()
    {
        Assert.Equal(348, SiteplanTurn.For(paperStraight: true, trueNorthView: false, 348));
        Assert.Equal(0, SiteplanTurn.For(paperStraight: true, trueNorthView: true, 348));
        Assert.Equal(0, SiteplanTurn.For(paperStraight: false, trueNorthView: false, 348));
        Assert.Equal(0, SiteplanTurn.For(paperStraight: false, trueNorthView: true, 348));
    }

    [Fact]
    public void TheDrawingFitsItsViewWithinAHundredthOfADegree()
    {
        Assert.True(SiteplanTurn.Fits(12, 12.0099));
        Assert.False(SiteplanTurn.Fits(12, 12.0101));
        // −12° and 348° are the same turn; 180° and −180° too.
        Assert.True(SiteplanTurn.Fits(348, -12));
        Assert.True(SiteplanTurn.Fits(180, -180));
        Assert.False(SiteplanTurn.Fits(0, 348));
    }

    [Fact]
    public void DrawnAgainOnlyWithThePaperStraightInATurnedProject()
    {
        // Turned less than Fits sees (0.01°), either way round: as north up, not drawn again.
        Assert.False(SiteplanTurn.DrawnAgain(true, 0.001));
        Assert.False(SiteplanTurn.DrawnAgain(true, 359.9999999));
        Assert.True(SiteplanTurn.DrawnAgain(true, 0.01));
        Assert.True(SiteplanTurn.DrawnAgain(true, 348));
        Assert.False(SiteplanTurn.DrawnAgain(true, 0));
        Assert.False(SiteplanTurn.DrawnAgain(false, 348));
    }

    [Fact]
    public void TheProjectHasTurnedFromAHundredthOfADegree()
    {
        Assert.True(SiteMove.NotTurned(10.0099, 10));
        Assert.False(SiteMove.NotTurned(10.0101, 10));
        Assert.False(SiteMove.NotTurned(9.9899, 10));
        // Rotate Project North from 359.995° to 0.004°: under 0.01° the short way.
        Assert.True(SiteMove.NotTurned(0.004, 359.995));
    }

    [Fact]
    public void TheKeptTurnReadsFromMinus180To180()
    {
        Assert.Null(SiteMove.KeptTurn(0));
        Assert.Null(SiteMove.KeptTurn(0.0099));
        Assert.Null(SiteMove.KeptTurn(359.995));
        Assert.Equal(0.0101, SiteMove.KeptTurn(0.0101)!.Value, 1e-12);
        Assert.Equal(-12, SiteMove.KeptTurn(348)!.Value, 1e-12);
        Assert.Equal(43, SiteMove.KeptTurn(43)!.Value);
        // 180 reads 180 (IEEERemainder rounds the half to even: 180/360 = 0.5 → 0).
        Assert.Equal(180, SiteMove.KeptTurn(180)!.Value);
    }
}
