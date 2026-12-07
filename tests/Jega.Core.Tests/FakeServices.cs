using System.Collections.Concurrent;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Jega.Core.Tests;

// The services as a test answers them: every call is kept, and $answer gives the reply (null = 404), waiting on the
// call's token if it likes, as the network does. The body is read at once, as it is disposed after; Fetch calls from
// several threads.
internal sealed class FakeServices(Func<FakeServices.Call, CancellationToken, Task<HttpResponseMessage?>> answer) : HttpMessageHandler
{
    // Answered at once.
    public FakeServices(Func<Call, HttpResponseMessage?> answer) : this((c, _) => Task.FromResult(answer(c)))
    {
    }

    public sealed record Call(HttpMethod Method, Uri Url, string? Body)
    {
        // GraphQL's query from a POST's JSON body ({"query": "..."}).
        public string? Query => Body is null ? null : JsonDocument.Parse(Body).RootElement.GetProperty("query").GetString();

        // The connection a GraphQL query asks for: "DAR_Husnummer".
        public string? Connection => Query is { } q && Regex.Match(q, @"^\{\s*(\w+)\(") is { Success: true } m ? m.Groups[1].Value : null;

        public string? Param(string name) => System.Web.HttpUtility.ParseQueryString(Url.Query)[name];
    }

    private readonly ConcurrentQueue<Call> _sent = new();

    public IReadOnlyList<Call> Sent => [.. _sent];

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var call = new Call(request.Method, request.RequestUri!, request.Content is { } c ? await c.ReadAsStringAsync(ct) : null);
        _sent.Enqueue(call);
        return await answer(call, ct) ?? new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent("") };
    }

    public static HttpResponseMessage Ok(string body) => new(HttpStatusCode.OK) { Content = new StringContent(body) };

    public static HttpResponseMessage Ok(byte[] body) => new(HttpStatusCode.OK) { Content = new ByteArrayContent(body) };

    // A GraphQL answer: {"data": {$connection: {"pageInfo": …, "nodes": $nodes}}}.
    public static HttpResponseMessage Graph(string connection, IEnumerable<object> nodes, string? next = null) =>
        Ok(JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["data"] = new Dictionary<string, object>
            {
                [connection] = new { pageInfo = new { hasNextPage = next is not null, endCursor = next }, nodes },
            },
        }));

    // A query as compared: the time asked for (now, so never the same twice) as NOW, every run of whitespace one space.
    public static string Normal(string query) =>
        Regex.Replace(Regex.Replace(query, @"\d{4}-\d\d-\d\dT\d\d:\d\d:\d\dZ", "NOW"), @"\s+", " ").Trim();

    public static IReadOnlyList<string> Times(string query) =>
        [.. Regex.Matches(query, @"\d{4}-\d\d-\d\dT\d\d:\d\d:\d\dZ").Select(m => m.Value)];

    // $why is Fetch_Unreadable for $what; the underlying message (.NET's own, in the machine's language) only in the log.
    public static void AssertUnreadable(string what, string? why) =>
        Assert.Equal(Texts.Fill(Resources.Strings.Fetch_Unreadable, what), why);

    // A fetcher whose calls all go here, the waits between the tries skipped.
    public SiteFetcher Fetcher(string key) => new(key, "", new ServiceHttp(this, (_, _) => Task.CompletedTask));
}
