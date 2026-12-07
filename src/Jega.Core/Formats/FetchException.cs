using Jega.Core.Resources;
using static Jega.Core.Texts;

namespace Jega.Core;

/// <summary>Fetching failed; the message says which service and why, for the user. $noAnswer: no answer even after the
/// retries, not cancelled; $what: the call as the message names it ("Datafordeleren BBR_Bygning").</summary>
public sealed class FetchException(string message, int? status = null, bool noAnswer = false, string? what = null) : Exception(message)
{
    public int? Status { get; } = status;

    public bool NoAnswer { get; } = noAnswer;

    public string? What { get; } = what;

    /// <summary>What went wrong underneath (.NET's own text, in the machine's language), for the log, never the user.</summary>
    public string? Detail { get; init; }

    /// <summary>The message without its advice, to stand in brackets on the sheet ("kunne ikke hentes (…)"), where the
    /// line gives its own advice; the message itself when it has none.</summary>
    public string Reason { get; init; } = message;

    // "{part}: {reason}. {advice}" for the windows, the advice by the fault (FetchAdvice.For); Reason alone for the sheet.
    internal static FetchException Advised(string reason, int? status = null, bool noAnswer = false, string? what = null, string? detail = null) =>
        new($"{reason}. {FetchAdvice.For(status, noAnswer)}", status, noAnswer, what) { Reason = reason, Detail = detail };

    // Reads a service's answer: anything that goes wrong reading it (an HTML page instead of JSON, a missing field, a
    // broken GML or GeoTIFF) is the service's. Only round the reading: Jega's own mapping of what was read stays
    // outside, so a fault there reaches the catcher as Jega's (SiteFactsFetch.JegaFault), not the service's.
    internal static T Guard<T>(string what, Func<T> read)
    {
        try
        {
            return read();
        }
        catch (FetchException e) when (e.What is null)
        {
            // A reader's own FetchException (GeoTiff's) doesn't know the service, so $what is added here for the
            // catcher's log.
            throw new FetchException(e.Message, e.Status, e.NoAnswer, what) { Detail = e.Detail, Reason = e.Reason };
        }
        catch (Exception e) when (e is not FetchException and not OperationCanceledException)
        {
            throw Unreadable(what, e);
        }
    }

    // An answer Jega can't read, naming the source; why only for the log, with the stack trace.
    internal static FetchException Unreadable(string what, Exception e) => Unreadable(what, e.ToString());

    internal static FetchException Unreadable(string what, string why) =>
        Advised(Fill(Strings.Fetch_Unreadable, what), what: what, detail: why);
}

/// <summary>The advice after a failure's reason, one of four: try again, check the key, the service may have changed,
/// or Jega's own fault.</summary>
public static class FetchAdvice
{
    public static string Again => Strings.Fetch_AdviceAgain;

    public static string Key => Strings.Fetch_AdviceKey;

    public static string Changed => Strings.Fetch_AdviceChanged;

    public static string Jega => Strings.Fetch_AdviceJega;

    /// <summary>A service's failure: no answer, a timeout or a busy service (5xx, 408, 429) passes; a refused key
    /// (401, 403) is the user's to check; any other status, or an answer Jega can't read, is the service's change.</summary>
    public static string For(int? status, bool noAnswer) =>
        noAnswer || status is >= 500 or 408 or 429 ? Again
        : status is 401 or 403 ? Key
        : Changed;
}
