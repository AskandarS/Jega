namespace Jega.Core.Tests;

// The site's frame in the model (Placement's): site mm, true north up, into the model and back. Everything Jega draws
// goes through it, so a known point must land where it did: exact where the numbers allow, else within 1e-9 mm
// (1e-8 mm 10 km out, a double's last decimal there).
public class SiteFrameTests
{
    // Revit's way, in feet: the origin in feet plus the turned offset converted to feet, back in mm. UnitUtils' mm is
    // 1/304.8 of a foot; Revit's own order of operations isn't known, so this agrees with it to the last decimal only.
    private const double MmPerFoot = 304.8;

    private static PointMm InFeet(PointMm originMm, Direction x, Direction y, double xMm, double yMm)
    {
        var (ox, oy) = (originMm.X / MmPerFoot, originMm.Y / MmPerFoot);
        var (fx, fy) = (xMm / MmPerFoot, yMm / MmPerFoot);
        return new((ox + x.X * fx + y.X * fy) * MmPerFoot, (oy + x.Y * fx + y.Y * fy) * MmPerFoot);
    }

    // Revit's CreateRotation about Z: the axes from the angle, counter-clockwise.
    private static SiteFrame Turned(PointMm origin, double degrees)
    {
        var a = Angles.ToRadians(degrees);
        return new(origin, new(Math.Cos(a), Math.Sin(a)), new(-Math.Sin(a), Math.Cos(a)));
    }

    private static void Near(PointMm expected, PointMm actual, double tolerance = 1e-9)
    {
        Assert.Equal(expected.X, actual.X, tolerance);
        Assert.Equal(expected.Y, actual.Y, tolerance);
    }

    [Fact]
    public void Unturned_the_site_is_only_moved_exactly()
    {
        var frame = new SiteFrame(new(-12_345, 6_789), new(1, 0), new(0, 1));
        Assert.Equal(new PointMm(-11_345, 8_789), frame.ToModel(1000, 2000));
        Assert.Equal(new PointMm(-12_345.5, 6_788.25), frame.ToModel(-0.5, -0.75));
        Assert.Equal(new PointMm(1000, 2000), frame.ToSite(new(-11_345, 8_789)));
        Assert.Equal(0, frame.AngleToTrueNorth);
    }

    // Axes of whole numbers (a quarter or half turn read off a model): exact both ways.
    [Fact]
    public void A_quarter_and_a_half_turn_are_exact()
    {
        var quarter = new SiteFrame(new(100, 200), new(0, 1), new(-1, 0));
        Assert.Equal(new PointMm(100 - 2000, 200 + 1000), quarter.ToModel(1000, 2000));
        Assert.Equal(new PointMm(1000, 2000), quarter.ToSite(new(-1900, 1200)));
        Assert.Equal(90, quarter.AngleToTrueNorth, 12);
        var half = new SiteFrame(new(100, 200), new(-1, 0), new(0, -1));
        Assert.Equal(new PointMm(-900, -1800), half.ToModel(1000, 2000));
        Assert.Equal(new PointMm(1000, 2000), half.ToSite(new(-900, -1800)));
        // atan2 of (-0, -1) is −π, Normalize360 makes it 180.
        Assert.Equal(180, half.AngleToTrueNorth, 12);
    }

    // A project turned off true north (Rotate Project North, or a model drawn in its working direction).
    [Fact]
    public void A_turned_project_turns_the_site_by_its_angle_to_true_north()
    {
        var thirty = Turned(new(0, 0), 30);
        Near(new(866.0254037844386, 500), thirty.ToModel(1000, 0));
        Near(new(-500, 866.0254037844386), thirty.ToModel(0, 1000));
        Assert.Equal(30, thirty.AngleToTrueNorth, 12);
        var minus12 = Turned(new(3_000, 4_000), -12);
        Near(new(3_000 + 978.1476007338057, 4_000 - 207.91169081775934), minus12.ToModel(1000, 0));
        Assert.Equal(348, minus12.AngleToTrueNorth, 12);
        Assert.Equal(180.1, Turned(new(0, 0), -179.9).AngleToTrueNorth, 12);
    }

    // Real coordinates: the site's 0,0 where the shared coordinates put the address (RealCoordinates.At), turned with
    // the project's true north.
    [Fact]
    public void Under_shared_coordinates_the_site_lands_where_they_put_it()
    {
        var (zero, x, y) = (new PointMm(719_990_000, 6_169_995_000), new Direction(0, 1), new Direction(-1, 0));
        var origin = RealCoordinates.At(720_000, 6_170_000, zero, x, y);
        Assert.Equal(new PointMm(-5_000, 10_000), origin);
        var frame = new SiteFrame(origin, x, y);
        Assert.Equal(new PointMm(-5_000 - 400, 10_000 + 1_200), frame.ToModel(1_200, 400));
        Assert.Equal(new PointMm(1_200, 400), frame.ToSite(new(-5_400, 11_200)));
    }

    // Manual georeference with a neighbour's offset held (HoldHere): the anchor plus the offset, the project's turn.
    [Fact]
    public void Under_manual_georeference_the_site_is_on_its_anchor_plus_the_offset_held()
    {
        var basePoint = new PointMm(3_048, 6_096);  // 10 and 20 ft
        var held = new PointMm(1_200_000, 1_600_000);
        var frame = Turned(new(basePoint.X + held.X, basePoint.Y + held.Y), 0);
        Assert.Equal(new PointMm(1_203_048, 1_606_096), frame.ToModel(0, 0));
        Assert.Equal(new PointMm(1_204_048, 1_606_096), frame.ToModel(1_000, 0));
        Near(new(1_000, 0), frame.ToSite(new(1_204_048, 1_606_096)), 0);
        var turned = Turned(frame.Origin, 12);
        Near(new(1_000, 0), turned.ToSite(turned.ToModel(1_000, 0)));
    }

    // Into the model and back: the same site point, at every turn and as far out as a site goes (10 km).
    [Fact]
    public void Into_the_model_and_back_is_the_same_point()
    {
        var random = new Random(20261109);
        foreach (var degrees in new[] { 0, 12, -12, 30, 90, 179.9, -179.9, 348 })
        {
            var frame = Turned(new(random.NextDouble() * 2e7 - 1e7, random.NextDouble() * 2e7 - 1e7), degrees);
            for (var k = 0; k < 1000; k++)
            {
                var (x, y) = (random.NextDouble() * 1e6 - 5e5, random.NextDouble() * 1e6 - 5e5);
                Near(new(x, y), frame.ToSite(frame.ToModel(x, y)), 1e-8);
            }
        }
    }

    // Worked in mm, as Core does, against Revit's way in feet: the same to the last decimal (1e-8 mm, 10 km out).
    [Fact]
    public void In_mm_it_is_revits_feet_to_the_last_decimal()
    {
        var random = new Random(20261109);
        foreach (var degrees in new[] { 0, 12, -12, 30, 90, 179.9, -179.9, 348 })
        {
            var frame = Turned(new(random.NextDouble() * 2e7 - 1e7, random.NextDouble() * 2e7 - 1e7), degrees);
            for (var k = 0; k < 1000; k++)
            {
                var (x, y) = (random.NextDouble() * 1e6 - 5e5, random.NextDouble() * 1e6 - 5e5);
                Near(InFeet(frame.Origin, frame.X, frame.Y, x, y), frame.ToModel(x, y), 1e-8);
            }
        }
    }

    // Revit's way back, in feet: the inverse of the turn (as a matrix inverse, not the transpose) on the offset from
    // the origin, both in feet, back in mm.
    private static PointMm BackInFeet(PointMm originMm, Direction x, Direction y, PointMm modelMm)
    {
        var (dx, dy) = ((modelMm.X - originMm.X) / MmPerFoot, (modelMm.Y - originMm.Y) / MmPerFoot);
        var det = x.X * y.Y - y.X * x.Y;
        return new((y.Y * dx - y.X * dy) / det * MmPerFoot, (-x.Y * dx + x.X * dy) / det * MmPerFoot);
    }

    // Back from the model, in mm with the transpose, against Revit's inverse in feet: the same to the last decimal.
    [Fact]
    public void Back_in_mm_it_is_revits_inverse_in_feet_to_the_last_decimal()
    {
        var random = new Random(20261110);
        foreach (var degrees in new[] { 0, 12, -12, 30, 90, 179.9, -179.9, 348 })
        {
            var frame = Turned(new(random.NextDouble() * 2e7 - 1e7, random.NextDouble() * 2e7 - 1e7), degrees);
            for (var k = 0; k < 1000; k++)
            {
                var model = frame.ToModel(random.NextDouble() * 2e7 - 1e7, random.NextDouble() * 2e7 - 1e7);
                Near(BackInFeet(frame.Origin, frame.X, frame.Y, model), frame.ToSite(model), 1e-8);
            }
        }
    }
}
