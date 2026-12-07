using System.Text.RegularExpressions;
using Jega.Core;
using static Jega.Core.Tests.Fixtures;

namespace Jega.Core.Tests;

// The surroundings as the model keeps them: the made-up site with every layer, byte for byte as Data/synthetic-surroundings.json
// (JEGA_UPDATE_GOLDEN=1 writes it over instead), and a file from 0.9, before the covers, addresses and vegetation.
public class SurroundingsJsonTests
{
    [Fact]
    public void The_made_up_site_is_kept_as_the_golden_file()
    {
        var json = SurroundingsJson.Write(SiteplanAllLayersGoldenTests.Site());
        AssertGolden("synthetic-surroundings.json", Regex.Replace(json, "\"writtenBy\":\"[^\"]*\"", "\"writtenBy\":\"JEGA\""));
    }

    [Fact]
    public void Read_back_and_written_again_it_is_the_same()
    {
        var json = SurroundingsJson.Write(SiteplanAllLayersGoldenTests.Site());
        var back = SurroundingsJson.Read(json);
        Assert.Equal(json, SurroundingsJson.Write(back));
        Assert.Equal((110.0, 215.0, 30.0), (back.X, back.Y, back.Reach));
        Assert.Equal(SiteplanAllLayersGoldenTests.Site().Lot, back.Lot);
    }

    [Fact]
    public void A_file_from_0_9_reads_without_the_layers_added_since()
    {
        var read = SurroundingsJson.Read(DataText("skagens-museum-surroundings.json"));
        Assert.Equal((null, null, null, null, null, null), (read.Manholes, read.Gullies, read.Addresses, read.Trees, read.TreeGroups, read.Hedges));
        Assert.Equal((595128.91, 6399156.18, 50.0), (Math.Round(read.X, 2), Math.Round(read.Y, 2), read.Reach));
        Assert.Equal(new DateTime(2026, 10, 21, 12, 0, 0, DateTimeKind.Utc), read.FetchedUtc);
        Assert.Equal(read.OwnLot!.Rings[0], read.Lot);
        Assert.NotNull(read.Water);
        Assert.NotNull(read.Roofs);
    }
}
