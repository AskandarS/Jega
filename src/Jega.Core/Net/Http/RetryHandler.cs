namespace Jega.Core;

// A server error, no answer, a timeout and 429 are tried again before it fails (Retry): Datafordeleren's WFS answers HTTP 500 now
// and then and the same call works a moment later. The last answer, or the last error, goes to the caller; the user's
// ct is never tried again.
internal sealed class RetryHandler(HttpMessageHandler inner, Func<TimeSpan, CancellationToken, Task>? delay = null) : DelegatingHandler(inner)
{
    private readonly Func<TimeSpan, CancellationToken, Task> _delay = delay ?? Task.Delay;

    // The tries the call took, on the caller's request, for LogHandler.
    public static readonly HttpRequestOptionsKey<int> Tries = new("jega.tries");

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        for (var attempt = 1; ; attempt++)
        {
            request.Options.Set(Tries, attempt);
            HttpResponseMessage answer;
            try
            {
                answer = await base.SendAsync(attempt == 1 ? request : Copy(request), ct);
            }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException or TimeoutException && !ct.IsCancellationRequested)
            {
                if (Retry.Wait(attempt, null) is not { } afterNone)
                {
                    throw;
                }
                await _delay(afterNone, ct);
                continue;
            }
            if (answer.IsSuccessStatusCode || Retry.Wait(attempt, (int)answer.StatusCode, RetryAfter(answer)) is not { } wait)
            {
                return answer;
            }
            answer.Dispose();
            await _delay(wait, ct);
        }
    }

    // How long a 429 asked to wait (Retry-After, as seconds or a date), if it said.
    private static TimeSpan? RetryAfter(HttpResponseMessage answer) =>
        answer.Headers.RetryAfter is { } after ? after.Delta ?? after.Date - DateTimeOffset.UtcNow : null;

    // A request message is meant to be sent once. The content is shared, not disposed: the next try sends it again.
    private static HttpRequestMessage Copy(HttpRequestMessage request)
    {
        var copy = new HttpRequestMessage(request.Method, request.RequestUri) { Content = request.Content, Version = request.Version };
        foreach (var (name, values) in request.Headers)
        {
            copy.Headers.TryAddWithoutValidation(name, values);
        }
        return copy;
    }
}
