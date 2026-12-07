using System.Net;
using Jega.Core.Resources;
using static Jega.Core.Texts;

namespace Jega.Core.Tests;

public class ServiceHttpTests
{
    // The network every fetcher shares: its tries must get their full time, not the 0 a static field read before it is set gives.
    [Fact]
    public void The_shared_network_gives_each_try_its_full_time() =>
        Assert.Equal(TimeSpan.FromSeconds(Sources.TryTimeoutSeconds), ServiceHttp.Shared.Timeout);

    private const string Url = "https://wfs.datafordeler.dk/test";
    private const string What = "Datafordeleren test";

    // Answers in turn, one per call, and keeps what each call sent; the body is read at once, as it is disposed after.
    private sealed class FakeNetwork(params Func<HttpResponseMessage>[] answers) : HttpMessageHandler
    {
        public readonly List<(HttpMethod Method, string Url, string? Body, string? Type, string Agent)> Sent = [];
        public Action? OnSend;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Sent.Add((request.Method, request.RequestUri!.ToString(),
                request.Content is { } c ? await c.ReadAsStringAsync(ct) : null,
                request.Content?.Headers.ContentType?.ToString(), request.Headers.UserAgent.ToString()));
            OnSend?.Invoke();
            return answers[Math.Min(Sent.Count, answers.Length) - 1]();
        }
    }

    private static Func<HttpResponseMessage> Answer(HttpStatusCode status, string body = "") =>
        () => new HttpResponseMessage(status) { Content = new StringContent(body) };

    private static Func<HttpResponseMessage> Fails(Exception e) => () => throw e;

    // The waits between the tries, kept instead of waited.
    private static (ServiceHttp Http, List<TimeSpan> Waits) Make(FakeNetwork network)
    {
        var waits = new List<TimeSpan>();
        return (new ServiceHttp(network, (wait, _) => { waits.Add(wait); return Task.CompletedTask; }), waits);
    }

    [Fact]
    public async Task AServerErrorIsTriedAgainAndThenWorks()
    {
        var network = new FakeNetwork(Answer(HttpStatusCode.InternalServerError), Answer(HttpStatusCode.OK, "ok"));
        var (http, waits) = Make(network);
        Assert.Equal("ok", System.Text.Encoding.UTF8.GetString(await http.Get(Url, What, default)));
        Assert.Equal(2, network.Sent.Count);
        Assert.Equal([TimeSpan.FromSeconds(1)], waits);
    }

    [Fact]
    public async Task AServerErrorEveryTimeFailsWithItsStatus()
    {
        var network = new FakeNetwork(Answer(HttpStatusCode.ServiceUnavailable));
        var (http, waits) = Make(network);
        var e = await Assert.ThrowsAsync<FetchException>(() => http.Get(Url, What, default));
        Assert.Equal(Fill(Strings.Fetch_Http, What, 503), e.Reason);
        Assert.Equal($"{e.Reason}. {FetchAdvice.Again}", e.Message);
        Assert.Equal((503, What, false), (e.Status, e.What, e.NoAnswer));
        Assert.Equal(Retry.Tries, network.Sent.Count);
        Assert.Equal([TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2)], waits);
    }

    [Fact]
    public async Task NoAnswerNamesTheServiceAndSaysSo()
    {
        var (http, _) = Make(new FakeNetwork(Fails(new HttpRequestException("no route"))));
        var e = await Assert.ThrowsAsync<FetchException>(() => http.Get(Url, What, default));
        Assert.Equal((null, What, true), (e.Status, e.What, e.NoAnswer));
    }

    // A reader's own FetchException (GeoTiff's) knows no service; read under Guard, it gets the one read.
    [Fact]
    public void GuardNamesTheServiceOnAReadersOwnFailure()
    {
        var e = Assert.Throws<FetchException>(() => FetchException.Guard<int>(What, () => throw new FetchException("short", 7)));
        Assert.Equal(("short", 7, What), (e.Message, e.Status, e.What));
        e = Assert.Throws<FetchException>(() => FetchException.Guard<int>(What, () => throw new FormatException("bad")));
        Assert.Equal(What, e.What);
    }

    [Fact]
    public async Task TooManyCallsWaitsAsRetryAfterAsks()
    {
        var network = new FakeNetwork(() =>
        {
            var busy = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
            busy.Headers.TryAddWithoutValidation("Retry-After", "3");
            return busy;
        }, Answer(HttpStatusCode.OK, "ok"));
        var (http, waits) = Make(network);
        await http.Get(Url, What, default);
        Assert.Equal([TimeSpan.FromSeconds(3)], waits);
    }

    [Theory]
    [InlineData(null, true, "again")]
    [InlineData(500, false, "again")]
    [InlineData(503, false, "again")]
    [InlineData(429, false, "again")]
    [InlineData(401, false, "key")]
    [InlineData(403, false, "key")]
    [InlineData(404, false, "changed")]
    [InlineData(400, false, "changed")]
    [InlineData(null, false, "changed")]
    public void EachFaultGetsItsAdvice(int? status, bool noAnswer, string advice)
    {
        var expected = advice switch { "again" => FetchAdvice.Again, "key" => FetchAdvice.Key, _ => FetchAdvice.Changed };
        Assert.Equal(expected, FetchAdvice.For(status, noAnswer));
    }

    [Fact]
    public void TheFourAdvicesDiffer() =>
        Assert.Equal(4, new[] { FetchAdvice.Again, FetchAdvice.Key, FetchAdvice.Changed, FetchAdvice.Jega }.Distinct().Count());

    [Theory]
    [InlineData(401)]
    [InlineData(403)]
    public async Task ARefusalSaysTheKeyAndIsNotTriedAgain(int status)
    {
        var network = new FakeNetwork(Answer((HttpStatusCode)status));
        var (http, waits) = Make(network);
        var e = await Assert.ThrowsAsync<FetchException>(() => http.Get(Url, What, default));
        Assert.Equal($"{Fill(Strings.Fetch_KeyRefused, What, status)}. {FetchAdvice.Key}", e.Message);
        Assert.Equal(status, e.Status);
        Assert.Single(network.Sent);
        Assert.Empty(waits);
    }

    [Fact]
    public async Task ARefusalSaysWhatTheCallerGives()
    {
        var (http, _) = Make(new FakeNetwork(Answer(HttpStatusCode.Unauthorized)));
        var e = await Assert.ThrowsAsync<FetchException>(() => http.Get(Url, What, default, Strings.Fetch_TokenRefused));
        Assert.Equal(Fill(Strings.Fetch_TokenRefused, What, 401), e.Message);
        Assert.Equal(401, e.Status);
    }

    [Fact]
    public async Task TheProxyRefusingSaysTheNetwork()
    {
        var (http, _) = Make(new FakeNetwork(Answer(HttpStatusCode.ProxyAuthenticationRequired)));
        var e = await Assert.ThrowsAsync<FetchException>(() => http.Get(Url, What, default));
        Assert.Equal(Fill(Strings.Fetch_ProxyRefused, What), e.Message);
        Assert.Null(e.Status);
    }

    [Fact]
    public async Task AnotherClientErrorGivesItsStatus()
    {
        var network = new FakeNetwork(Answer(HttpStatusCode.NotFound));
        var (http, _) = Make(network);
        var e = await Assert.ThrowsAsync<FetchException>(() => http.Get(Url, What, default));
        Assert.Equal(Fill(Strings.Fetch_Http, What, 404), e.Reason);
        Assert.Equal($"{e.Reason}. {FetchAdvice.Changed}", e.Message);
        Assert.Equal(404, e.Status);
        Assert.Single(network.Sent);
    }

    [Fact]
    public async Task NoAnswerAfterTheTriesIsNoAnswer()
    {
        var network = new FakeNetwork(Fails(new HttpRequestException("no route")));
        var (http, waits) = Make(network);
        var e = await Assert.ThrowsAsync<FetchException>(() => http.Get(Url, What, default));
        Assert.True(e.NoAnswer);
        Assert.Null(e.Status);
        Assert.Equal($"{Fill(Strings.Fetch_NoAnswer, What)}. {FetchAdvice.Again}", e.Message);
        Assert.DoesNotContain("no route", e.Message);
        Assert.Contains("no route", e.Detail);
        Assert.Equal(Retry.Tries, network.Sent.Count);
        Assert.Equal([TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2)], waits);
    }

    [Fact]
    public async Task ACancelNotTheUsersIsATimeoutAndTriedAgain()
    {
        var network = new FakeNetwork(Fails(new TaskCanceledException("timed out")), Answer(HttpStatusCode.OK, "ok"));
        var (http, _) = Make(network);
        await http.Get(Url, What, default);
        Assert.Equal(2, network.Sent.Count);
    }

    [Fact]
    public async Task TheUsersCancelIsNeverAFetchException()
    {
        var (http, _) = Make(new FakeNetwork(Answer(HttpStatusCode.OK)));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => http.Get(Url, What, new CancellationToken(true)));
    }

    [Fact]
    public async Task TheUsersCancelBetweenTheTriesIsNeverAFetchException()
    {
        using var cancel = new CancellationTokenSource();
        var network = new FakeNetwork(Answer(HttpStatusCode.InternalServerError)) { OnSend = cancel.Cancel };
        // The real wait: cancelled, it ends at once.
        var http = new ServiceHttp(network);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => http.Get(Url, What, cancel.Token));
        Assert.Single(network.Sent);
    }

    [Fact]
    public async Task APostSendsTheJsonEachTry()
    {
        const string json = """{"query":"{ x }"}""";
        var network = new FakeNetwork(Answer(HttpStatusCode.BadGateway), Answer(HttpStatusCode.OK, "ok"));
        var (http, _) = Make(network);
        await http.Post(Url, json, What, default);
        Assert.Equal(2, network.Sent.Count);
        Assert.All(network.Sent, s =>
        {
            Assert.Equal(HttpMethod.Post, s.Method);
            Assert.Equal(Url, s.Url);
            Assert.Equal(json, s.Body);
            Assert.Equal("application/json; charset=utf-8", s.Type);
        });
    }

    [Fact]
    public async Task EveryTrySaysItIsJegaOnce()
    {
        var network = new FakeNetwork(Answer(HttpStatusCode.InternalServerError), Answer(HttpStatusCode.OK));
        var (http, _) = Make(network);
        await http.Get(Url, What, default);
        Assert.All(network.Sent, s => Assert.Matches(@"^Jega(/\S+)?$", s.Agent));
    }

    // Never answers: each try waits until it is given up.
    private static FakeServices Silent() => new(async (_, ct) =>
    {
        await Task.Delay(-1, ct);
        throw new InvalidOperationException("never");
    });

    // The headers come, the body never does.
    private sealed class SilentBody : HttpContent
    {
        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) => Task.Delay(-1);

        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context, CancellationToken ct) => Task.Delay(-1, ct);

        protected override bool TryComputeLength(out long length)
        {
            length = 0;
            return false;
        }
    }

    private static readonly TimeSpan Short = TimeSpan.FromMilliseconds(50);

    [Fact]
    public async Task ATryThatTakesTooLongIsTriedAgainAndThenSaysTimeout()
    {
        var network = Silent();
        var http = new ServiceHttp(network, (_, _) => Task.CompletedTask, Short);
        var e = await Assert.ThrowsAsync<FetchException>(() => http.Get(Url, What, default));
        Assert.Equal($"{Fill(Strings.Fetch_Timeout, What, Short.TotalSeconds)}. {FetchAdvice.Again}", e.Message);
        Assert.True(e.NoAnswer);
        Assert.Null(e.Status);
        Assert.Equal(Retry.Tries, network.Sent.Count);
    }

    [Fact]
    public async Task ABodyThatNeverComesIsATimeoutToo()
    {
        var network = new FakeNetwork(() => new HttpResponseMessage(HttpStatusCode.OK) { Content = new SilentBody() });
        var http = new ServiceHttp(network, (_, _) => Task.CompletedTask, Short);
        var e = await Assert.ThrowsAsync<FetchException>(() => http.Get(Url, What, default));
        Assert.Equal(Fill(Strings.Fetch_Timeout, What, Short.TotalSeconds), e.Reason);
        Assert.Equal(Retry.Tries, network.Sent.Count);
    }

    // The headers come, then the connection drops while the body is on its way.
    private sealed class BrokenBody(Exception e) : HttpContent
    {
        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) => Task.FromException(e);

        protected override bool TryComputeLength(out long length)
        {
            length = 0;
            return false;
        }
    }

    // The service's (no answer), tried again like a call that never got its headers, never a fault in Jega.
    [Theory]
    [InlineData(typeof(IOException))]
    [InlineData(typeof(HttpIOException))]
    public async Task ABodyCutOffIsNoAnswerAndTriedAgain(Type kind)
    {
        var cut = kind == typeof(IOException) ? new IOException("connection reset") : new HttpIOException(HttpRequestError.ResponseEnded, "connection reset");
        var network = new FakeNetwork(() => new HttpResponseMessage(HttpStatusCode.OK) { Content = new BrokenBody(cut) });
        var (http, _) = Make(network);
        var e = await Assert.ThrowsAsync<FetchException>(() => http.Get(Url, What, default));
        Assert.Equal((null, What, true), (e.Status, e.What, e.NoAnswer));
        Assert.Equal(Retry.Tries, network.Sent.Count);
    }

    [Fact]
    public async Task TheUsersCancelWhileTheBodyComesIsNeverAFetchException()
    {
        using var cancel = new CancellationTokenSource(Short);
        var network = new FakeNetwork(() => new HttpResponseMessage(HttpStatusCode.OK) { Content = new SilentBody() });
        var http = new ServiceHttp(network, (_, _) => Task.CompletedTask, TimeSpan.FromSeconds(30));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => http.Get(Url, What, cancel.Token));
        Assert.Single(network.Sent);
    }

    [Fact]
    public async Task TheUsersCancelDuringATryIsNeverATimeout()
    {
        using var cancel = new CancellationTokenSource(Short);
        var network = Silent();
        var http = new ServiceHttp(network, (_, _) => Task.CompletedTask, TimeSpan.FromSeconds(30));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => http.Get(Url, What, cancel.Token));
        Assert.Single(network.Sent);
    }

    [Fact]
    public async Task ACallIsLoggedOnceAfterItsTriesWithoutTheKeyOrToken()
    {
        var network = new FakeNetwork(Answer(HttpStatusCode.InternalServerError), Answer(HttpStatusCode.OK, "ok"));
        var log = new List<string>();
        var http = new ServiceHttp(network, (_, _) => Task.CompletedTask);
        using (Log.Capture(log.Add))
        {
            await http.Get($"{Url}?service=WFS&apiKey=secret-key&token=secret-token", What, default);
        }
        var line = Assert.Single(log);
        Assert.Matches(@"^time=\S+Z level=info msg=http method=GET url=""https://wfs\.datafordeler\.dk/test\?service=WFS&apiKey=\*\*\*&token=\*\*\*"" status=200 ms=\d+ tries=2$", line);
        Assert.DoesNotContain("secret", line);
    }

    [Fact]
    public async Task TheAddressFieldsTextIsBlankedWhole_SpacesAndCommasIncluded()
    {
        var log = new List<string>();
        var http = new ServiceHttp(new FakeNetwork(Answer(HttpStatusCode.OK, "ok")), (_, _) => Task.CompletedTask);
        using (Log.Capture(log.Add))
        {
            await http.Get($"{Url}?tekst={Uri.EscapeDataString("Testvej 12, 9999 Testby")}&maksimum=8&token=secret-token", What, default);
        }
        var line = Assert.Single(log);
        Assert.DoesNotContain("Testvej", line);
        Assert.DoesNotContain("9999", line);
        Assert.Contains(@"url=""https://wfs.datafordeler.dk/test?tekst=***&maksimum=8&token=***""", line);
    }

    [Fact]
    public async Task ACallThatFailsIsLoggedWithWhy()
    {
        var log = new List<string>();
        var http = new ServiceHttp(new FakeNetwork(Fails(new HttpRequestException("no route"))), (_, _) => Task.CompletedTask);
        using (Log.Capture(log.Add))
        {
            await Assert.ThrowsAsync<FetchException>(() => http.Post(Url, "{}", What, default));
        }
        Assert.Matches(@"^time=\S+Z level=warn msg=http method=POST url=https://wfs\.datafordeler\.dk/test error=""HttpRequestException: no route"" ms=\d+ tries=3$", Assert.Single(log));
    }

    [Fact]
    public async Task ACallAnsweredWithAnErrorIsLoggedAsAWarning()
    {
        var log = new List<string>();
        var http = new ServiceHttp(new FakeNetwork(Answer(HttpStatusCode.NotFound)), (_, _) => Task.CompletedTask);
        using (Log.Capture(log.Add))
        {
            await Assert.ThrowsAsync<FetchException>(() => http.Get(Url, What, default));
        }
        Assert.Matches(@"^time=\S+Z level=warn msg=http method=GET url=https://wfs\.datafordeler\.dk/test status=404 ms=\d+ tries=1$", Assert.Single(log));
    }
}
