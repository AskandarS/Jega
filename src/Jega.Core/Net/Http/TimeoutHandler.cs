namespace Jega.Core;

// One try, given up after $timeout: a TimeoutException, which RetryHandler tries again. The timeout is the try's own,
// not all of them with the waits, and the body is read within it, so a body that stops coming is a timeout too.
internal sealed class TimeoutHandler(HttpMessageHandler inner, TimeSpan timeout) : DelegatingHandler(inner)
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        using var attempt = CancellationTokenSource.CreateLinkedTokenSource(ct);
        attempt.CancelAfter(timeout);
        HttpResponseMessage? answer = null;
        try
        {
            answer = await base.SendAsync(request, attempt.Token);
            // Buffers the body: net8 has no LoadIntoBufferAsync with a token.
            await answer.Content.ReadAsByteArrayAsync(attempt.Token);
            return answer;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested && attempt.IsCancellationRequested)
        {
            answer?.Dispose();
            throw new TimeoutException(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"no answer within {timeout.TotalSeconds} s"));
        }
        catch
        {
            answer?.Dispose();
            throw;
        }
    }
}
