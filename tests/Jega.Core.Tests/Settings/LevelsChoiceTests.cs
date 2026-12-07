namespace Jega.Core.Tests;

// Settings › Levels: what it opens on, the amber line, and what OK reads back. Levels' numbers are shown as the
// invariant language does here ("12.35"), as the tests never set one.
public class LevelsChoiceTests
{
    private static readonly Dictionary<string, double> Points = new()
    {
        [ProjectOptions.LevelLowest] = 10_500, [ProjectOptions.LevelHighest] = 12_250, [ProjectOptions.LevelHouse] = 11_000,
    };

    private static readonly LevelChoice[] Levels = [new("basement", "Kælder", -2800), new("ground", "Stueplan", 200), new("first", "1. sal", 3000)];

    private static readonly ProjectOptions OnGround = new() { ZeroLevel = "ground", ZeroTerrainAt = ProjectOptions.LevelHighest };

    // Highest terrain (12.25 m) on the ground floor (0.2 m): Revit's 0 at 12.05 m.
    private const double OnGroundMm = 12_050;

    private static LevelsChoice Opened(ProjectOptions? start = null, double dvr90Mm = 0, IReadOnlyDictionary<string, double>? points = null,
                                       IReadOnlyList<LevelChoice>? levels = null) =>
        new(start ?? new ProjectOptions(), dvr90Mm, points ?? Points, levels ?? Levels);

    [Fact]
    public void It_opens_on_absolute_relative_or_a_terrain_point_on_a_level()
    {
        var absolute = Opened(dvr90Mm: 0.9);
        Assert.Equal((LevelsWay.Absolute, "", false), (absolute.StartWay, absolute.StartFloor, absolute.StartedOnLevel));

        var relative = Opened(dvr90Mm: 12_345.4);
        Assert.Equal((LevelsWay.Relative, "12.35"), (relative.StartWay, relative.StartFloor));
        Assert.Equal((LevelsWay.Relative, "-1.00"), (Opened(dvr90Mm: -1000).StartWay, Opened(dvr90Mm: -1000).StartFloor));
        Assert.Equal((LevelsWay.Relative, "0.00"), (Opened(dvr90Mm: -1).StartWay, Opened(dvr90Mm: -1).StartFloor));

        var onLevel = Opened(OnGround, OnGroundMm);
        Assert.Equal((LevelsWay.OnLevel, "12.05", true, "ground"), (onLevel.StartWay, onLevel.StartFloor, onLevel.StartedOnLevel, onLevel.StartLevel));
        Assert.Null(onLevel.Missing);
    }

    // The level nearest Revit's 0 (the ground floor, usually) when none was set, or the one set is gone.
    [Fact]
    public void The_level_offered_is_the_one_set_else_the_nearest_revits_0()
    {
        Assert.Equal("ground", Opened().StartLevel);
        Assert.Equal("ground", Opened(OnGround with { ZeroLevel = "gone" }, 7000).StartLevel);
        Assert.Equal("first", Opened(OnGround with { ZeroLevel = "first" }, 7000).StartLevel);
        Assert.Equal("below", Opened(levels: [new("below", "", -200), new("above", "", 200)]).StartLevel);
        Assert.Null(Opened(levels: []).StartLevel);
    }

    [Fact]
    public void A_terrain_point_on_a_level_needs_a_terrain_and_a_level()
    {
        Assert.Equal(OnLevelMissing.Terrain, Opened(points: new Dictionary<string, double>()).Missing);
        Assert.Equal(OnLevelMissing.Terrain, Opened(points: new Dictionary<string, double>(), levels: []).Missing);
        Assert.Equal(OnLevelMissing.Levels, Opened(levels: []).Missing);

        // Set last time, but the terrain or the level is gone: opens on the number it gave, and says so.
        foreach (var gone in new[] { Opened(OnGround, OnGroundMm, points: new Dictionary<string, double>()), Opened(OnGround, OnGroundMm, levels: []),
                                     Opened(OnGround with { ZeroLevel = "gone" }, OnGroundMm) })
        {
            Assert.Equal((false, LevelsWay.Relative), (gone.StartedOnLevel, gone.StartWay));
            Assert.Equal(LevelsDrift.LevelGone, gone.Drift(false, false, null, null).Drift);
            Assert.Equal(LevelsDrift.LevelGone, gone.Drift(true, true, ProjectOptions.LevelHighest, "ground").Drift);
        }
    }

    [Fact]
    public void Revits_0_on_a_level_is_the_terrain_point_less_the_levels_height()
    {
        var c = Opened();
        Assert.Equal(10_300, c.OnLevelMm(ProjectOptions.LevelLowest, "ground"));
        Assert.Equal(13_300, c.OnLevelMm(ProjectOptions.LevelLowest, "basement"));
        Assert.Null(c.OnLevelMm(null, "ground"));
        Assert.Null(c.OnLevelMm(ProjectOptions.LevelLowest, null));
        Assert.Null(c.OnLevelMm(ProjectOptions.LevelAddress, "ground"));
        Assert.Null(c.OnLevelMm(ProjectOptions.LevelLowest, "gone"));
    }

    // Set before and untouched: the height kept, not worked out again; chosen again or "Use": the choice's.
    [Fact]
    public void What_it_gives_is_the_height_kept_until_chosen_again()
    {
        var c = Opened(OnGround, 12_000);
        Assert.True(c.Keeps(false, false));
        Assert.False(c.Keeps(true, false));
        Assert.False(c.Keeps(false, true));
        Assert.False(Opened(dvr90Mm: 12_000).Keeps(false, false));
        Assert.Equal(12_000, c.Gives(true, true, ProjectOptions.LevelHighest, "ground"));
        Assert.Equal(OnGroundMm, c.Gives(true, false, ProjectOptions.LevelHighest, "ground"));
        Assert.Equal(OnGroundMm, c.Gives(false, true, ProjectOptions.LevelHighest, "ground"));
        Assert.Null(c.Gives(false, false, null, "ground"));
    }

    // The terrain moved since it was set (1 mm or more), or its point is gone: said, nothing changed until "Use".
    [Fact]
    public void The_amber_line_says_when_the_terrain_moved_or_its_point_is_gone()
    {
        var at = ProjectOptions.LevelHighest;
        Assert.Equal((LevelsDrift.None, (double?)null), Opened(OnGround, OnGroundMm).Drift(true, true, at, "ground"));
        Assert.Equal(LevelsDrift.None, Opened(OnGround, OnGroundMm + 0.9).Drift(true, true, at, "ground").Drift);
        Assert.Equal((LevelsDrift.Moved, (double?)OnGroundMm), Opened(OnGround, OnGroundMm + 1).Drift(true, true, at, "ground"));
        Assert.Equal((LevelsDrift.Moved, (double?)OnGroundMm), Opened(OnGround, OnGroundMm - 1).Drift(true, true, at, "ground"));
        // Chosen again, "Use" pressed, or another way chosen: the line goes.
        Assert.Equal(LevelsDrift.None, Opened(OnGround, 9000).Drift(true, false, at, "ground").Drift);
        Assert.Equal(LevelsDrift.None, Opened(OnGround, 9000).Drift(false, true, at, "ground").Drift);
        // Without both choices nothing is worked out, so nothing has moved.
        Assert.Equal(LevelsDrift.None, Opened(OnGround, 9000).Drift(true, true, null, "ground").Drift);

        var pointGone = Opened(OnGround with { ZeroTerrainAt = ProjectOptions.LevelAddress }, OnGroundMm);
        Assert.Equal(LevelsDrift.PointGone, pointGone.Drift(true, true, ProjectOptions.LevelLowest, "ground").Drift);
        Assert.Equal(LevelsDrift.None, pointGone.Drift(true, false, ProjectOptions.LevelLowest, "ground").Drift);
    }

    // An untouched OK: the way, the floor's text and the choices as the window opened with them change nothing.
    [Fact]
    public void An_untouched_ok_reads_back_what_it_opened_with()
    {
        foreach (var (start, dvr90Mm) in new[] { (new ProjectOptions(), 0.0), (new ProjectOptions(), 12_345.0), (OnGround, 12_000.4) })
        {
            var c = Opened(start, dvr90Mm);
            var read = c.Read(c.StartWay, c.StartFloor, c.Keeps(false, false), start.ZeroTerrainAt, c.StartLevel);
            Assert.Equal(new LevelsRead(dvr90Mm, start.ZeroLevel, start.ZeroTerrainAt, false, false, false), read);
        }
    }

    [Fact]
    public void Absolute_is_revits_0_at_dvr90_0()
    {
        var read = Opened(OnGround, 12_000).Read(LevelsWay.Absolute, "12.00", false, ProjectOptions.LevelLowest, "ground");
        Assert.Equal(new LevelsRead(0, "", ProjectOptions.LevelHighest, false, false, false), read);
    }

    [Fact]
    public void A_relative_floor_is_the_number_typed_or_the_height_it_was_shown_from()
    {
        var c = Opened(dvr90Mm: 12_345.4);
        // As shown (2 decimals): the height it was shown from, to the whole mm.
        Assert.Equal(new LevelsRead(12_345, "", ProjectOptions.LevelLowest, false, false, false), c.Read(LevelsWay.Relative, " 12.35 ", false, null, null));
        Assert.Equal(12_500, c.Read(LevelsWay.Relative, "12.5", false, null, null).Dvr90Mm);
        Assert.Equal(12_500, c.Read(LevelsWay.Relative, "12,5", false, null, null).Dvr90Mm);
        Assert.Equal(-1_235, c.Read(LevelsWay.Relative, "-1.2346", false, null, null).Dvr90Mm);
        // Opened absolute: the field is empty, so whatever is typed is read.
        Assert.Equal(1, Opened(dvr90Mm: 0.4).Read(LevelsWay.Relative, "0.001", false, null, null).Dvr90Mm);
        // A level set before on a level and gone: Relative keeps its number, and the level is let go.
        var gone = Opened(OnGround with { ZeroLevel = "gone" }, OnGroundMm);
        Assert.Equal(new LevelsRead(OnGroundMm, "", ProjectOptions.LevelHighest, false, false, false), gone.Read(gone.StartWay, gone.StartFloor, false, null, null));
    }

    // 0 m (within 1 mm) would be absolute levels again; a word that isn't a number is said as that alone.
    [Theory]
    [InlineData("0", false, true)]
    [InlineData("0.0009", false, true)]
    [InlineData("-0.0009", false, true)]
    [InlineData("0.001", false, false)]
    [InlineData("", true, false)]
    [InlineData("   ", true, false)]
    [InlineData("abc", true, false)]
    [InlineData("NaN", true, false)]
    [InlineData("Infinity", true, false)]
    [InlineData("-Infinity", true, false)]
    [InlineData("∞", true, false)]
    public void A_floor_of_0_or_not_a_number_is_said(string floor, bool notNumber, bool zero)
    {
        var read = Opened(dvr90Mm: 12_000).Read(LevelsWay.Relative, floor, false, null, null);
        Assert.Equal((notNumber, zero, false), (read.FloorNotNumber, read.FloorZero, read.ChooseOnLevel));
        Assert.Equal(zero && !notNumber ? Math.Round(Typed.Number(floor)!.Value * 1000) : notNumber ? 0 : 1, read.Dvr90Mm);
    }

    [Fact]
    public void A_terrain_point_on_a_level_is_worked_out_at_ok_and_kept_as_a_number()
    {
        var c = Opened(OnGround, 12_000.4);
        // Untouched: the height kept, exact, even if the terrain moved since.
        Assert.Equal(new LevelsRead(12_000.4, "ground", ProjectOptions.LevelHighest, false, false, false),
                     c.Read(LevelsWay.OnLevel, "12.00", true, ProjectOptions.LevelLowest, "first"));
        // Chosen again or "Use": worked out now, to the whole mm.
        Assert.Equal(new LevelsRead(7_500, "first", ProjectOptions.LevelLowest, false, false, false),
                     c.Read(LevelsWay.OnLevel, "12.00", false, ProjectOptions.LevelLowest, "first"));
        Assert.Equal(new LevelsRead(12_050, "ground", ProjectOptions.LevelHighest, false, false, false),
                     Opened(dvr90Mm: 0).Read(LevelsWay.OnLevel, "", false, ProjectOptions.LevelHighest, "ground"));
        // Without both choices: asked to choose, and nothing set.
        Assert.Equal(new LevelsRead(0, "", ProjectOptions.LevelHighest, false, false, true),
                     c.Read(LevelsWay.OnLevel, "12.00", false, ProjectOptions.LevelLowest, null));
        Assert.Equal(new LevelsRead(0, "", ProjectOptions.LevelLowest, false, false, true),
                     Opened(levels: []).Read(LevelsWay.OnLevel, "", false, ProjectOptions.LevelLowest, null));
    }
}
