using System.Diagnostics;

namespace Jega.Core;

// Each call once, as it ended after its tries: method, URL, status or error, time, tries. The key, the token and the
// address field's text are in the URL; Log blanks them, as the log is the user's to send in a report.
internal sealed class LogHandler(HttpMessageHandler inner) : DelegatingHandler(inner)
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var clock = Stopwatch.StartNew();
        try
        {
            var answer = await base.SendAsync(request, ct);
            var fields = Fields(request, ("status", (int)answer.StatusCode), clock);
            if (answer.IsSuccessStatusCode)
            {
                Log.Info("http", fields);
            }
            else
            {
                Log.Warn("http", fields);
            }
            return answer;
        }
        catch (Exception e) when (e is OperationCanceledException && ct.IsCancellationRequested)
        {
            Log.Info("http", Fields(request, ("cancelled", true), clock));
            throw;
        }
        catch (Exception e)
        {
            Log.Warn("http", Fields(request, ("error", $"{e.GetType().Name}: {e.Message}"), clock));
            throw;
        }
    }

    private static (string, object?)[] Fields(HttpRequestMessage request, (string, object?) outcome, Stopwatch clock) =>
    [
        // AbsoluteUri keeps the escaping: ToString() decodes "a b, 1" to spaces, and the blanking stops at a space.
        ("method", request.Method.Method), ("url", request.RequestUri?.AbsoluteUri), outcome, ("ms", clock.ElapsedMilliseconds),
        ("tries", request.Options.TryGetValue(RetryHandler.Tries, out var tries) ? tries : null),
    ];
}
