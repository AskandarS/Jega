namespace Jega.Core;

/// <summary>
/// Whether a failed call to a service is tried again: a server error (Datafordeleren's WFS answers 500 now and then),
/// no answer and 429 are; an answer that won't change (401, 403, 404 …) isn't. A cancelled call is RetryHandler's.
/// </summary>
public static class Retry
{
    public const int Tries = 3;

    // The most a 429 may make the user wait between two tries.
    private static readonly TimeSpan MaxWait = TimeSpan.FromSeconds(5);

    /// <summary>
    /// How long to wait after try $attempt (1 = the first) failed with $status (null: no answer), or null to give up.
    /// 1 s, then 2 s; a 429 as its $retryAfter asked, at most 5 s.
    /// </summary>
    public static TimeSpan? Wait(int attempt, int? status, TimeSpan? retryAfter = null)
    {
        if (attempt >= Tries || status is { } s && s != 429 && s < 500)
        {
            return null;
        }
        var wait = TimeSpan.FromSeconds(attempt);
        return status == 429 && retryAfter is { } asked && asked > TimeSpan.Zero ? (asked < MaxWait ? asked : MaxWait) : wait;
    }
}
