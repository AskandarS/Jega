using System.Net;
using Jega.Core.Resources;
using static Jega.Core.Texts;

namespace Jega.Core;

// The calls to the services, as bytes: LogHandler → RetryHandler → TimeoutHandler → the network. Knows no service: the
// caller names it ($what) and says how it refuses a login ($refused). The user's $ct = OperationCanceledException, never a FetchException.
internal sealed class ServiceHttp
{
    // Before Shared: static fields are set in the order they are written, so Shared would get a timeout of 0.
    private static readonly TimeSpan TryTimeout = TimeSpan.FromSeconds(Sources.TryTimeoutSeconds);

    internal static ServiceHttp Shared { get; } = new(Network());

    // The services see who calls them, so they can tell Jega's calls from unknown ones.
    private static readonly string Agent = Build.Version.Length > 0 ? $"Jega/{Build.Version}" : "Jega";

    private readonly HttpMessageInvoker _http;
    private readonly TimeSpan _timeout;

    internal TimeSpan Timeout => _timeout;

    // $network: the real one, or a test's. $delay: the wait between two tries, Task.Delay but in a test. $timeout: each
    // try's.
    internal ServiceHttp(HttpMessageHandler network, Func<TimeSpan, CancellationToken, Task>? delay = null, TimeSpan? timeout = null)
    {
        _timeout = timeout ?? TryTimeout;
        _http = new HttpMessageInvoker(new LogHandler(new RetryHandler(new TimeoutHandler(network, _timeout), delay)));
    }

    // Behind an office's proxy that asks for a login, the Windows user's own, as the browser does.
    private static HttpMessageHandler Network() => new HttpClientHandler { DefaultProxyCredentials = CredentialCache.DefaultCredentials };

    public Task<byte[]> Get(string url, string what, CancellationToken ct, string? refused = null) =>
        Send(new HttpRequestMessage(HttpMethod.Get, url), what, refused, ct);

    // GraphQL.
    public Task<byte[]> Post(string url, string json, string what, CancellationToken ct, string? refused = null) =>
        Send(new HttpRequestMessage(HttpMethod.Post, url) { Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json") },
            what, refused, ct);

    private async Task<byte[]> Send(HttpRequestMessage request, string what, string? refused, CancellationToken ct)
    {
        HttpResponseMessage response;
        using (request)
        {
            request.Headers.UserAgent.TryParseAdd(Agent);
            try
            {
                response = await _http.SendAsync(request, ct);
            }
            catch (TimeoutException)
            {
                ct.ThrowIfCancellationRequested();
                throw FetchException.Advised(Fill(Strings.Fetch_Timeout, what, _timeout.TotalSeconds), noAnswer: true, what: what);
            }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
            {
                // .NET's text is in the machine's language and means little to the user: the log has it.
                throw FetchException.Advised(Fill(Strings.Fetch_NoAnswer, what), noAnswer: true, what: what, detail: e.ToString());
            }
        }
        using (response)
        {
            var status = (int)response.StatusCode;
            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                // Adressevælger refuses its token, never the user's Datafordeler key: its caller says so, and what to do.
                throw refused is not null ? new FetchException(Fill(refused, what, status), status, what: what)
                    : FetchException.Advised(Fill(Strings.Fetch_KeyRefused, what, status), status, what: what);
            }
            if (response.StatusCode is HttpStatusCode.ProxyAuthenticationRequired)
            {
                // The office's network, not Jega's key or the service: the message says whom to ask.
                throw new FetchException(Fill(Strings.Fetch_ProxyRefused, what), what: what);
            }
            if (!response.IsSuccessStatusCode)
            {
                throw FetchException.Advised(Fill(Strings.Fetch_Http, what, status), status, what: what);
            }
            // TimeoutHandler has buffered the body inside SendAsync, so a body cut off or stalled is no answer or a
            // timeout above, never a fault here; this only hands over the buffer.
            return await response.Content.ReadAsByteArrayAsync(ct);
        }
    }
}
