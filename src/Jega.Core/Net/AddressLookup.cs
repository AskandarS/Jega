using System.Text.Json;
using Jega.Core.Resources;
using static Jega.Core.FetchException;
using static Jega.Core.Texts;

namespace Jega.Core;

// Adressevælger with its token: the address field's search and a chosen address's point. Until it refuses its token,
// is gone, fails on the server or doesn't answer; then Danmarks Adresseregister on Datafordeleren's GraphQL, with the
// key, for the rest of this lookup's life (AddressFallback).
internal sealed class AddressLookup(ServiceHttp http, string token, DarAddresses register)
{
    private readonly AddressFallback _fallback = new();

    // AddressFallback.Reason in words, with the HTTP status first: "400, unknown token"; no answer has none. Null while
    // Adressevælger answers.
    public string? FallbackWhy => _fallback.Reason is { } why ? Why(why) : null;

    // Said once the address field has left Adressevælger; null while it answers.
    public string? FallbackNote => FallbackWhy is { } why ? Fill(Strings.Fetch_AddressFallback, why) : null;

    internal static string Why(string reason) => reason switch
    {
        "400" => $"{reason}, {Strings.Fetch_FallbackWhyUnknownToken}",
        "401" or "403" => $"{reason}, {Strings.Fetch_FallbackWhyRefused}",
        "404" => $"{reason}, {Strings.Fetch_FallbackWhyGone}",
        ['5', _, _] => $"{reason}, {Strings.Fetch_FallbackWhyServerError}",
        _ => Strings.Fetch_FallbackWhyNoAnswer,
    };

    // The suggestions for the text (AddressSearch); in the fallback, the register's (SearchRegister).
    public Task<List<AddressSearch.Suggestion>> Search(string text, CancellationToken ct) => _fallback.Run(
        () => AddressSearch.Search(text, async q =>
        {
            var answer = await GetJson($"{Sources.AddressPickerUrl}{Sources.AddressSearchPath}?tekst={Esc(q)}&maksimum={Sources.AddressSearchMax}&token={Esc(token)}", Strings.Fetch_AddressSearch, ct);
            return Guard(Strings.Fetch_AddressSearch, () => AddressSearch.Hits(answer));
        }),
        () => SearchRegister(text, ct));

    // The fallback's search on its own: the register's current house numbers for the text (AddressSearch.SearchRegister).
    public Task<List<AddressSearch.Suggestion>> SearchRegister(string text, CancellationToken ct) =>
        AddressSearch.SearchRegister(text, prefix => register.Search(prefix, ct));

    // One tiny search, its answer thrown away, so the first real search doesn't pay for loading the HTTP code.
    public async Task WarmUp()
    {
        try
        {
            await GetJson($"{Sources.AddressPickerUrl}{Sources.AddressSearchPath}?tekst=a&maksimum=1&token={Esc(token)}", Strings.Fetch_AddressSearch, default);
        }
        catch (FetchException e)
        {
            // A refused token, a server error or no answer here sends the first search straight to the fallback (said
            // there); anything else (an unreadable answer, a 429) stays Adressevælger's, only the log tells of it.
            if (!_fallback.Note(e))
            {
                Log.Info("address warm-up failed", Log.Fields(e));
            }
        }
    }

    // The address's official text and its point; in the fallback, from the register (RegisterPoint).
    public Task<(string Text, double X, double Y)> Point(string id, CancellationToken ct) => _fallback.Run(async () =>
    {
        var json = await GetJson($"{Sources.AddressPickerUrl}{Sources.AddressPointPath}{Esc(id)}?token={Esc(token)}", Strings.Fetch_AddressLookup, ct);
        return Guard(Strings.Fetch_AddressLookup, () =>
        {
            var h = json.GetProperty("husnummer");
            var c = h.GetProperty("adgangspunkt").GetProperty("koordinater");
            return (h.GetProperty("adgangsadressebetegnelse").GetString() ?? "", c.GetProperty("x").GetDouble(), c.GetProperty("y").GetDouble());
        });
    }, () => RegisterPoint(id, ct));

    // The fallback's lookup on its own: Adressevælger's ids are the register's.
    public Task<(string Text, double X, double Y)> RegisterPoint(string id, CancellationToken ct) => register.Point(id, ct);

    private async Task<JsonElement> GetJson(string url, string what, CancellationToken ct)
    {
        // Only Adressevælger answers {"status": "ok"}; it refuses its token, never the user's Datafordeler key.
        var body = await http.Get(url, what, ct, Strings.Fetch_TokenRefused);
        var json = Guard(what, () => JsonDocument.Parse(body).RootElement);
        if (json.ValueKind != JsonValueKind.Object || !json.TryGetProperty("status", out var status) || status.ToString() != "ok")
        {
            throw FetchException.Advised(Fill(Strings.Fetch_Status, what,
                json.ValueKind == JsonValueKind.Object && json.TryGetProperty("status", out var s) ? s.ToString() : Strings.Fetch_NoStatus), what: what);
        }
        return json;
    }

    private static string Esc(string s) => Uri.EscapeDataString(s);
}
