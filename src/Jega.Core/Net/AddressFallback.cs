using System.Globalization;

namespace Jega.Core;

/// <summary>Adressevælger, until it refuses its token, is gone, fails on the server or doesn't answer; then DAR on
/// Datafordeleren's GraphQL for the rest of one SiteFetcher, so a keystroke doesn't cost a failed call first.</summary>
public sealed class AddressFallback
{
    /// <summary>Why Adressevælger was left: its HTTP status, or "timeout"; null while it is used.</summary>
    public string? Reason => _reason;

    private string? _reason;

    /// <summary>$primary (Adressevælger), or $fallback once it is left; the failure that leaves it runs $fallback at
    /// once, so the user gets an answer, not the error.</summary>
    public async Task<T> Run<T>(Func<Task<T>> primary, Func<Task<T>> fallback)
    {
        if (Reason is null)
        {
            try
            {
                return await primary();
            }
            catch (FetchException e) when (Leaves(e) is { } why)
            {
                Leave(why, e);
            }
        }
        return await fallback();
    }

    /// <summary>Takes note of $e from a call whose answer isn't needed (the warm-up), so the next search goes straight
    /// to the fallback if it left Adressevælger. True if it did (now or before).</summary>
    public bool Note(FetchException e)
    {
        if (Leaves(e) is { } why)
        {
            Leave(why, e);
        }
        return Reason is not null;
    }

    // Adressevælger's failure is swallowed here, so it is said here, once: keystrokes side by side may all fail on it.
    private void Leave(string why, FetchException e)
    {
        if (Interlocked.CompareExchange(ref _reason, why, null) is null)
        {
            Log.Warn("address fallback", Log.Fields(e, why));
        }
    }

    // Adressevælger answers 400 to a token it doesn't know, and 504 at once to some texts; no answer means after the
    // retries, never a cancel. Anything else (an unreadable answer, a 429) stays Adressevælger's error.
    private static string? Leaves(FetchException e)
    {
        if (e.Status is 400 or 401 or 403 or 404 or (>= 500 and < 600))
        {
            return e.Status.Value.ToString(CultureInfo.InvariantCulture);
        }
        return e.NoAnswer ? "timeout" : null;
    }
}
