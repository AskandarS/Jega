using System.Text.Json;
using Jega.Core;

namespace Jega.Core.Tests;

public class ConfigTests
{
    // The config is meant to be read from JSON later: every value must survive the round trip.
    [Fact]
    public void ReadsBackFromJson()
    {
        var json = JsonSerializer.Serialize(new Config());
        Assert.Equal(json, JsonSerializer.Serialize(JsonSerializer.Deserialize<Config>(json)));
        Assert.Contains("\"AFSTAND_SKEL\"", json);
        Assert.Contains("\"Jega Line\"", json);
    }

    // AutoCAD's index: 1 red, 3 green, 4 cyan, 5 blue, 6 magenta, 7 black/white, 8 dark grey, 9 light grey, 30 orange.
    [Fact]
    public void The_layers_colours_tell_apart_what_the_legend_does()
    {
        var colour = new Config().Siteplan.Layers.ToDictionary(l => l.Name, l => l.Colour);
        // The neighbours' boundaries light grey, their buildings dark grey: the legend tells them apart.
        Assert.Equal(9, colour[SiteplanLayers.Neighbours]);
        Assert.Equal(8, colour[SiteplanLayers.NeighbourBuildings]);
        // The roof levels and the building numbers blue as the own buildings they stand in; the terrain's levels orange.
        Assert.Equal(5, colour[SiteplanLayers.Buildings]);
        Assert.Equal(colour[SiteplanLayers.Buildings], colour[SiteplanLayers.RoofLevels]);
        Assert.Equal(colour[SiteplanLayers.Buildings], colour[SiteplanLayers.BuildingNumbers]);
        Assert.Equal(30, colour[SiteplanLayers.Levels]);
        // The paths (94) and the gullies (92) greens kin to the roads' (3) they belong with; the manhole covers dark
        // blue (150), apart from the water's cyan (4).
        Assert.Equal(3, colour[SiteplanLayers.RoadEdges]);
        Assert.Equal(94, colour[SiteplanLayers.PathEdges]);
        Assert.Equal(92, colour[SiteplanLayers.Gullies]);
        Assert.Equal(150, colour[SiteplanLayers.Manholes]);
        Assert.Equal(4, colour[SiteplanLayers.Water]);
    }

    [Fact]
    public void AMissingValueKeepsItsDefault()
    {
        var c = JsonSerializer.Deserialize<Config>("""{"Revit":{"CrossMm":3}}""")!;
        Assert.Equal(3, c.Revit.CrossMm);
        Assert.Equal("Jega Edge", c.Revit.Edge.Name);
        Assert.Equal(2.5, c.Siteplan.SetbackM);
    }

    // Settings > Layers names each layer by Layer_<name> (looked up by name, so the build can't see one missing; the
    // window would then show the bare layer name). A layer added to Config needs its words in both languages.
    [Theory]
    [InlineData("Strings.resx")]
    [InlineData("Strings.da.resx")]
    public void EveryLayerHasItsNameInSettings(string resx)
    {
        var names = System.Xml.Linq.XDocument.Load(Path.Combine(AppContext.BaseDirectory, "Revit", resx)).Root!
            .Elements("data").Select(d => (string?)d.Attribute("name")).ToHashSet();
        foreach (var layer in new Config().Siteplan.Layers)
        {
            Assert.True(names.Contains("Layer_" + layer.Name), $"{resx}: no Layer_{layer.Name}");
        }
    }

    // Each terrain point Settings offers (ProjectOptions.TerrainLevels) is chosen, named and reported in its own words in
    // Revit: the choice in Settings, the point in the summaries, the receipt of Generate Terrain. Its strings are values,
    // so the build can't see a new one without its texts, and it would read as the lowest.
    [Theory]
    [InlineData("Strings.resx")]
    [InlineData("Strings.da.resx")]
    public void EveryTerrainPointHasItsTexts(string resx)
    {
        var names = System.Xml.Linq.XDocument.Load(Path.Combine(AppContext.BaseDirectory, "Revit", resx)).Root!
            .Elements("data").Select(d => (string?)d.Attribute("name")).ToHashSet();
        foreach (var at in ProjectOptions.TerrainLevels)
        {
            var name = char.ToUpperInvariant(at[0]) + at[1..];
            foreach (var key in new[] { $"Levels_At{name}", $"Dvr90_Point{name}", $"Generate_Made{name}" })
            {
                Assert.True(names.Contains(key), $"{resx}: no {key}");
            }
        }
    }
}
