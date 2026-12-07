using System.Globalization;
using System.Text;
using Jega.Core;

namespace Jega.Core.Tests;

public class OwnSiteDataTests
{
    private static readonly SiteContext Museum = SurroundingsJson.Read(Fixtures.DataText("skagens-museum-surroundings.json"));

    private static readonly TerrainGrid MuseumTerrain = TerrainGrid.Load(Fixtures.DataPath("skagens-museum-terrain.csv"));

    // ── Archive ─────────────────────────────────────────────────────────────

    [Fact]
    public void Archive_FilArkiv_by_the_code_with_its_zeros()
    {
        Assert.Equal(new SiteArchive("0791", "Viborg Kommune", "FilArkiv", "https://public.filarkiv.dk/791"), OwnSiteData.Archive("0791"));
        Assert.Equal(new SiteArchive("791", "Viborg Kommune", "FilArkiv", "https://public.filarkiv.dk/791"), OwnSiteData.Archive("791"));
    }

    [Fact]
    public void Archive_WebLager_goes_to_its_front_page()
    {
        Assert.Equal(new SiteArchive("0851", "Aalborg Kommune", "WebLager", "https://weblager.dk/"), OwnSiteData.Archive("0851"));
    }

    [Theory]
    [InlineData("0169")]
    [InlineData("0813")]  // Frederikshavn, Skagens Museum's: not in the list
    public void Archive_not_in_the_list_has_no_link(string code)
    {
        Assert.Equal(new SiteArchive(code, null, null, null), OwnSiteData.Archive(code));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("ukendt")]
    [InlineData(" 0791")]
    public void Archive_without_a_code_is_nothing(string? code)
    {
        Assert.Null(OwnSiteData.Archive(code));
    }

    [Fact]
    public void All_fifteen_municipalities_of_the_mails()
    {
        Assert.Equal(15, OwnSiteData.Archives.Count);
        Assert.All(OwnSiteData.Archives.Values, a => Assert.Contains(a.System, new[] { "FilArkiv", "WebLager" }));
        Assert.All(OwnSiteData.Archives.Values.Where(a => a.System == "WebLager"), a => Assert.Equal("https://weblager.dk/", a.Url));
    }

    // ── Municipality code ──────────────────────────────────────────────────

    [Fact]
    public void Municipality_code_from_the_lot_at_the_point()
    {
        Assert.Equal("0813", OwnSiteData.MunicipalityCode(Museum));
        Assert.Null(OwnSiteData.MunicipalityCode(null));
        Assert.Null(OwnSiteData.MunicipalityCode(Museum with { X = Museum.X + 10_000 }));  // no lot at the point
        Assert.Null(OwnSiteData.MunicipalityCode(Square(new Dictionary<string, string>())));
    }

    // ── Roofs ──────────────────────────────────────────────────────────────

    [Fact]
    public void Roof_with_its_ridge_ground_area_and_bbr_id()
    {
        var site = Square(new Dictionary<string, string> { ["kommunekode"] = "0101" }) with { Roofs = [new(10, 10, 15.625, null)] };

        var part = OwnSiteData.Roofs(site.WithTerrain(Grid((x, y) => 10), new PointM(0, 0)));

        Assert.True(part.IsOk);
        Assert.Equal(new SiteRoof(10, 10, "bbr-1", 16, 15.625, null, 10), Assert.Single(part.Value!));
    }

    // A roof is its building's by the same tolerance in Grunden as on the plan: 3 mm off the middle (rounding, a turned
    // plan) is still the building, so Grunden never has fewer roofs than the plan.
    [Fact]
    public void A_roof_a_little_off_its_buildings_middle_is_still_its()
    {
        var site = Square(new Dictionary<string, string> { ["kommunekode"] = "0101" }) with { Roofs = [new(10.003, 10, 15.625, null)] };
        Assert.Equal("bbr-1", Assert.Single(OwnSiteData.Roofs(site).Value!).BbrId);
        Assert.Same(site.Buildings![0], BuildingHeights.BuildingOf(site.Roofs![0], site.Buildings));
    }

    // Two buildings whose middles lie 1 cm apart (one doubled in GeoDanmark, a court inside a block): each roof is the
    // nearest building's, not the first within 5 cm.
    [Fact]
    public void Each_roof_is_its_nearest_buildings()
    {
        Feature Building(double dx, string id) => new([Fixtures.Rect(8 + dx, 8, 12 + dx, 12)], new() { ["BBRUUID"] = id });
        var site = Square(new Dictionary<string, string> { ["kommunekode"] = "0101" }) with
        {
            Buildings = [Building(0, "bbr-1"), Building(0.01, "bbr-2")],
            Roofs = [new(10, 10, 15.625, null), new(10.01, 10, 16.5, null)],
        };
        Assert.Same(site.Buildings[1], BuildingHeights.BuildingOf(site.Roofs[1], site.Buildings));
        Assert.Equal(["bbr-1", "bbr-2"], OwnSiteData.Roofs(site).Value!.Select(r => r.BbrId).Order());
    }

    [Fact]
    public void Skagens_Museum_roofs_largest_first()
    {
        var roofs = OwnSiteData.Roofs(Museum.WithTerrain(MuseumTerrain, null)).Value!;

        Assert.Equal(Museum.Roofs!.Count, roofs.Count);
        Assert.Equal(roofs.OrderByDescending(r => r.AreaM2).Select(r => r.AreaM2), roofs.Select(r => r.AreaM2));
        Assert.Equal(Museum.Roofs.Select(r => r.Ridge).Order(), roofs.Select(r => r.RidgeM).Order());
        Assert.All(roofs, r => Assert.NotNull(r.GroundM));
        // The house: the outline SkagensMuseumTests measures, whose lowest corner is -0.269 m.
        var house = roofs[0];
        Assert.Equal(-0.269, house.GroundM!.Value, 2);
        Assert.NotNull(house.BbrId);
    }

    [Fact]
    public void Roofs_without_terrain_have_no_ground()
    {
        var part = OwnSiteData.Roofs(Museum);
        Assert.True(part.IsOk);
        Assert.All(part.Value!, r => Assert.Null(r.GroundM));
    }

    [Fact]
    public void Roofs_not_kept_are_skipped_none_on_the_lot_are_data()
    {
        Assert.Equal(new SitePart(SitePartStatus.Skipped), OwnSiteData.Roofs(Museum.WithTerrain(MuseumTerrain, null) with { Roofs = null }).Part);
        Assert.Equal(SitePartStatus.Skipped, OwnSiteData.Roofs(null).Part.Status);
        var none = OwnSiteData.Roofs(Museum.WithTerrain(MuseumTerrain, null) with { Roofs = [] });
        Assert.True(none.IsOk);
        Assert.Empty(none.Value!);
    }

    // ── Terrain ────────────────────────────────────────────────────────────

    [Fact]
    public void Terrain_over_the_lot_and_along_the_house()
    {
        // The ground falls 2 m over the lot, west to east; the house reaches from x 2 to 16: 9.2 to 10.6 along it.
        var site = Square(new Dictionary<string, string>(), house: [new(2, 8), new(16, 8), new(16, 12), new(2, 12), new(2, 8)]);

        var part = OwnSiteData.Terrain(site.WithTerrain(Grid((x, y) => 9 + x / 10), new PointM(0, 0)));

        Assert.True(part.IsOk);
        var t = part.Value!;
        Assert.Equal((9.0, 11.0), (Math.Round(t.LowM, 6), Math.Round(t.HighM, 6)));
        Assert.Equal((9.2, 10.6), (Math.Round(t.HouseLowM!.Value, 6), Math.Round(t.HouseHighM!.Value, 6)));
    }

    [Fact]
    public void Terrain_under_the_buildings_counts_as_on_the_site_plan()
    {
        // A mound under the house only: the terrain model's ground there is ground (DHM fills it in under buildings), so
        // the lot's span takes it, as the site plan's note, the Toposolid and the terrain lines do.
        var site = Square(new Dictionary<string, string>());
        var grid = Grid((x, y) => x is > 8 and < 12 && y is > 8 and < 12 ? 50 : 4);
        var t = OwnSiteData.Terrain(site.WithTerrain(grid, new PointM(0, 0))).Value!;
        Assert.Equal((4.0, 50.0), (t.LowM, t.HighM));
        Assert.Equal((t.LowM, t.HighM), BuildingHeights.LotRange(Dtm.FromGrid(grid, 0, 0), site.OwnLot!.Rings));
    }

    [Fact]
    public void Terrain_without_a_house_has_no_house_figures()
    {
        var site = Square(new Dictionary<string, string>()) with { Buildings = [] };
        var t = OwnSiteData.Terrain(site.WithTerrain(Grid((x, y) => 5), new PointM(0, 0))).Value!;
        Assert.Equal(new SiteTerrain(5, 5, null, null), t);
    }

    [Fact]
    public void Skagens_Museum_terrain()
    {
        var t = OwnSiteData.Terrain(Museum.WithTerrain(MuseumTerrain, null)).Value!;

        Assert.True(t.LowM < t.HighM);
        // Along the house: as SkagensMuseumTests and Settings' ±0.00 have it (2958.521 mm highest, -269.263 mm lowest).
        Assert.Equal(2.959, t.HouseHighM!.Value, 3);
        Assert.Equal(-0.269, t.HouseLowM!.Value, 2);
    }

    [Fact]
    public void Terrain_not_had_is_skipped()
    {
        Assert.Equal(new SitePart(SitePartStatus.Skipped), OwnSiteData.Terrain(Museum).Part);
        Assert.Equal(SitePartStatus.Skipped, OwnSiteData.Terrain(null).Part.Status);
        Assert.Equal(SitePartStatus.Skipped, OwnSiteData.Terrain((Museum with { X = Museum.X + 10_000 }).WithTerrain(MuseumTerrain, null)).Part.Status);
        // The lot far off the terrain: no node on it.
        Assert.Equal(SitePartStatus.Skipped, OwnSiteData.Terrain(Square(new Dictionary<string, string>()).WithTerrain(Grid((x, y) => 5), new PointM(1000, 1000))).Part.Status);
    }

    // A lot from -1 to 21 m with the point in its middle and one building ($house; default a 4 × 4 m square round 10, 10),
    // UTM32 m from 0,0.
    private static SiteContext Square(Dictionary<string, string> lotProps, List<PointM>? house = null)
    {
        List<PointM> lot = [new(-1, -1), new(21, -1), new(21, 21), new(-1, 21), new(-1, -1)];
        house ??= [new(8, 8), new(12, 8), new(12, 12), new(8, 12), new(8, 8)];
        return new SiteContext(10, 10, lot, null)
        {
            Reach = 50, Lots = [new([lot], lotProps)], Buildings = [new([house], new Dictionary<string, string> { ["BBRUUID"] = "bbr-1" })], Roads = [],
        };
    }

    // A terrain grid from 0 to 20 m every metre, mm from 0,0, its elevation $z(x, y) in m.
    private static TerrainGrid Grid(Func<double, double, double> z)
    {
        var csv = new StringBuilder();
        for (var y = 0; y <= 20; y++)
        {
            for (var x = 0; x <= 20; x++)
            {
                csv.Append(CultureInfo.InvariantCulture, $"{x * 1000},{y * 1000},{z(x, y) * 1000}\n");
            }
        }
        return TerrainGrid.Parse(csv.ToString());
    }
}
