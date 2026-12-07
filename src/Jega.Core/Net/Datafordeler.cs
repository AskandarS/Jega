using System.Globalization;
using System.Text.Json;
using Jega.Core.Resources;
using static Jega.Core.FetchException;

namespace Jega.Core;

// Datafordeleren's GraphQL: the same key as the WFS and WCS, as a query parameter; one register and version per
// call (a query can't follow a relation into another register: HTTP 400), every query names the time it asks for
// (now). (Not Datafordeleren's REST, open without a key: it is being retired.)
internal sealed class Datafordeler(string key, ServiceHttp http)
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    // Send, but no key is a FetchException before anything is sent.
    public Task<JsonElement> Query(string service, string query, string what, CancellationToken ct = default) =>
        key.Length == 0 ? throw new FetchException(Strings.Fetch_NoKey) : Send(service, query, what, ct);

    // One GraphQL query to $service: the "data" of the answer, cloned so the document's pooled buffers go back at once
    // (Grunden asks 20-40 of these per address); errors in the answer are a FetchException.
    public async Task<JsonElement> Send(string service, string query, string what, CancellationToken ct)
    {
        var body = await http.Post($"{Sources.GraphUrl}{service}?apiKey={Uri.EscapeDataString(key)}", JsonSerializer.Serialize(new { query }), what, ct);
        return Guard(what, () =>
        {
            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;
            if (root.TryGetProperty("errors", out var errors) && errors.ValueKind == JsonValueKind.Array && errors.GetArrayLength() > 0)
            {
                throw Unreadable(what, errors[0].GetProperty("message").GetString() ?? "GraphQL error");
            }
            return root.GetProperty("data").Clone();
        });
    }

    // The time a query asks for: now, as both the time in force and the time registered. One per lookup, so all its
    // pages and parts see the register at the same moment.
    public static string Now()
    {
        var now = DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", Inv);
        return $"virkningstid: \"{now}\", registreringstid: \"{now}\"";
    }

    // A call's name in its message and the log: the service, then the entity.
    public static string What(string entity) => $"Datafordeleren {entity}";

    // A box (UTM32, m) as a WKT polygon for a "within" filter.
    public static string BoxWkt((double X1, double Y1, double X2, double Y2) box) =>
        string.Create(Inv, $"POLYGON(({box.X1:F2} {box.Y1:F2}, {box.X2:F2} {box.Y1:F2}, {box.X2:F2} {box.Y2:F2}, {box.X1:F2} {box.Y2:F2}, {box.X1:F2} {box.Y1:F2}))");

    // Pages on DAR with this key: $arguments, then first and after; $only: just the first that many, one page (the
    // address field's fallback).
    public Task<List<JsonElement>> DarPages(string connection, string arguments, string fields, string what, CancellationToken ct,
        int? only = null) => Pages(Send, Sources.Dar, connection, paging => $"{arguments}, {paging}", fields, what, only ?? Sources.PageSize, ct,
        firstPageOnly: only is not null);

    // All nodes of $connection on $service, $pageSize a page (first/after with the answer's pageInfo); $arguments puts
    // the paging ("first: 1000, after: …") among the rest. An answer without the connection, a page that says there is
    // more but gives no cursor, or a cursor that doesn't move are all FetchExceptions, never nodes quietly missing.
    public static async Task<List<JsonElement>> Pages(GraphQuery graph, string service, string connection, Func<string, string> arguments,
        string fields, string what, int pageSize, CancellationToken ct, bool firstPageOnly = false)
    {
        var nodes = new List<JsonElement>();
        string? after = null;
        do
        {
            var page = after is null ? "" : $", after: {JsonSerializer.Serialize(after)}";
            var paging = $"first: {pageSize}{page}";
            var query = $"{{ {connection}({arguments(paging)}) {{ pageInfo {{ hasNextPage endCursor }} nodes {{ {fields} }} }} }}";
            var data = await graph(service, query, what, ct);
            var (pageNodes, next) = Guard(what, () =>
            {
                var c = data.GetProperty(connection);
                var info = c.GetProperty("pageInfo");
                var cursor = info.GetProperty("hasNextPage").GetBoolean()
                    ? info.GetProperty("endCursor").GetString() ?? throw Unreadable(what, "hasNextPage without endCursor")
                    : null;
                return (c.GetProperty("nodes").EnumerateArray().ToList(), cursor);
            });
            if (next is not null && next == after)
            {
                throw Unreadable(what, "the paging doesn't advance");
            }
            nodes.AddRange(pageNodes);
            after = firstPageOnly ? null : next;
        } while (after is not null);
        return nodes;
    }

    // $ids asked Sources.InListMax at a time, one after the other: $ask gets each part as GraphQL's list, quoted
    // (["a","b"]) or, for numbers, not ([1, 2]).
    public static async Task<List<T>> In<T>(IEnumerable<string> ids, Func<string, Task<List<T>>> ask, bool quoted = true)
    {
        var all = new List<T>();
        foreach (var part in ids.Chunk(Sources.InListMax))
        {
            all.AddRange(await ask(quoted ? JsonSerializer.Serialize(part) : $"[{string.Join(", ", part)}]"));
        }
        return all;
    }
}
