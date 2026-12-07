using System.Globalization;
using System.Text.Json;

namespace Jega.Core;

/// <summary>
/// Plandata.dk's open WFS (no key) at the address point. The call comes in
/// as a function, so it is tested on recorded answers; a field Plandata doesn't give is null, never guessed.
/// </summary>
public static class Plandata
{
    /// <summary>A theme on Plandata's WFS (Sources): Key names it in a failure and the log.</summary>
    public sealed record Layer(string Key, string TypeName, string Fields)
    {
        public string What => "Plandata " + Key;
    }

    /// <summary>The zone map.</summary>
    public static Layer Zone { get; } = Sources.PlanZone;

    /// <summary>The kommuneplanrammer.</summary>
    public static Layer Frames { get; } = Sources.PlanFrames;

    /// <summary>The lokalplaner in force.</summary>
    public static Layer LocalPlans { get; } = Sources.PlanLocal;

    /// <summary>The lokalplaner's delområder.</summary>
    public static Layer Subareas { get; } = Sources.PlanSubareas;

    /// <summary>The four, in order: the first that fails gives the part's reason.</summary>
    public static IReadOnlyList<Layer> Layers { get; } = Sources.PlanLayers;

    /// <summary>Lokalplan proposals.</summary>
    public static Layer Proposals { get; } = Sources.PlanProposals;

    /// <summary>The kommuneplan's guideline on areas at risk of flooding or erosion.</summary>
    public static Layer Flooding { get; } = Sources.PlanFlooding;

    /// <summary>The kommuneplan's guideline on valuable cultural environments.</summary>
    public static Layer Culture { get; } = Sources.PlanCulture;

    /// <summary>The extras' three layers, apart from the four so that one failing takes nothing from the plans.</summary>
    public static IReadOnlyList<Layer> ExtraLayers { get; } = Sources.PlanExtras;

    /// <summary>$x, $y: ETRS89/UTM32, m.</summary>
    public static string Url(Layer layer, double x, double y)
    {
        var point = string.Create(CultureInfo.InvariantCulture, $"INTERSECTS(geometri,POINT({x:0.00} {y:0.00}))");
        return Sources.PlandataUrl + "?service=WFS&version=2.0.0&request=GetFeature"
            + "&typeNames=" + Uri.EscapeDataString(layer.TypeName)
            + "&outputFormat=" + Uri.EscapeDataString("application/json")
            + "&srsName=" + Uri.EscapeDataString("EPSG:25832")
            + "&count=" + Sources.PlandataMaxFeatures.ToString(CultureInfo.InvariantCulture)
            + "&CQL_FILTER=" + Uri.EscapeDataString(point)
            + "&propertyName=" + Uri.EscapeDataString(layer.Fields);
    }

    /// <summary>The name a call to $url goes by in a failure ("Plandata zone"); "Plandata" for a URL that isn't one of Url's.</summary>
    public static string What(string url) =>
        Layers.Concat(ExtraLayers).FirstOrDefault(l => url.Contains("typeNames=" + Uri.EscapeDataString(l.TypeName) + "&", StringComparison.Ordinal))?.What
        ?? "Plandata";

    /// <summary>
    /// $x, $y: UTM32, m. $get retries itself (no answer, 429, 5xx), so nothing here does. One failing layer makes the
    /// part Failed, with the first such layer's reason.
    /// </summary>
    public static async Task<SitePart<SitePlanning>> Fetch(Func<string, CancellationToken, Task<byte[]>> get, double x, double y,
        CancellationToken ct)
    {
        var reads = await ReadAll(Layers, get, x, y, ct);
        return reads.Features is not { } f
            ? SitePart<SitePlanning>.Failed(reads.Why)
            : SitePart<SitePlanning>.Ok(Build(f[0], f[1], f[2], f[3]));
    }

    /// <summary>A part of their own: one of these failing never makes the plans Failed.</summary>
    public static async Task<SitePart<SitePlanExtras>> FetchExtras(Func<string, CancellationToken, Task<byte[]>> get, double x, double y,
        CancellationToken ct)
    {
        var reads = await ReadAll(ExtraLayers, get, x, y, ct);
        return reads.Features is not { } f
            ? SitePart<SitePlanExtras>.Failed(reads.Why)
            : SitePart<SitePlanExtras>.Ok(BuildExtras(f[0], f[1], f[2]));
    }

    /// <summary>For recorded answers.</summary>
    public static SitePlanExtras ParseExtras(string proposals, string flooding, string culture) => BuildExtras(
        Features(Proposals, System.Text.Encoding.UTF8.GetBytes(proposals)), Features(Flooding, System.Text.Encoding.UTF8.GetBytes(flooding)),
        Features(Culture, System.Text.Encoding.UTF8.GetBytes(culture)));

    // Why is null when the failed layer gave no message, so the sheet shows no empty brackets.
    private static async Task<(List<JsonElement>[]? Features, string? Why)> ReadAll(IReadOnlyList<Layer> layers,
        Func<string, CancellationToken, Task<byte[]>> get, double x, double y, CancellationToken ct)
    {
        async Task<List<JsonElement>> Read(Layer layer) => Features(layer, await get(Url(layer, x, y), ct));
        var reads = layers.Select(Read).ToArray();
        try
        {
            await Task.WhenAll(reads);
        }
        catch (FetchException)
        {
            // Not logged: each layer's own outcome is read below, in order, and thrown on.
        }
        ct.ThrowIfCancellationRequested();
        if (reads.FirstOrDefault(t => t.IsFaulted) is { } failed)
        {
            // A fault that isn't a FetchException goes on up as it is, to SiteFactsFetch's guard.
            if (failed.Exception!.InnerException is not FetchException e)
            {
                await failed;
                throw new InvalidOperationException("unreachable: a faulted task rethrows");
            }
            Log.PartMissing(e.What ?? "Plandata", e);
            return (null, e.Reason is { Length: > 0 } why ? why : null);
        }
        return ([.. reads.Select(t => t.Result)], null);
    }

    /// <summary>For recorded answers; throws a FetchException naming the layer for one that isn't a feature collection.</summary>
    public static SitePlanning Parse(string zone, string frames, string plans, string subareas) => Build(
        Features(Zone, System.Text.Encoding.UTF8.GetBytes(zone)), Features(Frames, System.Text.Encoding.UTF8.GetBytes(frames)),
        Features(LocalPlans, System.Text.Encoding.UTF8.GetBytes(plans)), Features(Subareas, System.Text.Encoding.UTF8.GetBytes(subareas)));

    // The features' properties, or a FetchException: anything but an object with a "features" list is unreadable.
    private static List<JsonElement> Features(Layer layer, byte[] body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.ValueKind != JsonValueKind.Object || !doc.RootElement.TryGetProperty("features", out var features)
                || features.ValueKind != JsonValueKind.Array)
            {
                throw FetchException.Unreadable(layer.What, "features");
            }
            return [.. features.EnumerateArray().Select(f =>
                f.ValueKind == JsonValueKind.Object && f.TryGetProperty("properties", out var p) && p.ValueKind == JsonValueKind.Object
                    ? p.Clone() : default)];
        }
        catch (JsonException e)
        {
            throw FetchException.Unreadable(layer.What, e);
        }
    }

    // A delområde whose lokplan_id no lokalplan here has goes under all of them, so none is lost. A frame
    // can be in two kommuneplaner at once: the newest datovedt per plannr. A maximum of 0 stays 0: read as "none", the
    // frame's larger figure would stand where a delområde allows nothing.
    private static SitePlanning Build(List<JsonElement> zone, List<JsonElement> frames, List<JsonElement> plans, List<JsonElement> subareas)
    {
        var subs = subareas.Select(p => (Plan: Number(p, "lokplan_id"), Sub: new SiteSubarea(Bare(Text(p, "delnr"), "delområde"), Text(p, "anvendelsegenerel"),
            Number(p, "bebygpct"), Number(p, "maxetager"), Number(p, "maxbygnhjd"), Code(p, "bebygpctaf"), Truthy(p, "kompleks"),
            ByUse(p) is { Count: > 0 } byUse ? byUse : null))).ToList();
        var ids = plans.Select(p => Number(p, "planid")).OfType<double>().ToHashSet();
        List<SiteSubarea> Under(JsonElement plan) =>
            [.. subs.Where(s => s.Plan is not { } id || !ids.Contains(id) || Number(plan, "planid") == id).Select(s => s.Sub)];
        var newest = frames.Select((p, i) => (p, i)).GroupBy(f => Text(f.p, "plannr") ?? $"#{f.i}")
            .Select(g => (First: g.Min(f => f.i), Newest: g.OrderByDescending(f => Date(f.p, "datovedt")).First().p))
            .OrderBy(f => f.First).Select(f => f.Newest);
        return new SitePlanning(
            zone.Count > 0 ? Text(zone[0], "zonestatus") : null,
            [.. newest.Select(p => new SitePlanFrame(Bare(Text(p, "plannr"), "kommuneplanramme"), Text(p, "plannavn"), Text(p, "anvendelsegenerel"),
                Number(p, "bebygpct"), Code(p, "bebygpctaf"),
                Number(p, "maxetager"), Number(p, "maxbygnhjd"), Text(p, "doklink"), Note(p, "notanvgen"), Note(p, "notbebygom")))],
            // ByUse is never null here: null marks a lokalplan stored before its own figures were fetched.
            [.. plans.Select(p => new SiteLocalPlan(Bare(Text(p, "plannr"), "lokalplan"), Text(p, "plannavn"), Text(p, "anvendelsegenerel"),
                Date(p, "datovedt"), Text(p, "doklink"), Under(p), Note(p, "bevarbest"), Number(p, "bebygpct"), Code(p, "bebygpctaf"),
                Truthy(p, "kompleks"), ByUse(p)))]);
    }

    // bygpct1-10 with their anvspec and bygpcth; a set without a percentage is none.
    private static List<SitePlotRatioByUse> ByUse(JsonElement p) =>
        [.. Enumerable.Range(1, Sources.PlanByUseSets)
            .Select(i => (Use: Code(p, $"anvspec{i}"), Ratio: Number(p, $"bygpct{i}"), Basis: Code(p, $"bygpcth{i}")))
            .Where(s => s.Ratio is not null)
            .Select(s => new SitePlotRatioByUse(s.Use, s.Ratio!.Value, s.Basis))];

    // A whole number that fits an int (bebygpctaf, anvspec); anything else is none. Not PropertyRows.Int, which cuts a
    // fraction off: a code with one is no code.
    internal static int? Code(JsonElement props, string name) =>
        Number(props, name) is { } v && v == Math.Floor(v) && Math.Abs(v) < int.MaxValue ? (int)v : null;

    // kompleks: true, also as text, as Number reads numbers given as text; anything else is no. Not PropertyRows.IsSet:
    // kompleks is a yes or no, where BBR's fields are asked whether they are filled in at all.
    internal static bool Truthy(JsonElement props, string name) => Field(props, name) switch
    {
        { ValueKind: JsonValueKind.True } => true,
        { ValueKind: JsonValueKind.String } v => string.Equals(v.GetString()!.Trim(), "true", StringComparison.OrdinalIgnoreCase),
        _ => false,
    };

    /// <summary>
    /// A specifik anvendelse (anvspecN) in words, Plandata's own Danish as BbrCodes has BBR's; other languages get
    /// "Butikker (code 4135)", a code not here "anvendelse 4135".
    /// </summary>
    public static string UseText(int code, CultureInfo? language = null)
    {
        var c = language ?? Language.Current;
        if (!Uses.TryGetValue(code, out var danish))
        {
            return SiteText.Fill(c, "Site_PlanUseCode", code);
        }
        return c.TwoLetterISOLanguageName == "da" ? danish : string.Create(CultureInfo.InvariantCulture, $"{danish} (code {code})");
    }

    // The code list pdk:theme_pdk_codelist_specifikanvendelse_v, the codes in use on the plans' bygpctN.
    private static readonly IReadOnlyDictionary<int, string> Uses = new Dictionary<int, string>
    {
        [1100] = "boligområde",
        [1110] = "åben-lav boligbebyggelse",
        [1120] = "tæt-lav boligbebyggelse",
        [1130] = "etageboligbebyggelse",
        [1150] = "almene boliger",
        [1160] = "fællesanlæg",
        [2120] = "landsbyområde",
        [3100] = "erhvervsområde",
        [3110] = "kontor- og serviceerhverv",
        [3115] = "industri",
        [3120] = "let industri og håndværk",
        [3130] = "tung industri",
        [3150] = "havneerhvervsområde",
        [3155] = "transport- og logistikvirksomheder",
        [4115] = "bymidte",
        [4120] = "bydelscenter",
        [4130] = "butikker til lokalområdets forsyning",
        [4135] = "butikker",
        [4170] = "lokalcenter",
        [4175] = "butikker med særligt pladskrævende varer",
        [4177] = "tankstation",
        [4180] = "publikumsorienterede serviceerhverv",
        [5110] = "større rekreativt område",
        [5115] = "nærrekreativt område",
        [5120] = "sports- og idrætsanlæg",
        [5130] = "ferie- og kongrescenter",
        [5131] = "campingplads og vandrerhjem",
        [6110] = "sommerhus- og fritidsboligbebyggelse",
        [7100] = "område til offentlige formål",
        [7110] = "uddannelsesinstitutioner",
        [7120] = "sundhedsinstitutioner",
        [7133] = "daginstitutioner",
        [7135] = "døgninstitutioner",
        [7140] = "kulturelle institutioner",
        [7150] = "offentlig administration",
        [7160] = "religiøse institutioner og gravpladser",
        [8100] = "tekniske anlæg",
        [8110] = "forsyningsanlæg",
        [8181] = "vejanlæg",
        [8182] = "parkeringsanlæg",
        [9110] = "jordbrugsområde",
    };

    /// <summary>"Delområde III" → "III", as the sheet writes its own word before it ("delområde Delområde III").</summary>
    public static string? Bare(string? number, string word) =>
        number is not null && number.Length > word.Length + 1 && number.StartsWith(word + " ", StringComparison.OrdinalIgnoreCase)
            ? number[(word.Length + 1)..].Trim() : number;

    // The proposals in the layer's order; a guideline per feature, its name bem (null without one: flooding's often is).
    // The same guideline is often several features at a point (one per kommuneplan version): each once.
    private static SitePlanExtras BuildExtras(List<JsonElement> proposals, List<JsonElement> flooding, List<JsonElement> culture) => new(
        [.. proposals.Select(p => new SitePlanProposal(Bare(Bare(Text(p, "plannr"), "lokalplanforslag"), "lokalplan"), Text(p, "plannavn"), Date(p, "datoforsl"), Text(p, "doklink")))],
        [.. flooding.Select(p => new SiteGuideline(SiteGuidelineKind.Flooding, Note(p, "bem")))
            .Concat(culture.Select(p => new SiteGuideline(SiteGuidelineKind.CulturalEnvironment, Note(p, "bem")))).Distinct()]);

    // A municipality's free text (a note, bevarbest, bem): its lines joined by spaces; a stray quote (an odd one out, at
    // the start or the end) left out, quotes that pair kept ('Se § 7 "Bevaring"' stays); none when nothing is left.
    // Some municipalities write HTML in it ("<br />", "&amp;"): the tags are line breaks, the entities their characters.
    private static string? Note(JsonElement props, string name)
    {
        if (Text(props, name) is not { } t)
        {
            return null;
        }
        t = System.Text.RegularExpressions.Regex.Replace(t, @"</?[a-zA-Z][^<>]*>", "\n");
        t = System.Net.WebUtility.HtmlDecode(t);
        var s = string.Join(" ", t.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        if (s.Count(ch => ch == '"') % 2 == 1)
        {
            s = s.StartsWith('"') ? s[1..] : s.EndsWith('"') ? s[..^1] : s;
        }
        return s.Trim() is { Length: > 0 } note ? note : null;
    }

    private static JsonElement? Field(JsonElement props, string name) =>
        props.ValueKind == JsonValueKind.Object && props.TryGetProperty(name, out var v) ? v : null;

    // A text: a string with something in it, trimmed; anything else is none. Not PropertyRows.Str, which keeps a value
    // as written: the municipalities type these, so they are mended (Clean).
    internal static string? Text(JsonElement props, string name) =>
        Field(props, name) is { ValueKind: JsonValueKind.String } v && Clean(v.GetString()!) is { Length: > 0 } s ? s : null;

    private static readonly System.Text.Encoding StrictUtf8 = new System.Text.UTF8Encoding(false, throwOnInvalidBytes: true);

    /// <summary>
    /// Some municipalities' texts are UTF-8 once read as Latin-1 ("BoligomrÃ¥de"): read again only when the bytes are
    /// valid UTF-8, so a text that is right is never touched.
    /// </summary>
    public static string Clean(string text)
    {
        var s = System.Text.RegularExpressions.Regex.Replace(text.Trim(), " {2,}", " ");
        if (s.Contains('Ã') && s.All(ch => ch <= 'ÿ'))
        {
            try
            {
                return StrictUtf8.GetString(System.Text.Encoding.Latin1.GetBytes(s));
            }
            catch (System.Text.DecoderFallbackException)
            {
                // Not logged: not UTF-8 after all, so the text is right as it is.
            }
        }
        return s;
    }

    // A number: a JSON number or a string that reads as one; anything else is none. Trimmed of any white space (NBSP
    // too), as Text is: the municipalities type these.
    internal static double? Number(JsonElement props, string name) => PropertyRows.Num(PropertyRows.Str(props, name)?.Trim());

    // datovedt: "20230208" (or the number 20230208) → the date; anything else is none.
    private static DateOnly? Date(JsonElement props, string name)
    {
        var raw = PropertyRows.Str(props, name);
        // Plandata writes 0 or 19000101 for none.
        return raw is { Length: 8 } && raw.All(char.IsAsciiDigit)
            && DateOnly.TryParseExact(raw, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) && d.Year > 1900 ? d : null;
    }
}
