using System.Globalization;
using Jega.Core;
using static Jega.Core.Tests.Fixtures;

namespace Jega.Core.Tests;

// The kept surroundings' fetchedUtc is noon UTC, so the credit's date is the same from UTC−12 to UTC+11. A change that
// only tidies SiteplanDxf must leave Data/skagens-museum-siteplan*.dxf as they are; JEGA_UPDATE_GOLDEN=1 writes the
// drawings over them instead.
public class SiteplanGoldenTests
{
    private const string Address = "Brøndumsvej 4, 9990 Skagen";

    private static readonly SiteContext Kept = SurroundingsJson.Read(DataText("skagens-museum-surroundings.json"));

    private static readonly TerrainGrid Grid = TerrainGrid.Load(DataPath("skagens-museum-terrain.csv"));

    private static readonly CultureInfo Da = CultureInfo.GetCultureInfo("da-DK");

    // The plan of what is kept, $margin m round the lot, with the terrain $grid as kept from $look's origin.
    private static string Plan(SiteplanDxf.Look look, double margin = 10, TerrainGrid? grid = null) =>
        SiteplanDxf.Write(Kept, new(look.Origin is { } o ? Dtm.FromGrid(grid ?? Grid, o.X, o.Y) : Dtm.FromGrid(grid ?? Grid, Kept.X, Kept.Y),
            Kept.Window(margin), look)).Dxf;

    [Fact]
    public void Danish_with_the_defaults()
    {
        var dxf = Plan(new(Address, Da, 2.5));
        AssertGolden("skagens-museum-siteplan.dxf", dxf);
    }

    [Fact]
    public void English_from_the_origin_with_layers_hidden_and_ridge_over_eaves()
    {
        // 0,0 at the project's origin; two layers left out; ridge over eaves on every building from 10 m², a crowded one kept.
        var origin = ProjectOrigin.Of(Kept.X, Kept.Y);
        var terrain = TerrainGrid.Parse(Dtm.FromGrid(Grid, Kept.X, Kept.Y).TerrainCsv(origin.X, origin.Y));
        var dxf = Plan(new(Address, CultureInfo.GetCultureInfo("en-GB"), 3, ["SKELMAAL", "STI"], new SiteplanDxf.RoofLabels(10, false, false), origin),
            50, terrain);
        AssertGolden("skagens-museum-siteplan-options.dxf", dxf);
    }

    // The defaults' drawing with 0,0 at $origin.
    private static string Danish(PointM origin) =>
        SiteplanDxf.Write(Kept, new(Dtm.FromGrid(Grid, Kept.X, Kept.Y), Kept.Window(10), new(Address, Da, 2.5, Origin: origin))).Dxf;

    [Fact]
    public void Danish_from_the_project_s_origin()
    {
        // The address point to whole metres, 0.09 m east and 0.18 m south of it: the cross at 0,0 on NULPUNKT, a small
        // one at the address point on ADRESSEPUNKT, both in the legend; the note gives both.
        var dxf = Danish(ProjectOrigin.Of(Kept.X, Kept.Y));
        AssertGolden("skagens-museum-siteplan-origin.dxf", dxf);
    }

    [Fact]
    public void Drawn_again_from_the_terrain_kept_from_the_origin()
    {
        // As the model keeps it with an origin: the terrain's CSV from the origin, and the same drawing.
        var origin = ProjectOrigin.Of(Kept.X, Kept.Y);
        var terrain = TerrainGrid.Parse(Dtm.FromGrid(Grid, Kept.X, Kept.Y).TerrainCsv(origin.X, origin.Y));
        var dxf = Plan(new(Address, Da, 2.5, Origin: origin), grid: terrain);
        AssertGolden("skagens-museum-siteplan-origin.dxf", dxf);
    }

    [Fact]
    public void An_origin_at_the_address_point_draws_as_without_one() =>
        AssertGolden("skagens-museum-siteplan.dxf", Danish(new PointM(Kept.X, Kept.Y)));

    [Fact]
    public void Turned_to_project_north_the_lot_turns_and_the_frame_and_texts_stay_straight()
    {
        var straight = Plan(new(Address, Da, 2.5));
        var turned = Plan(new(Address, Da, 2.5, TurnDeg: 90));
        // The lot's first corner, turned 90° counter-clockwise about the address point (the drawing's 0,0, in mm).
        var (ax, ay) = Vertices(straight, "GRUND")[0];
        var (bx, by) = Vertices(turned, "GRUND")[0];
        Assert.Equal(-ay, bx, 1);
        Assert.Equal(ax, by, 1);
        // The frame still lies straight: two distinct x and two distinct y among its corners.
        var frame = Vertices(turned, "RAMME").Take(4).ToList();
        Assert.Equal(2, frame.Select(p => Math.Round(p.X)).Distinct().Count());
        Assert.Equal(2, frame.Select(p => Math.Round(p.Y)).Distinct().Count());
        // The title stands straight, the north arrow's N is turned 90° with the arrow, and the note says so.
        Assert.Contains("\n1\nSituationsplan: Br\\U+00F8ndumsvej 4, 9990 Skagen\n50\n0.00\n", turned);
        Assert.Contains("\n1\nN\n50\n90.00\n", turned);
        Assert.Contains("drejet 90,0\\U+00B0 fra geografisk nord", turned);
        Assert.DoesNotContain("arbejdsretning", straight);
        // The terrain is read where the corners are on the ground, not where they are drawn. Turned 180° (the window
        // keeps its shape, so the scale and the corners marked are the same; turned 90° it can change scale): the same
        // levels at the corners, and the notes' terrain on the lot and at the address point are the same.
        var upsideDown = Plan(new(Address, Da, 2.5, TurnDeg: 180));
        Assert.Equal(Vertices(straight, "KOTER").Count, Vertices(upsideDown, "KOTER").Count);
        Assert.Equal(Texts(straight, "KOTER"), Texts(upsideDown, "KOTER"));
        Assert.Equal(Texts(straight, "TEKST").Where(t => t.StartsWith("Terr")), Texts(upsideDown, "TEKST").Where(t => t.StartsWith("Terr")));
        Assert.Contains(Texts(straight, "TEKST"), t => t.StartsWith("Terr"));
        AssertGolden("skagens-museum-siteplan-turned.dxf", Plan(new(Address, Da, 2.5, TurnDeg: 30)));
    }

    [Fact]
    public void The_frame_and_the_scale_stay_when_the_view_switches_between_true_and_project_north()
    {
        // A project turned 30°: drawn north up for a True North view and turned for a Project North view, each with the
        // project's turn to fit (fitTurnDeg), the frame has the same size and the scale is the same, so switching the
        // view doesn't make the plan jump.
        var trueNorth = Plan(new(Address, Da, 2.5, FitTurnDeg: 30));
        var projectNorth = Plan(new(Address, Da, 2.5, TurnDeg: 30, FitTurnDeg: 30));
        static (double W, double H) Size(List<(double X, double Y)> c) => (c.Max(p => p.X) - c.Min(p => p.X), c.Max(p => p.Y) - c.Min(p => p.Y));
        var (a, b) = (Size(Vertices(trueNorth, "RAMME").Take(4).ToList()), Size(Vertices(projectNorth, "RAMME").Take(4).ToList()));
        Assert.Equal(a.W, b.W, 1);
        Assert.Equal(a.H, b.H, 1);
        static string Scale(string dxf) => System.Text.RegularExpressions.Regex.Match(dxf, @"1:([\d.,]+) \(A3\)").Groups[1].Value;
        Assert.Equal(Scale(trueNorth), Scale(projectNorth));
        Assert.NotEmpty(Scale(trueNorth));
        // Without a turn at all the frame lies tight round the lot, as the golden file has it.
        AssertGolden("skagens-museum-siteplan.dxf", Plan(new(Address, Da, 2.5)));
    }

    [Fact]
    public void The_scale_has_its_heading_and_bar_but_no_box_round_them()
    {
        // No box of the column's width by its height (SheetLayout: 70 × 20 mm on paper): the frame, the bar's three
        // boxes and the miniature's box are the only rectangles on RAMME.
        var dxf = Plan(new(Address, Da, 2.5));
        var scale = int.Parse(System.Text.RegularExpressions.Regex.Match(dxf, @"LESTOK 1:(\d+) \(A3\)").Groups[1].Value, CultureInfo.InvariantCulture);
        static (double W, double H) Size(List<(double X, double Y)> c) => (c.Max(p => p.X) - c.Min(p => p.X), c.Max(p => p.Y) - c.Min(p => p.Y));
        Assert.DoesNotContain(Polylines(dxf, "RAMME"), p => Size(p) is var (w, h)
            && Math.Abs(w - SheetLayout.ColumnMm * scale) < 1 && Math.Abs(h - SheetLayout.ScaleMm * scale) < 1);
        Assert.Contains("\n1\nm\n", dxf);
        Assert.Equal(3, Polylines(dxf, "RAMME").Count(p => p.Count == 4 && Size(p).H < 3 * scale));
    }

    [Fact]
    public void The_texts_given_out_are_the_dxf_s_turned_and_with_layers_hidden()
    {
        // What Terrain Line keeps clear of: every TEXT of the file, where and as large as the file has it.
        var request = new SiteplanDxf.Request(Dtm.FromGrid(Grid, Kept.X, Kept.Y), Kept.Window(10), new(Address, Da, 2.5, ["SKELMAAL"], TurnDeg: 30));
        var dxf = SiteplanDxf.Write(Kept, request).Dxf;
        var inv = CultureInfo.InvariantCulture;
        // The text unescaped (\U+00F8 → ø) and 72: 0 from the left, 1 centred.
        static string Text(string s) => System.Text.RegularExpressions.Regex.Replace(s, @"\\U\+([0-9A-F]{4})", u => ((char)Convert.ToInt32(u.Groups[1].Value, 16)).ToString());
        var inFile = System.Text.RegularExpressions.Regex.Matches(dxf,
                "\n0\nTEXT\n8\n[^\n]*\n10\n([^\n]*)\n20\n([^\n]*)\n30\n0.0\n40\n([^\n]*)\n1\n([^\n]*)\n50\n([^\n]*)\n72\n([01])\n")
            .Select(m => $"{m.Groups[1].Value} {m.Groups[2].Value} {m.Groups[3].Value} {Text(m.Groups[4].Value)} {m.Groups[5].Value} {m.Groups[6].Value}").ToList();
        var given = SiteplanDxf.Texts(Kept, request).Select(t =>
            $"{t.X.ToString("0.000", inv)} {t.Y.ToString("0.000", inv)} {t.H.ToString("0.000", inv)} {t.S} {t.Rot.ToString("0.00", inv)} {(t.Left ? 0 : 1)}").ToList();
        Assert.Equal(inFile, given);
        Assert.Contains(given, t => t.EndsWith(" 0", StringComparison.Ordinal));
        Assert.Contains(SiteplanDxf.Texts(Kept, request), t => t.S.StartsWith("Situationsplan: ", StringComparison.Ordinal));
    }

    // Each polyline on $layer, its vertices in the file's order (mm).
    private static List<List<(double X, double Y)>> Polylines(string dxf, string layer) =>
        [.. System.Text.RegularExpressions.Regex.Matches(dxf, $"\n0\nPOLYLINE\n8\n{layer}\n(?:.*?)\n0\nSEQEND\n",
                System.Text.RegularExpressions.RegexOptions.Singleline)
            .Select(m => Vertices(m.Value, layer))];

    // The vertices of the polylines on $layer, in the file's order (mm).
    private static List<(double X, double Y)> Vertices(string dxf, string layer) =>
        System.Text.RegularExpressions.Regex.Matches(dxf, $"\n0\nVERTEX\n8\n{layer}\n10\n([-0-9.]+)\n20\n([-0-9.]+)\n")
            .Select(m => (double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture))).ToList();

    // The texts on $layer, sorted.
    private static List<string> Texts(string dxf, string layer) =>
        System.Text.RegularExpressions.Regex.Matches(dxf, $"\n0\nTEXT\n8\n{layer}\n(?:[^\n]*\n){{9}}([^\n]*)\n").Select(m => m.Groups[1].Value).Order().ToList();
}
