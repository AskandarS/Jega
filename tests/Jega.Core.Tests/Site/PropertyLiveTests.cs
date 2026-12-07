using System.Text.Json;
using Jega.Core;

namespace Jega.Core.Tests;

// Needs a Datafordeler key in JEGA_DATAFORDELER_KEY, else skipped. With JEGA_LIVE_OUT set, the answers land there as
// skagens-museum-{dar|bbr|mat}-{entity}.json (an array of the answers' "data", in the order asked): PropertyTests'
// fixtures in Data/.
public class PropertyLiveTests
{
    [LiveFact("JEGA_DATAFORDELER_KEY")]
    public async Task Skagens_Museum_property()
    {
        var fetcher = new SiteFetcher(Environment.GetEnvironmentVariable("JEGA_DATAFORDELER_KEY")!, "");
        var hit = Assert.Single(await fetcher.SearchAddress("Brøndumsvej 4 Skagen"), h => h.Text.StartsWith("Brøndumsvej 4,") && h.Text.Contains("9990"));
        var (text, x, y) = await fetcher.AddressPoint(hit.Id!);
        var answers = new List<(string Entity, string Data)>();
        var log = new List<string>();
        var facts = await Property.Fetch(async (service, query, what, ct) =>
        {
            var data = await fetcher.Graph(service, query, what, ct);
            lock (answers)
            {
                answers.Add((what["Datafordeleren ".Length..], data.GetRawText()));
            }
            return data;
        }, new SiteAddress(text, x, y, null), log.Add);

        // The house number found from the point and the text is the one the address search gave (Adressevælger's ids
        // are DAR's).
        Assert.True(facts.HouseNumber.IsOk, facts.HouseNumber.Part.Why);
        Assert.Equal(hit.Id, facts.HouseNumber.Value);
        foreach (var part in new[] { facts.Parcels.Part, facts.LotParcels.Part, facts.Lot.Part, facts.Ejerlav.Part, facts.Buildings.Part,
                     facts.Cases.Part, facts.Floors, facts.Units.Part, facts.Ownership.Agricultural.Part, facts.Ownership.Condominium.Part,
                     facts.Ownership.ForeignGround.Part })
        {
            Assert.True(part.IsOk, part.Why);
        }
        Assert.NotEmpty(facts.Parcels.Value!);
        Assert.NotEmpty(facts.Lot.Value!.Parcels);
        Assert.NotNull(facts.Lot.Value.AreaM2);
        Assert.NotEqual("", facts.Ejerlav.Value);
        Assert.Contains(facts.Buildings.Value!, b => b.UseCode == 412);

        if (Environment.GetEnvironmentVariable("JEGA_LIVE_OUT") is { Length: > 0 } outDir)
        {
            foreach (var g in answers.GroupBy(a => a.Entity))
            {
                var register = g.Key.Split('_')[0].ToLowerInvariant();
                var name = g.Key[(g.Key.IndexOf('_') + 1)..].ToLowerInvariant();
                var json = "[\n" + string.Join(",\n", g.Select(a => a.Data)) + "\n]\n";
                File.WriteAllText(Path.Combine(outDir, $"skagens-museum-{register}-{name}.json"), json);
            }
            File.WriteAllText(Path.Combine(outDir, "skagens-museum-property-log.txt"), string.Join("\n", log));
        }
    }
}
