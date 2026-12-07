namespace Jega.Core.Tests;

// The site kept from its anchor (SiteTarget.Of, Laying.Lay): moving or turning the Survey Point, the Project Base Point or
// true north takes the site with it, and Work Direction carries it with the model.
public class AnchoredPlaceTests
{
    private const double Tol = 1e-6;

    private static double Rad(double deg) => Angles.ToRadians(deg);

    // The anchor's axes as Placement reads them: true north turned $degrees counter-clockwise from project north.
    private static SiteFrame Anchor(PointMm at, double degrees)
    {
        var a = Rad(degrees);
        return new(at, new(Math.Cos(a), Math.Sin(a)), new(-Math.Sin(a), Math.Cos(a)));
    }

    private static PointMm Turned(PointMm p, PointMm about, double degrees)
    {
        var a = Rad(degrees);
        var (dx, dy) = (p.X - about.X, p.Y - about.Y);
        return new(about.X + dx * Math.Cos(a) - dy * Math.Sin(a), about.Y + dx * Math.Sin(a) + dy * Math.Cos(a));
    }

    private static void Near(PointMm expected, PointMm actual)
    {
        Assert.Equal(expected.X, actual.X, Tol);
        Assert.Equal(expected.Y, actual.Y, Tol);
    }

    [Fact]
    public void Unturned_the_offset_is_the_distance_from_the_anchor_and_the_turn_the_sites_own()
    {
        var (offset, turn) = AnchoredPlace.From(Anchor(new(1_000, 2_000), 0), new(4_000, 6_000), Rad(10));
        Near(new(3_000, 4_000), offset);
        Assert.Equal(Rad(10), turn, 12);
    }

    [Fact]
    public void Back_from_the_same_anchor_is_the_same_place()
    {
        var random = new Random(20261111);
        foreach (var degrees in new[] { 0, 12, -12, 90, 179.9, -179.9, 348 })
        {
            var anchor = Anchor(new(random.NextDouble() * 2e7 - 1e7, random.NextDouble() * 2e7 - 1e7), degrees);
            for (var k = 0; k < 200; k++)
            {
                var at = new PointMm(random.NextDouble() * 2e7 - 1e7, random.NextDouble() * 2e7 - 1e7);
                var angle = Rad(random.NextDouble() * 720 - 360);
                var (offset, turn) = AnchoredPlace.From(anchor, at, angle);
                var (back, backAngle) = AnchoredPlace.Place(anchor, offset, turn);
                Near(at, back);
                Assert.Equal(0, Angles.TurnDegrees(backAngle, angle), 9);
            }
        }
    }

    [Fact]
    public void The_anchor_moved_moves_the_site_as_far_and_keeps_its_turn()
    {
        var (offset, turn) = AnchoredPlace.From(Anchor(new(0, 0), 20), new(5_000, -3_000), Rad(25));
        var (at, angle) = AnchoredPlace.Place(Anchor(new(12_000, 7_000), 20), offset, turn);
        Near(new(17_000, 4_000), at);
        Assert.Equal(25, Angles.ToDegrees(angle), 9);
    }

    // Rotate True North, or the Project Base Point's Angle to True North: the site turns about the anchor.
    [Fact]
    public void True_north_turned_turns_the_site_about_the_anchor()
    {
        var anchor = new PointMm(3_048, 6_096);
        var site = new PointMm(13_048, 6_096);
        var (offset, turn) = AnchoredPlace.From(Anchor(anchor, 0), site, Rad(5));
        var (at, angle) = AnchoredPlace.Place(Anchor(anchor, 30), offset, turn);
        Near(Turned(site, anchor, 30), at);
        Assert.Equal(35, Angles.ToDegrees(angle), 9);
    }

    [Fact]
    public void The_turn_is_the_short_way_across_180()
    {
        var (_, turn) = AnchoredPlace.From(Anchor(new(0, 0), -179.9), new(0, 0), Rad(179.9));
        Assert.Equal(-0.2, Angles.ToDegrees(turn), 9);
        Assert.Equal(0, AnchoredPlace.From(Anchor(new(0, 0), -12), new(0, 0), Rad(348)).Turn, 12);
    }

    // Specify or Acquire Coordinates can throw the Survey Point out to the shared 0,0, 6,000 km off: the site stays.
    [Fact]
    public void A_target_over_10_km_out_or_away_is_not_followed()
    {
        Assert.False(AnchoredPlace.TooFarToFollow(new(0, 0), new(9_900_000, 0)));
        Assert.True(AnchoredPlace.TooFarToFollow(new(0, 0), new(10_100_000, 0)));
        Assert.True(AnchoredPlace.TooFarToFollow(new(9_000_000, 0), new(-2_000_000, 0)));
        Assert.True(AnchoredPlace.TooFarToFollow(new(5_000, -3_000), new(-719_990_000, -6_169_995_000)));
        Assert.False(AnchoredPlace.TooFarToFollow(new(5_000, -3_000), new(12_000, 7_000)));
    }

    // A site laid on the Survey Point at the shared 0,0 (a model from before Settings held it) is not said to have moved
    // 0 km: it is out there; a target back within reach (the point moved to the site) takes it.
    [Fact]
    public void A_site_laid_out_of_reach_is_held_as_out_there_not_as_moved()
    {
        var utmZero = new PointMm(-724_813_000, -6_181_978_000);
        Assert.Null(AnchoredPlace.Held(new(5_000, -3_000), new(12_000, 7_000)));
        Assert.Equal(SiteHeld.MovedAway, AnchoredPlace.Held(new(5_000, -3_000), utmZero));
        Assert.Equal(SiteHeld.MovedAway, AnchoredPlace.Held(new(0, 0), new(10_000_001, 0)));
        Assert.Equal(SiteHeld.OutOfReach, AnchoredPlace.Held(utmZero, utmZero));
        Assert.Equal(SiteHeld.OutOfReach, AnchoredPlace.Held(utmZero, new(-700_000_000, -6_000_000_000)));
        Assert.Null(AnchoredPlace.Held(utmZero, new(-22_400, 200)));
    }

    // Every site held is said to lie over 10 km from something, read to one decimal: never "moved 0 km" for a target
    // just out of reach beside a site just inside, nor 10,000001 km read as 10.
    [Fact]
    public void A_site_held_is_said_to_be_over_10_km_off()
    {
        var utmZero = new PointMm(-724_813_000, -6_181_978_000);
        (PointMm Laid, PointMm Target)[] held =
        [
            (new(9_999_000, 0), new(10_000_100, 0)),
            (new(5_000_000, 0), new(10_000_001, 0)),
            (new(0, 0), new(10_000_001, 0)),
            (new(5_000, -3_000), utmZero),
            (utmZero, utmZero),
        ];
        foreach (var (laid, target) in held)
        {
            var km = AnchoredPlace.HeldKm(AnchoredPlace.Held(laid, target)!.Value, laid, target);
            Assert.True(Math.Round(km, 1) > 10, $"{laid} → {target}: {km} km");
        }
    }

    // Held while the Survey Point lay at the shared 0,0, then the point moved to the site: the site goes onto it, not
    // 6,224 km out again. A site kept near its point follows the offset as always.
    [Fact]
    public void A_site_kept_far_from_its_point_goes_onto_it_once_it_comes_near()
    {
        var laid = new PointMm(5_000, -3_000);
        var utmZero = new PointMm(-724_813_000, -6_181_978_000);
        var far = new PointMm(laid.X - utmZero.X, laid.Y - utmZero.Y);
        PointMm Placed(PointMm point) => new(point.X + far.X, point.Y + far.Y);

        Assert.Equal(laid, AnchoredPlace.KeptAt(laid, far, Placed(utmZero), utmZero));
        Assert.Equal(new PointMm(8_000, 1_000), AnchoredPlace.KeptAt(laid, far, Placed(new(8_000, 1_000)), new(8_000, 1_000)));
        // Exactly 10 km off still takes it; over that, or out of reach: the offset, which Held then holds.
        Assert.Equal(new PointMm(-9_995_000, -3_000), AnchoredPlace.KeptAt(laid, far, Placed(new(-9_995_000, -3_000)), new(-9_995_000, -3_000)));
        Assert.Equal(Placed(new(-9_995_001, -3_000)), AnchoredPlace.KeptAt(laid, far, Placed(new(-9_995_001, -3_000)), new(-9_995_001, -3_000)));
        Assert.Equal(Placed(new(0, 12_000_000)), AnchoredPlace.KeptAt(laid, far, Placed(new(0, 12_000_000)), new(0, 12_000_000)));
        // Kept near: the offset, however far the point went (Specify Coordinates; Held says it then).
        Assert.Equal(new PointMm(20_000, 0), AnchoredPlace.KeptAt(laid, new(12_000, 3_000), new(20_000, 0), new(8_000, -3_000)));
    }

    // A site out of reach is brought back in on the Project Base Point, unless that is what it follows already or lies
    // out there too: then on the Internal Origin, always within reach.
    [Fact]
    public void A_site_out_of_reach_is_brought_in_on_a_point_within_reach()
    {
        var near = new PointMm(-22_400, 200);
        var utmZero = new PointMm(-724_813_000, -6_181_978_000);
        Assert.Equal(ProjectOptions.AnchorBase, AnchoredPlace.BackTo(ProjectOptions.AnchorSurvey, near));
        Assert.Equal(ProjectOptions.AnchorOrigin, AnchoredPlace.BackTo(ProjectOptions.AnchorBase, near));
        Assert.Equal(ProjectOptions.AnchorOrigin, AnchoredPlace.BackTo(ProjectOptions.AnchorSurvey, utmZero));
    }

    // Kept 10.5 km from its point (a surveyor's, a local system), the point moved 1 km nearer: the site follows it 1 km,
    // not onto the point 9.5 km off.
    [Fact]
    public void A_site_kept_10_to_20_km_from_its_point_follows_a_small_move()
    {
        var laid = new PointMm(5_000, -3_000);
        var offset = new PointMm(-10_500_000, 0);
        var point = new PointMm(9_505_000, -3_000);
        var placed = new PointMm(point.X + offset.X, point.Y + offset.Y);
        Assert.Equal(placed, AnchoredPlace.KeptAt(laid, offset, placed, point));
    }

    // Real coordinates that stop placing the site (System 34 acquired, over 10 km out): it stays, never onto the
    // Project Base Point with the offset it had from its real place.
    [Fact]
    public void Under_real_coordinates_the_anchor_kept_is_the_one_that_placed_it()
    {
        const string shared = ProjectOptions.AnchorShared, onBase = AnchoredPlace.SharedOnBase;
        Assert.Equal(shared, AnchoredPlace.KeptFrom(shared, realPlace: true));
        Assert.Equal(onBase, AnchoredPlace.KeptFrom(shared, realPlace: false));
        Assert.Equal(ProjectOptions.AnchorBase, AnchoredPlace.KeptFrom(ProjectOptions.AnchorBase, realPlace: false));
        Assert.True(AnchoredPlace.CoordinatesLost(shared, shared, realPlace: false));
        Assert.False(AnchoredPlace.CoordinatesLost(shared, shared, realPlace: true));
        Assert.False(AnchoredPlace.CoordinatesLost(shared, onBase, realPlace: false));
        Assert.False(AnchoredPlace.CoordinatesLost(ProjectOptions.AnchorBase, shared, realPlace: false));
    }

    // A model with nothing kept from the anchor yet, whose import was moved to fit after its last Refresh: the site
    // follows the import once, so the user's fitting isn't lost; after that the anchor.
    [Fact]
    public void Nothing_kept_yet_follows_a_moved_import_once()
    {
        Assert.Equal(SiteSource.Import, AnchoredPlace.Source(realPlace: false, kept: false, modelTurned: false, importOffFrame: true));
        Assert.Equal(SiteSource.Frame, AnchoredPlace.Source(realPlace: false, kept: false, modelTurned: false, importOffFrame: false));
        Assert.Equal(SiteSource.Anchor, AnchoredPlace.Source(realPlace: false, kept: true, modelTurned: false, importOffFrame: true));
        Assert.Equal(SiteSource.Coordinates, AnchoredPlace.Source(realPlace: true, kept: false, modelTurned: false, importOffFrame: true));
    }

    // Revit's own Rotate Project North, or a Refresh after Work Direction cancelled or undone: the import lies where the
    // shared coordinates carry the site, so it is carried, not turned about the anchor.
    [Fact]
    public void A_model_turned_with_its_import_carries_the_site()
    {
        Assert.True(AnchoredPlace.ModelTurned(Rad(-12), Rad(8), importAtCarried: true));
        Assert.False(AnchoredPlace.ModelTurned(Rad(-12), Rad(8), importAtCarried: false));
        // The Project Base Point moved, true north as it was: the anchor, even with the import left where it was.
        Assert.False(AnchoredPlace.ModelTurned(Rad(-12), Rad(-12.0099), importAtCarried: true));
        Assert.True(AnchoredPlace.ModelTurned(Rad(179.99), Rad(-179.99), importAtCarried: true));
        Assert.Equal(SiteSource.Carried, AnchoredPlace.Source(realPlace: false, kept: true, modelTurned: true, importOffFrame: false));
        Assert.Equal(SiteSource.Coordinates, AnchoredPlace.Source(realPlace: true, kept: true, modelTurned: true, importOffFrame: false));
    }

    [Fact]
    public void A_site_kept_in_the_shared_coordinates_comes_back_where_it_was()
    {
        // Unturned, the shared E/N is the internal origin's plus the point.
        Near(new(720_005_000, 6_169_997_000), AnchoredPlace.SharedOf(new(5_000, -3_000), Shared(new(720_000_000, 6_170_000_000), 0)));
        var shared = Shared(new(720_000_000, 6_170_000_000), -12);
        var (back, angle) = AnchoredPlace.FromShared(AnchoredPlace.SharedOf(new(5_000, -3_000), shared), Rad(7), shared);
        Near(new(5_000, -3_000), back);
        Assert.Equal(-5, Angles.ToDegrees(angle), 9);
    }

    // FromShared goes mm → m → mm (RealCoordinates.At): to the bit, float noise and all.
    [Fact]
    public void A_site_from_the_shared_coordinates_to_the_bit()
    {
        var (at, _) = AnchoredPlace.FromShared(new(720_005_123.4, 6_169_997_456.7), 0, Shared(new(720_000_000, 6_170_000_000), 0));
        Assert.Equal(new PointMm(5123.399999976158, -2543.300000190735), at);
    }

    // A model with nothing kept yet is stale until a Refresh keeps it; in a shared model that Refresh can fail on a
    // borrowed element, and the command still runs where nothing would move.
    [Fact]
    public void Only_a_site_that_would_not_move_runs_on_the_frame_after_a_failed_refresh()
    {
        Assert.True(AnchoredPlace.RunsOnFrame(SiteSource.Frame, held: false));
        Assert.False(AnchoredPlace.RunsOnFrame(SiteSource.Frame, held: true));
        Assert.False(AnchoredPlace.RunsOnFrame(SiteSource.Anchor, held: false));
        Assert.False(AnchoredPlace.RunsOnFrame(SiteSource.Import, held: false));
        Assert.False(AnchoredPlace.RunsOnFrame(SiteSource.Carried, held: false));
    }

    // The shared coordinates as SharedCoordinates.Frame reads them: the internal origin's E/N (mm), true north's axes.
    private static SharedFrame Shared(PointMm zeroMm, double degrees)
    {
        var a = Rad(degrees);
        return new(zeroMm,new(Math.Cos(a), Math.Sin(a)), new(-Math.Sin(a), Math.Cos(a)));
    }

    [Fact]
    public void Coordinates_unchanged_carry_nothing()
    {
        var shared = Shared(new(720_000_000, 6_170_000_000), -12);
        var (at, angle) = AnchoredPlace.Carried(new(5_000, -3_000), Rad(7), shared, shared);
        Near(new(5_000, -3_000), at);
        Assert.Equal(7, Angles.ToDegrees(angle), 9);
    }

    // Rotate Project North turns every element about some point and keeps their shared coordinates. Worked by hand:
    // a quarter turn about (1000, 0) brings (1000, 1000) to the internal origin, so it reads that point's E/N after;
    // the site at (5000, −3000) goes to (1000, 0) + (3000, 4000).
    [Fact]
    public void Work_direction_carries_the_site_a_quarter_turn_about_another_point()
    {
        var (at, angle) = AnchoredPlace.Carried(new(5_000, -3_000), Rad(7), Shared(new(0, 0), 0), Shared(new(1_000, 1_000), 90));
        Near(new(4_000, 4_000), at);
        Assert.Equal(97, Angles.ToDegrees(angle), 9);
    }

    // A half turn about the internal origin, real coordinates: the origin keeps its E/N, the site goes to the other side.
    [Fact]
    public void Work_direction_carries_the_site_a_half_turn_about_the_origin()
    {
        var zero = new PointMm(720_000_000, 6_170_000_000);
        var (at, angle) = AnchoredPlace.Carried(new(5_000, -3_000), Rad(7), Shared(zero, 0), Shared(zero, 180));
        Near(new(-5_000, 3_000), at);
        Assert.Equal(187, Angles.ToDegrees(angle), 9);
    }
}
