using System.Text.Json;
using static Jega.Core.Tests.FakeServices;

namespace Jega.Core.Tests;

// Datafordeler's shared parts on their own: the "in" lists, the box, the paging. No network.
public class DatafordelerTests
{
    [Fact]
    public async Task In_asks_100_at_a_time_quoted_or_as_numbers()
    {
        var asked = new List<string>();
        Task<List<string>> Ask(string list)
        {
            asked.Add(list);
            return Task.FromResult(new List<string> { list });
        }
        var ids = Enumerable.Range(1, 201).Select(i => i.ToString()).ToList();

        Assert.Equal(3, (await Datafordeler.In(ids, Ask)).Count);
        Assert.Equal([JsonSerializer.Serialize(ids.Take(100)), JsonSerializer.Serialize(ids.Skip(100).Take(100)), "[\"201\"]"], asked);

        asked.Clear();
        await Datafordeler.In(["1234567", "7654321"], Ask, quoted: false);
        Assert.Equal(["[1234567, 7654321]"], asked);

        asked.Clear();
        Assert.Empty(await Datafordeler.In([], Ask));
        Assert.Empty(asked);
    }

    [Fact]
    public void BoxWkt_is_the_closed_ring_to_the_centimetre()
    {
        Assert.Equal("POLYGON((100.00 200.00, 120.50 200.00, 120.50 230.13, 100.00 230.13, 100.00 200.00))",
            Datafordeler.BoxWkt((100, 200, 120.504, 230.126)));
        Assert.Equal("Datafordeleren BBR_Bygning", Datafordeler.What("BBR_Bygning"));
    }

    // The page size and where the paging stands among the arguments are the caller's.
    [Fact]
    public async Task Pages_puts_the_paging_where_the_caller_says_and_follows_the_cursor()
    {
        var asked = new List<string>();
        Task<JsonElement> Graph(string service, string query, string what, CancellationToken ct)
        {
            asked.Add(query);
            var more = !query.Contains("after:");
            using var doc = JsonDocument.Parse(JsonSerializer.Serialize(new
            {
                BBR_Enhed = new { pageInfo = new { hasNextPage = more, endCursor = more ? "c1" : null }, nodes = new[] { new { id = asked.Count } } },
            }));
            return Task.FromResult(doc.RootElement.Clone());
        }
        var nodes = await Datafordeler.Pages(Graph, Sources.Bbr, "BBR_Enhed", paging => $"{paging}, where: {{ x }}", "id", "Datafordeleren BBR_Enhed", 100, default);
        Assert.Equal(2, nodes.Count);
        Assert.Equal(
        [
            "{ BBR_Enhed(first: 100, where: { x }) { pageInfo { hasNextPage endCursor } nodes { id } } }",
            "{ BBR_Enhed(first: 100, after: \"c1\", where: { x }) { pageInfo { hasNextPage endCursor } nodes { id } } }",
        ], asked);
    }

    [Fact]
    public async Task Pages_with_the_first_page_only_asks_once()
    {
        var network = new FakeServices(c => Graph("DAR_Husnummer", [new { id_lokalId = "h" }], next: "more"));
        var nodes = await Datafordeler.Pages(new Datafordeler("k", new ServiceHttp(network)).Send, Sources.Dar, "DAR_Husnummer",
            paging => $"where: {{ x }}, {paging}", "id_lokalId", "Datafordeleren DAR_Husnummer", 100, default, firstPageOnly: true);
        Assert.Single(nodes);
        Assert.Single(network.Sent);
    }
}
