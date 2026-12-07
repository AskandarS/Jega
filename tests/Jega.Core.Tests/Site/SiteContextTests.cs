using Jega.Core;
using static Jega.Core.Tests.Fixtures;

namespace Jega.Core.Tests;

// What a site says is missing, for the receipt after Load from Address: one line per layer, by the hub's part names.
public class SiteContextTests
{
    private static SiteContext Missing(params (string Part, string Why)[] parts) =>
        new(0, 0, null, null) { Missing = parts.ToDictionary(p => p.Part, p => p.Why) };

    [Fact]
    public void Nothing_missing_is_no_line()
    {
        Assert.Empty(Missing().MissingLayers());
    }

    [Fact]
    public void Each_part_is_its_layer_with_its_reason()
    {
        var site = Missing(("buildings", "b"), ("lots", "l"), ("roads", "r"), ("water", "w"), ("addresses", "a"), ("buildingNumbers", "n"));
        Assert.Equal(
            [(MissingLayer.Buildings, "b"), (MissingLayer.Lots, "l"), (MissingLayer.Roads, "r"), (MissingLayer.Water, "w"),
             (MissingLayer.Addresses, "a"), (MissingLayer.BuildingNumbers, "n")],
            site.MissingLayers());
    }

    [Fact]
    public void Covers_are_the_manholes_or_the_gullies_and_each_reason_is_said_once()
    {
        Assert.Equal([(MissingLayer.Covers, "m")], Missing(("manholes", "m")).MissingLayers());
        Assert.Equal([(MissingLayer.Covers, "g")], Missing(("gullies", "g")).MissingLayers());
        Assert.Equal([(MissingLayer.Covers, "down")], Missing(("manholes", "down"), ("gullies", "down")).MissingLayers());
        Assert.Equal([(MissingLayer.Covers, "m g")], Missing(("manholes", "m"), ("gullies", "g")).MissingLayers());
    }

    [Fact]
    public void Vegetation_is_the_trees_the_tree_groups_or_the_hedges()
    {
        foreach (var part in new[] { "trees", "treeGroups", "hedges" })
        {
            Assert.Equal([(MissingLayer.Vegetation, "v")], Missing((part, "v")).MissingLayers());
        }
        Assert.Equal([(MissingLayer.Vegetation, "t h")], Missing(("trees", "t"), ("hedges", "h")).MissingLayers());
    }

    [Fact]
    public void Without_the_buildings_the_surface_isn_t_said_too()
    {
        Assert.Equal([(MissingLayer.Surface, "s")], Missing(("surface", "s")).MissingLayers());
        Assert.Equal([(MissingLayer.Buildings, "b")], Missing(("buildings", "b"), ("surface", "s")).MissingLayers());
    }

    // Skagens Museum as kept: surroundings, terrain and context, no facts.
    private static StoredSite Museum() => Stored(DataText("skagens-museum-surroundings.json"), DataText("skagens-museum-terrain.csv"),
        DataText("skagens-museum-context.json"), null);

    [Fact]
    public void Read_back_only_the_parts_asked_for()
    {
        var all = SurroundingsJson.Read(DataText("skagens-museum-surroundings.json"));
        var (x, y) = (all.X, all.Y);

        var layers = SiteContext.FromStored(x, y, Museum(), parts: SiteParts.Layers);
        Assert.NotNull(layers.Lots);
        Assert.Equal((null, null, null, null), (layers.Terrain, layers.Grid, layers.ContextBuildings, layers.Facts));
        Assert.Empty(layers.Missing);

        var terrain = SiteContext.FromStored(x, y, Museum(), parts: SiteParts.Terrain);
        Assert.Equal((null, null), (terrain.Lots, terrain.Lot));
        Assert.Equal(TerrainGrid.Parse(DataText("skagens-museum-terrain.csv")).Count, terrain.Grid!.Count);
        Assert.Equal((terrain.Grid.Nx, terrain.Grid.Ny), (terrain.Terrain!.W, terrain.Terrain.H));

        // Asked for and not kept: said why, as above.
        var facts = SiteContext.FromStored(x, y, Museum(), parts: SiteParts.Facts | SiteParts.Buildings);
        Assert.Equal(["facts"], facts.Missing.Keys);
        Assert.NotNull(facts.ContextBuildings);

        // Not saying which: all of them.
        Assert.Equal(["facts"], SiteContext.FromStored(x, y, Museum()).Missing.Keys);
    }

    // Context Buildings and Refresh read the context alone: the buildings Context.Parse gives, else why under "context"
    // only, NotKept telling none kept (fetch) from one that can't be read (say so).
    [Fact]
    public void The_context_alone_is_read_as_Context_Parse_reads_it()
    {
        const SiteParts context = SiteParts.Buildings | SiteParts.Surface;
        var json = DataText("skagens-museum-context.json");
        static string Shape(ContextBuilding b) => FormattableString.Invariant($"{b.Own} {b.Base} {b.Top} {b.Ring.Count} {b.Roof?.Z.Count}");

        var read = SiteContext.FromStored(0, 0, Museum(), parts: context);
        Assert.Empty(read.Missing);
        Assert.Equal(Context.Parse(json).Select(Shape), read.ContextBuildings!.Select(Shape));
        Assert.Equal(read.ContextBuildings, SiteContext.FromStored(0, 0, new StoredSite(null, null, new(StoredBytes.Json(json)), null), parts: context)
            .ContextBuildings!, (a, b) => Shape(a) == Shape(b));

        var none = SiteContext.FromStored(0, 0, Stored(null, null, null, null), parts: context);
        Assert.Equal([("context", SiteContext.NotKept)], none.Missing.Select(m => (m.Key, m.Value)));
        var damaged = SiteContext.FromStored(0, 0, Stored(null, null, "not a context", null), parts: context);
        Assert.Equal([("context", Resources.Strings.Context_NotJson)], damaged.Missing.Select(m => (m.Key, m.Value)));
        Assert.Null(damaged.ContextBuildings);
    }

    // Every layer the surroundings' format keeps (the synthetic fetch has one of each) comes back from the model as the
    // format read it: none lost between SurroundingsJson.Read and the site.
    [Fact]
    public void Read_back_with_every_layer_the_surroundings_keep()
    {
        var json = DataText("synthetic-fetch-surroundings.json");
        var read = SiteContext.FromStored(0, 0, Stored(json, null, null, null), parts: SiteParts.Layers);
        Assert.Empty(read.Missing);
        Assert.Equal(SurroundingsJson.Write(SurroundingsJson.Read(json)), SurroundingsJson.Write(read));
        Assert.All(new object?[] { read.Lots, read.Buildings, read.Roads, read.Water, read.Roofs, read.Manholes, read.Gullies, read.Addresses,
            read.Trees, read.TreeGroups, read.Hedges }, layer => Assert.NotEmpty((System.Collections.IEnumerable)layer!));
    }

    [Fact]
    public void Read_back_at_the_surroundings_own_point()
    {
        // A model that doesn't know its address point (0, 0 given): the lot is still found by the surroundings' point,
        // which the plan was drawn from; without surroundings the point given.
        var all = SurroundingsJson.Read(DataText("skagens-museum-surroundings.json"));
        var read = SiteContext.FromStored(0, 0, Museum(), parts: SiteParts.Layers);
        Assert.Equal((all.X, all.Y), (read.X, read.Y));
        Assert.NotNull(read.OwnLot);
        Assert.Equal((1.0, 2.0), (SiteContext.FromStored(1, 2, Museum(), parts: SiteParts.Terrain) is var t ? (t.X, t.Y) : default));
    }

    [Fact]
    public void Parts_that_aren_t_layers_are_no_line()
    {
        // The terrain stops a load (required), the stored parts are the readers': none of them is a layer of the plan.
        Assert.Empty(Missing(("terrain", "t"), ("surroundings", "s"), ("context", "c"), ("facts", "f")).MissingLayers());
    }
}
