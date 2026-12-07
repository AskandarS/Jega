using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Jega.Core;

/// <summary>
/// The address field's search for a lot without an address ("225 Skagen Bygrunde"). Ejerlav are matched here, as
/// Matriklen's GraphQL has no "starts with" on the name; the WFS's Jordstykke is then found by the code, not the name.
/// </summary>
public static class CadastreSearch
{
    /// <summary>Code is the ejerlavskode, the field the WFS's Jordstykke has.</summary>
    public sealed record Ejerlav(long Code, string Name);

    /// <summary>Number is lower-cased ("12a"); Ejerlav as typed.</summary>
    public sealed record Query(string Number, string Ejerlav);

    /// <summary>"matr:2004851:225": tells a lot's suggestion from an address's.</summary>
    public const string IdPrefix = "matr:";

    // A street that starts with a number ("6. Julivej") reads as a lot too: SearchAddress asks for addresses as well.
    // One letter after a space ("12 a") is part of the number.
    private static readonly Regex Pattern = new(@"^\s*(?:matr(?:ikel)?\.?\s*(?:nr\.?|nummer)?\.?\s*)?(\d+)(?:([a-zæøå]{1,3})|\s([a-zæøå])(?=[\s,]))?(?![\p{L}\d])[\s,.]+(.*\p{L}.*?)[\s,.]*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static Query? Parse(string text) =>
        Pattern.Match(text) is { Success: true } m
            ? new((m.Groups[1].Value + m.Groups[2].Value + m.Groups[3].Value).ToLowerInvariant(), m.Groups[4].Value.Trim())
            : null;

    /// <summary>A lot's text (see Text): Grunden then takes the parcel under the point when there is no house number.</summary>
    public static bool IsLot(string text) => text.StartsWith("matr. ", StringComparison.Ordinal);

    // Matriklen and the one typing spell the same ejerlav differently ("Århus"/"Aarhus", "Gl."/"Gammel", "Sdr."/"Søndre").
    // Both sides become the full word; a lone letter only with its period, so "225 S" while typing still finds Skagen.
    private static readonly Dictionary<string, string> Short = new(StringComparer.Ordinal)
    {
        ["gl"] = "gammel", ["ll"] = "lille", ["nr"] = "nørre", ["n."] = "nørre", ["ndr"] = "nordre",
        ["sdr"] = "sønder", ["s."] = "sønder", ["søndre"] = "sønder", ["vr"] = "vester", ["v."] = "vester",
        ["vestre"] = "vester", ["ø."] = "øster", ["østre"] = "øster",
    };

    private static readonly Regex Word = new(@"[^\s.,\-]+\.?", RegexOptions.CultureInvariant);

    /// <summary>Lower case, "å" as "aa", short forms as the full word: what Match compares.</summary>
    public static string Key(string name) =>
        string.Join(' ', Word.Matches(name.ToLowerInvariant().Replace("å", "aa", StringComparison.Ordinal))
            .Select(m => Short.TryGetValue(m.Value, out var full) || Short.TryGetValue(m.Value.TrimEnd('.'), out full) ? full : m.Value.TrimEnd('.')));

    /// <summary>Exact, then starts with, then every word in it; shorter names first within each.</summary>
    public static List<Ejerlav> Match(IReadOnlyList<Ejerlav> all, string typed, int max = 8)
    {
        var key = Key(typed);
        var words = key.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0)
        {
            return [];
        }
        var ranked = all.Select(e => (Ejerlav: e, Rank: Rank(Key(e.Name), key, words))).Where(x => x.Rank < 3);
        return ranked.OrderBy(x => x.Rank).ThenBy(x => x.Ejerlav.Name.Length).ThenBy(x => x.Ejerlav.Name, StringComparer.Ordinal)
            .Take(max).Select(x => x.Ejerlav).ToList();
    }

    // 0 exact, 1 starts with, 2 every word in it, 3 none.
    private static int Rank(string name, string key, string[] words)
    {
        if (name == key)
        {
            return 0;
        }
        if (name.StartsWith(key, StringComparison.Ordinal))
        {
            return 1;
        }
        return words.All(w => name.Contains(w, StringComparison.Ordinal)) ? 2 : 3;
    }

    /// <summary>
    /// The ejerlavskode follows a name another ejerlav has too. Not checked here: Matriklen says whether the lot exists
    /// (AddressPoint).
    /// </summary>
    public static List<AddressSearch.Suggestion> Suggestions(IReadOnlyList<Ejerlav> all, Query query, int max = 8)
    {
        var shared = all.GroupBy(e => Key(e.Name)).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet();
        return [.. Match(all, query.Ejerlav, max).Select(e => new AddressSearch.Suggestion(Text(query.Number, e, shared.Contains(Key(e.Name))), Id(query.Number, e.Code)))];
    }

    /// <summary>Kept by the project in place of an address.</summary>
    public static string Text(string number, Ejerlav ejerlav, bool withCode = false) =>
        withCode ? string.Create(CultureInfo.InvariantCulture, $"matr. {number}, {ejerlav.Name} ({ejerlav.Code})") : $"matr. {number}, {ejerlav.Name}";

    public static string Id(string number, long code) => string.Create(CultureInfo.InvariantCulture, $"{IdPrefix}{code}:{number}");

    /// <summary>Null for an address's id.</summary>
    public static (long Code, string Number)? FromId(string id) =>
        id.StartsWith(IdPrefix, StringComparison.Ordinal) && id[IdPrefix.Length..].Split(':', 2) is [var code, var number]
            && long.TryParse(code, NumberStyles.None, CultureInfo.InvariantCulture, out var c) && number.Length > 0 ? (c, number) : null;

    /// <summary>MAT_Ejerlav nodes; ejerlavskode may come as a number or a string, a node without a whole one is left out.</summary>
    public static List<Ejerlav> FromNodes(IEnumerable<JsonElement> nodes) =>
        [.. nodes.Select(n => (Code: long.TryParse(PropertyRows.Str(n, "ejerlavskode"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var c) ? c : (long?)null,
                Name: n.TryGetProperty("ejerlavsnavn", out var s) && s.ValueKind == JsonValueKind.String ? s.GetString() : null))
            .Where(n => n.Code is not null && n.Name is { Length: > 0 })
            .Select(n => new Ejerlav(n.Code!.Value, n.Name!.Trim()))
            .GroupBy(e => e.Code).Select(g => g.First())];
}
