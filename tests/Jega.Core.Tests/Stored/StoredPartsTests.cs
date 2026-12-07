using Jega.Core.Resources;
using static Jega.Core.Tests.Fixtures;

namespace Jega.Core.Tests;

// What Settings' "Jega in the model" shows of each stored part, measured from Skagens Museum as kept.
public class StoredPartsTests
{
    [Fact]
    public async Task Each_part_is_measured_from_its_bytes()
    {
        var facts = (await SiteFetchOfflineTests.SkagensMuseum().Fetcher("test-key").FetchFacts(SiteFetchOfflineTests.Skagen)).ToJson();
        var (surroundingsJson, csv, contextJson) =
            (DataText("skagens-museum-surroundings.json"), DataText("skagens-museum-terrain.csv"), DataText("skagens-museum-context.json"));
        var stored = Stored(surroundingsJson, csv, contextJson, facts);

        var measured = StoredParts.Measure(stored);

        Assert.Equal(StoredParts.Data, measured.Select(p => p.Part));
        Assert.All(measured, p => Assert.Null(p.Problem));
        Assert.Equal([stored.Surroundings!.Size, stored.Terrain!.Size, stored.Context!.Size, stored.Facts!.Size], measured.Select(p => p.Bytes));

        var surroundings = SurroundingsJson.Read(surroundingsJson);
        var terrain = TerrainGrid.Parse(csv);
        Assert.Equal([surroundings.Buildings!.Count, surroundings.Addresses?.Count ?? 0], measured[0].Content.Skip(1));
        Assert.Equal([terrain.Count, 0.4], measured[1].Content);
        // The fixture's context is from before the surface: its masses, as Context.Parse makes them, and no surface.
        Assert.Equal([Context.Parse(contextJson).Count, 0, 0], measured[2].Content);
        Assert.Equal(surroundings.FetchedUtc, StoredParts.Fetched(measured));
    }

    [Fact]
    public void Parts_not_kept_are_left_out_and_one_that_cant_be_read_says_why()
    {
        var measured = StoredParts.Measure(new StoredSite(null, new([1, 2, 3]), new([]), new(StoredBytes.Json("{}"))));

        Assert.Equal([StoredBytes.TerrainName, StoredBytes.FactsName], measured.Select(p => p.Part));
        Assert.Equal((3L, Strings.Grid_Damaged), (measured[0].Bytes, measured[0].Problem));
        Assert.Equal(SiteContext.NotKept, measured[1].Problem);
        Assert.Null(StoredParts.Fetched(measured));
    }

    // The context is measured as Context.Parse reads it: one from another Jega (version, units) can't be read, said as
    // Refresh says it, and the buildings are the masses it makes (one of two corners or no height is none).
    [Fact]
    public void The_context_is_measured_as_it_is_read()
    {
        const string building = """{ "own": false, "base": 1000, "top": 5000, "ring": [[0, 0], [1000, 0], [1000, 1000]] }""";
        const string flat = """{ "own": false, "base": 1000, "top": 1000, "ring": [[0, 0], [1000, 0], [1000, 1000]] }""";
        string Context(int version, string units) => $$"""{ "version": {{version}}, "units": "{{units}}", "buildings": [{{building}}, {{flat}}] }""";
        PartMeasure Measured(string json) => StoredParts.Measure(Stored(null, null, json, null)).Single();

        Assert.Equal([1, 0, 0], Measured(Context(1, "mm")).Content);
        Assert.Equal(Strings.Context_NotContext, Measured(Context(2, "mm")).Problem);
        Assert.Equal(Strings.Context_NotMm, Measured(Context(1, "m")).Problem);
    }

    [Theory]
    [InlineData("Strings.resx")]
    [InlineData("Strings.da.resx")]
    public void Every_part_has_its_name_content_and_loss_in_Settings(string resx)
    {
        var names = System.Xml.Linq.XDocument.Load(Path.Combine(AppContext.BaseDirectory, "Revit", resx)).Root!
            .Elements("data").Select(d => (string)d.Attribute("name")!).ToHashSet();
        foreach (var part in StoredParts.Data.Concat(StoredParts.Elements))
        {
            foreach (var key in new[] { $"Model_{part}", $"Model_{part}_Content", $"Model_{part}_Loses" })
            {
                Assert.True(names.Contains(key), $"{resx}: no {key}");
            }
        }
    }
}
