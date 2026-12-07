using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Jega.Core;

namespace Jega.SiteSurvey;

// Grunden against the real services on a list of addresses kept outside the repo; what each run reads and writes is in
// README.md. Nothing is asserted: a survey. The key is never written.
internal static class Survey
{
    private static readonly CultureInfo Danish = CultureInfo.GetCultureInfo("da-DK");
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    // Per address: Jega's address search, Plandata.Fetch and FetchExtras, Property.Fetch, SiteFacts and the sheet in
    // Danish, timed.
    public static async Task Addresses_to_sheets()
    {
        var key = Environment.GetEnvironmentVariable("JEGA_DATAFORDELER_KEY")!;
        var outDir = Environment.GetEnvironmentVariable("JEGA_LIVE_OUT") is { Length: > 0 } o ? o : Path.GetTempPath();
        Directory.CreateDirectory(outDir);
        var entries = File.ReadAllLines(Environment.GetEnvironmentVariable("JEGA_SURVEY_ADDRESSES")!)
            .Where(l => l.Trim().Length > 0 && !l.TrimStart().StartsWith('#'))
            .Select(l => l.Split('\t'))
            .Select(f => (Query: f[0].Trim(), Category: f.Length > 1 ? f[1].Trim() : "", Note: f.Length > 2 ? f[2].Trim() : ""))
            .ToList();
        var fetcher = new SiteFetcher(key, "");
        string Safe(string? s) => Regex.Replace((s ?? "").Replace(key, "***"), @"(?i)(apiKey|token)=[^&\s""]+", "$1=***");
        var tsv = new StringBuilder("nr\tcategory\tquery\tfound\tpart\tstatus\twhy\n");
        var summary = new StringBuilder("nr\tcategory\tquery\tfound\tseconds\tzone\tproposals\tproposal_expected\tproposal_found\tproposal_in_obs\tproposal_in_plan\tproposal_link"
            + "\tflooding\tculture\tobs_permit\tobs_check\tobs_know\tobs_total\tlongest_overview_line\tflags\n");
        var parts = new Dictionary<string, List<(int Nr, SitePart Status)>>();
        var times = new List<(int Nr, double Seconds)>();

        for (var i = 0; i < entries.Count; i++)
        {
            var (query, category, note) = entries[i];
            var nr = i + 1;
            var name = $"site-{nr:000}-{Slug(query)}";
            var report = new StringBuilder($"{query}  ({category}{(note.Length > 0 ? "; " + note : "")})\n");
            var watch = Stopwatch.StartNew();
            try
            {
                var hits = await fetcher.SearchAddress(query);
                var hit = hits.FirstOrDefault(h => h.Id is not null && Same(h.Text, query));
                if (hit is null)
                {
                    report.Append($"search: not found; offered {string.Join(" | ", hits.Take(3).Select(h => h.Text))}\n");
                    tsv.Append($"{nr}\t{category}\t{query}\t\tsearch\tFailed\tnot found\n");
                    summary.Append($"{nr}\t{category}\t{query}\t\t{watch.Elapsed.TotalSeconds.ToString("0.0", Inv)}\t\t\t\t\t\t\t\t\t\t\t\t\t\t\tsearch not found\n");
                    File.WriteAllText(Path.Combine(outDir, name + ".txt"), report.ToString());
                    continue;
                }
                var (text, x, y) = await fetcher.AddressPoint(hit.Id!);
                report.Append(string.Create(Inv, $"found: {text} ({x:0.00}, {y:0.00}), DAR id {hit.Id}\n"));

                var address = new SiteAddress(text, x, y, null);
                var log = new List<string>();
                byte[]? zoneAnswer = null;
                async Task<byte[]> Get(string url, CancellationToken ct)
                {
                    var body = await SiteFetcher.PlandataGet(url, ct);
                    if (Plandata.What(url) == Plandata.Zone.What)
                    {
                        zoneAnswer = body;
                    }
                    return body;
                }
                var planning = Plandata.Fetch(Get, x, y, default);
                var extras = Plandata.FetchExtras(Get, x, y, default);
                var property = Property.Fetch(fetcher.Graph, address, log.Add);
                await Task.WhenAll(planning, extras, property);
                var p = property.Result;
                if (planning.Result is { IsOk: true, Value.Zone: null } && zoneAnswer is not null)
                {
                    report.Append($"zone answer: {Safe(Encoding.UTF8.GetString(zoneAnswer))}\n");
                }
                var facts = new SiteFacts(address, p.HouseNumber, planning.Result, extras.Result, p.Parcels, p.LotParcels, p.Lot, p.Ejerlav, p.Buildings, p.Cases,
                    p.Floors, p.Units, p.Ownership,
                    SitePart<IReadOnlyList<SiteRoof>>.Ok([]), new SitePart<SiteTerrain>(SitePart.Ok, null), null, DateTime.UtcNow);

                foreach (var (part, status) in Parts(facts))
                {
                    report.Append($"{part}: {status.Status}{(status.Why is { } why ? " – " + Safe(why) : "")}\n");
                    tsv.Append($"{nr}\t{category}\t{query}\t{text}\t{part}\t{status.Status}\t{Safe(status.Why)}\n");
                    (parts.TryGetValue(part, out var list) ? list : parts[part] = []).Add((nr, status with { Why = Safe(status.Why) }));
                }
                foreach (var line in log)
                {
                    report.Append($"log: {Safe(line)}\n");
                }

                var sheet = SiteSheetBuilder.Build(facts, BbrCodes.Text, Danish);
                watch.Stop();
                times.Add((nr, watch.Elapsed.TotalSeconds));
                var plain = Safe(PlainText(sheet));
                report.Append(string.Create(Inv, $"seconds: {watch.Elapsed.TotalSeconds:0.0}\n"));
                report.Append('\n').Append(plain);

                // The summary's columns: what the sheet says of the proposals and guidelines, and text that reads wrong.
                var x2 = extras.Result is { IsOk: true, Value: { } ev } ? ev : null;
                var expected = note.Split('|') is [var en, var ename, ..] ? (Number: en, Name: ename) : (Number: "", Name: "");
                bool IsExpected(SitePlanProposal f) => expected.Name.Length > 0
                    && (string.Equals(f.Name?.Trim(), expected.Name.Trim(), StringComparison.OrdinalIgnoreCase)
                        || (expected.Number.Length > 0 && f.Number?.Trim() == expected.Number.Trim()));
                var expectedHit = x2?.Proposals.FirstOrDefault(IsExpected);
                var planLine = sheet.Overview.Facts.FirstOrDefault(l => l.Label == "Lokalplan")?.Text ?? "";
                var inObs = x2 is null ? "" : string.Join(",", x2.Proposals.Select(f => sheet.Overview.Obs.Any(ob => ob.Level == SiteObsLevel.Permit
                    && ob.Text.Contains(SiteRules.PlanName(f.Number, f.Name), StringComparison.Ordinal)) ? "ja" : "nej"));
                var inPlan = x2 is null ? "" : string.Join(",", x2.Proposals.Select(f => planLine.Contains(SiteRules.PlanName(f.Number, f.Name), StringComparison.Ordinal) ? "ja" : "nej"));
                var asLink = x2 is null ? "" : string.Join(",", x2.Proposals.Select(f => string.IsNullOrEmpty(f.Document) ? "intet doklink"
                    : sheet.Overview.Links.Any(l => l.Url == f.Document) ? "ja" : "nej"));
                var obs = sheet.Overview.Obs;
                var longest = sheet.Overview.Facts.SelectMany(l => l.Text.Split('\n').Select(t => $"{l.Label}: {t}")).Select(t => t.Length).DefaultIfEmpty(0).Max();
                summary.Append(string.Join("\t", nr, category, query, text, watch.Elapsed.TotalSeconds.ToString("0.0", Inv),
                    planning.Result.IsOk ? planning.Result.Value.Zone ?? "(ingen)" : "Failed",
                    x2 is null ? "Failed" : string.Join(" | ", x2.Proposals.Select(f => SiteRules.PlanName(f.Number, f.Name))),
                    expected.Name.Length == 0 ? "" : $"{expected.Number} {expected.Name}",
                    expected.Name.Length == 0 ? "" : expectedHit is null ? "NEJ" : "ja",
                    inObs, inPlan, asLink,
                    x2?.Guidelines.Count(g => g.Kind == SiteGuidelineKind.Flooding).ToString(Inv) ?? "",
                    x2?.Guidelines.Count(g => g.Kind == SiteGuidelineKind.CulturalEnvironment).ToString(Inv) ?? "",
                    obs.Count(ob => ob.Level == SiteObsLevel.Permit), obs.Count(ob => ob.Level == SiteObsLevel.Check),
                    obs.Count(ob => ob.Level == SiteObsLevel.Know), obs.Count, longest,
                    string.Join("; ", Flags(sheet, plain).Select(f => f.Replace('\t', ' ').Replace('\n', ' '))))).Append('\n');
            }
            catch (Exception e)
            {
                report.Append($"error: {e.GetType().Name}: {Safe(e.Message)}\n");
                tsv.Append($"{nr}\t{category}\t{query}\t\tsearch\tFailed\t{e.GetType().Name}: {Safe(e.Message)}\n");
                summary.Append($"{nr}\t{category}\t{query}\t\t{watch.Elapsed.TotalSeconds.ToString("0.0", Inv)}\t\t\t\t\t\t\t\t\t\t\t\t\t\t\terror {e.GetType().Name}: {Safe(e.Message).Replace('\n', ' ')}\n");
            }
            File.WriteAllText(Path.Combine(outDir, name + ".txt"), report.ToString());
        }
        File.WriteAllText(Path.Combine(outDir, "site-parts.tsv"), tsv.ToString());
        File.WriteAllText(Path.Combine(outDir, "survey-summary.tsv"), summary.ToString());
        File.WriteAllText(Path.Combine(outDir, "survey-stats.txt"), Stats(parts, times));
    }

    // Load from Address as Revit runs it (AddressWindow.Load): the point, the lot, the grid (the dialog's first choice),
    // SiteFetcher.Fetch with a new project's options beside FetchFacts. A matrikel text takes the first lot offered.
    public static async Task Load_from_address()
    {
        var key = Environment.GetEnvironmentVariable("JEGA_DATAFORDELER_KEY")!;
        var outDir = Environment.GetEnvironmentVariable("JEGA_LIVE_OUT") is { Length: > 0 } o ? o : Path.GetTempPath();
        var dxfAll = Path.Combine(outDir, "dxf-all");
        Directory.CreateDirectory(dxfAll);
        var entries = File.ReadAllLines(Environment.GetEnvironmentVariable("JEGA_SURVEY_ADDRESSES")!)
            .Where(l => l.Trim().Length > 0 && !l.TrimStart().StartsWith('#'))
            .Select(l => l.Split('\t'))
            .Select(f => (Query: f[0].Trim(), Category: f.Length > 1 ? f[1].Trim() : ""))
            .ToList();
        var fetcher = new SiteFetcher(key, "");
        var options = new ProjectOptions();
        string Safe(string? s) => Regex.Replace((s ?? "").Replace(key, "***"), @"(?i)(apiKey|token)=[^&\s""]+", "$1=***").Replace('\t', ' ').Replace('\n', ' ').Replace('\r', ' ');
        string[] columns =
        [
            "nr", "category", "query", "found", "total_s", "point_s", "fetch_s", "facts_s", "context_source", "context_s", "context_parse_s", "cell", "height_parts",
            "surface", "roads", "water", "lots", "buildings", "manholes", "addresses", "vegetation", "numbers", "skipped_layers",
            "own_buildings", "own_bbruuid", "own_numbered", "key_drawn", "key_numbers", "key_too_small", "dxf_kb",
            "context_kb", "context_buildings", "context_neighbours", "context_surface", "context_roofs", "context_boxes",
            "context_no_mesh", "context_triangles", "context_error", "facts_failed", "facts_skipped", "error",
        ];
        var rows = new List<Dictionary<string, string>>();
        void Write() => File.WriteAllText(Path.Combine(outDir, "load-summary.tsv"), string.Join("\t", columns) + "\n"
            + string.Concat(rows.Select(r => string.Join("\t", columns.Select(c => r.GetValueOrDefault(c, ""))) + "\n")));
        static string S(Stopwatch w) => w.Elapsed.TotalSeconds.ToString("0.0", Inv);
        static string Ok(bool missing) => missing ? "NEJ" : "ok";

        for (var i = 0; i < entries.Count; i++)
        {
            var (query, category) = entries[i];
            var nr = i + 1;
            var row = new Dictionary<string, string> { ["nr"] = nr.ToString(Inv), ["category"] = category, ["query"] = query };
            rows.Add(row);
            var total = Stopwatch.StartNew();
            try
            {
                var watch = Stopwatch.StartNew();
                var hits = await fetcher.SearchAddress(query);
                var hit = hits.FirstOrDefault(h => h.Id is not null && Same(h.Text, query))
                    ?? (CadastreSearch.Parse(query) is not null ? hits.FirstOrDefault(h => h.Id is { } id && CadastreSearch.FromId(id) is not null) : null);
                if (hit is null)
                {
                    row["error"] = "search not found; offered " + Safe(string.Join(" | ", hits.Take(3).Select(h => h.Text)));
                    continue;
                }
                var (text, x, y) = await fetcher.AddressPoint(hit.Id!);
                row["found"] = Safe(text);
                var lot = await fetcher.Lot(x, y);
                var cell = HeightCells.Size;
                if (HeightPlan.PlanTerrain(lot, cell).Parts > 1)
                {
                    cell = HeightPlan.Cells.Select(c => HeightPlan.PlanTerrain(lot, c)).FirstOrDefault(p => p.Fits)?.Cell
                        ?? throw new FetchException("the lot is too large for every grid");
                }
                row["point_s"] = S(watch);
                row["cell"] = cell.ToString(Inv);
                row["height_parts"] = HeightPlan.PlanHeights(lot, cell).Parts.ToString(Inv);

                // Side by side, as Revit runs them.
                var fetchWatch = Stopwatch.StartNew();
                var factsWatch = Stopwatch.StartNew();
                var siteTask = Task.Run(async () =>
                {
                    var s = await fetcher.Fetch(x, y, SiteplanDxf.Look.Of(options, text, Language.Current, ProjectOrigin.Of(x, y)),
                        options.SiteplanMarginM, null, default, lot, cell);
                    fetchWatch.Stop();
                    return s;
                });
                var factsTask = Task.Run(async () =>
                {
                    var f = await fetcher.FetchFacts(new SiteAddress(text, x, y, null));
                    factsWatch.Stop();
                    return f;
                });
                LoadedSite? site = null;
                try
                {
                    site = await siteTask;
                }
                catch (Exception e)
                {
                    row["error"] = $"fetch: {e.GetType().Name}: {Safe(e.Message)}";
                }
                row["fetch_s"] = S(fetchWatch);
                try
                {
                    var facts = await factsTask;
                    var factParts = FactParts(facts);
                    row["facts_failed"] = string.Join("; ", factParts.Where(p => p.Status.Status == SitePartStatus.Failed)
                        .Select(p => $"{p.Part}: {Safe(p.Status.Why)}"));
                    row["facts_skipped"] = string.Join(",", factParts.Where(p => p.Status.Status == SitePartStatus.Skipped).Select(p => p.Part));
                }
                catch (Exception e)
                {
                    row["facts_failed"] = $"all: {e.GetType().Name}: {Safe(e.Message)}";
                }
                row["facts_s"] = S(factsWatch);
                if (site is null)
                {
                    continue;
                }

                // As the receipt says it; the surface is said alone also without the buildings, as the survey counts both.
                var missing = site.Context.MissingLayers().Select(m => m.Layer).ToHashSet();
                bool No(MissingLayer layer) => missing.Contains(layer) || layer == MissingLayer.Surface && site.Context.Missing.ContainsKey("surface");
                (row["surface"], row["roads"], row["water"], row["lots"], row["buildings"], row["manholes"], row["addresses"], row["vegetation"], row["numbers"]) =
                    (Ok(No(MissingLayer.Surface)), Ok(No(MissingLayer.Roads)), Ok(No(MissingLayer.Water)), Ok(No(MissingLayer.Lots)),
                        Ok(No(MissingLayer.Buildings)), Ok(No(MissingLayer.Covers)), Ok(No(MissingLayer.Addresses)), Ok(No(MissingLayer.Vegetation)),
                        Ok(No(MissingLayer.BuildingNumbers)));
                row["skipped_layers"] = string.Join(",", site.SkippedLayers);

                // The own buildings as the drawing has them: the middle on the lot under the point.
                var kept = SurroundingsJson.Read(site.SurroundingsJson);
                var lotRings = WfsClient.At(kept.Lots!, x, y)?.Rings;
                var own = lotRings is null ? []
                    : kept.Buildings!.Where(b => b.Rings.Count > 0 && Geometry.Inside(lotRings, Geometry.Centre(b.Rings[0]))).ToList();
                row["own_buildings"] = own.Count.ToString(Inv);
                row["own_bbruuid"] = own.Count(b => b.Props.GetValueOrDefault("BBRUUID") is { Length: > 0 }).ToString(Inv);
                row["own_numbered"] = own.Count(b => b.Props.ContainsKey(BbrBuildingNumbers.Key)).ToString(Inv);

                // The key (SiteplanDxf.NumberKey): its numbers are the texts on BYGNINGSNR, but the line for the ones too
                // small, which starts with their count.
                var onLayer = DxfEntities(site.Dxf).Where(en => en.Layer == SiteplanLayers.BuildingNumbers).ToList();
                var texts = onLayer.Where(en => en.Type is "TEXT" or "MTEXT").Select(en => en.Text).ToList();
                var tooSmall = texts.FirstOrDefault(t => t.Contains("for små", StringComparison.Ordinal) || t.Contains("too small", StringComparison.Ordinal));
                row["key_drawn"] = onLayer.Count > 0 ? "ja" : "nej";
                row["key_numbers"] = texts.Count(t => t != tooSmall).ToString(Inv);
                row["key_too_small"] = tooSmall is null ? "0" : Regex.Match(tooSmall, @"\d+").Value;
                row["dxf_kb"] = (Encoding.UTF8.GetByteCount(site.Dxf) / 1024).ToString(Inv);
                File.WriteAllText(Path.Combine(dxfAll, $"{nr:000}-{Slug(text)}.dxf"), site.Dxf);

                // Fetch keeps no context when its ring would cost more calls than the terrain (ContextFromFetch): then as the
                // Context button, FetchContext.
                var json = site.ContextJson;
                row["context_source"] = json is null ? "button" : "fetch";
                if (json is null)
                {
                    var contextWatch = Stopwatch.StartNew();
                    try
                    {
                        json = await fetcher.FetchContext(x, y, site.LotMm, null, default, ProjectOrigin.Of(x, y));
                    }
                    catch (Exception e)
                    {
                        row["context_error"] = $"button: {e.GetType().Name}: {Safe(e.Message)}";
                    }
                    row["context_s"] = S(contextWatch);
                }
                if (json is not null)
                {
                    row["context_kb"] = (Encoding.UTF8.GetByteCount(json) / 1024).ToString(Inv);
                    using (var doc = JsonDocument.Parse(json))
                    {
                        var all = doc.RootElement.GetProperty("buildings").EnumerateArray().ToList();
                        row["context_buildings"] = all.Count.ToString(Inv);
                        row["context_neighbours"] = all.Count(b => !b.GetProperty("own").GetBoolean()).ToString(Inv);
                        row["context_surface"] = doc.RootElement.TryGetProperty("surface", out var sf) && sf.ValueKind == JsonValueKind.Object ? "ja" : "nej";
                    }
                    var parseWatch = Stopwatch.StartNew();
                    try
                    {
                        var buildings = Context.Parse(json);
                        var (noMesh, triangles) = (0, 0);
                        var errors = new List<string>();
                        foreach (var b in buildings)
                        {
                            try
                            {
                                var t = BuildingMesh.Triangles(b).Count;
                                triangles += t;
                                noMesh += t == 0 ? 1 : 0;
                            }
                            catch (Exception e)
                            {
                                noMesh++;
                                errors.Add(e.GetType().Name);
                            }
                        }
                        row["context_roofs"] = buildings.Count(b => b.Roof is not null).ToString(Inv);
                        row["context_boxes"] = buildings.Count(b => b.Roof is null).ToString(Inv);
                        row["context_no_mesh"] = noMesh.ToString(Inv);
                        row["context_triangles"] = triangles.ToString(Inv);
                        row["context_error"] = string.Join(",", errors.Distinct());
                    }
                    catch (Exception e)
                    {
                        row["context_error"] = $"parse: {e.GetType().Name}: {Safe(e.Message)}";
                    }
                    row["context_parse_s"] = S(parseWatch);
                }
            }
            catch (Exception e)
            {
                row["error"] = $"{e.GetType().Name}: {Safe(e.Message)}";
            }
            finally
            {
                row["total_s"] = S(total);
                Write();
            }
        }

        // Ten DXFs worth opening: the most numbers in the key, the most too small, the largest context, then trouble.
        int N(Dictionary<string, string> r, string c) => int.TryParse(r.GetValueOrDefault(c, ""), NumberStyles.Integer, Inv, out var v) ? v : 0;
        var withDxf = rows.Where(r => r.GetValueOrDefault("dxf_kb", "").Length > 0).ToList();
        var chosen = withDxf.OrderByDescending(r => N(r, "key_numbers")).Take(3)
            .Concat(withDxf.Where(r => N(r, "key_too_small") > 0).OrderByDescending(r => N(r, "key_too_small")).Take(3))
            .Concat(withDxf.OrderByDescending(r => N(r, "context_kb")).Take(2))
            .Concat(withDxf.Where(r => r["skipped_layers"].Length > 0 || r["numbers"] == "NEJ" || r["surface"] == "NEJ" || N(r, "context_no_mesh") > 0
                || r.GetValueOrDefault("context_error", "").Length > 0))
            .Concat(withDxf.OrderByDescending(r => N(r, "dxf_kb")))
            .Distinct().Take(10).Select(r => r["nr"]).ToHashSet();
        var keep = Path.Combine(outDir, "dxf");
        Directory.CreateDirectory(keep);
        foreach (var f in Directory.GetFiles(dxfAll, "*.dxf"))
        {
            if (chosen.Contains(int.Parse(Path.GetFileName(f)[..3], Inv).ToString(Inv)))
            {
                File.Copy(f, Path.Combine(keep, Path.GetFileName(f)), true);
            }
        }
        Directory.Delete(dxfAll, true);
        File.WriteAllText(Path.Combine(outDir, "load-stats.txt"), LoadStats(rows));
    }

    // FetchFacts' parts as Parts names them.
    private static (string Part, SitePart Status)[] FactParts(FetchedFacts f)
    {
        var (p, o) = (f.Property, f.Property.Ownership);
        return
        [
            ("planer", f.Planning.Part), ("planer_ekstra", f.PlanExtras.Part), ("husnummer", p.HouseNumber.Part), ("jordstykke", p.Parcels.Part),
            ("grund", p.LotParcels.Part), ("matrikel", p.Lot.Part), ("ejerlav", p.Ejerlav.Part), ("bygninger", p.Buildings.Part),
            ("byggesager", p.Cases.Part), ("etager", p.Floors), ("enheder", p.Units.Part), ("landbrug", o.Agricultural.Part),
            ("ejerlejlighed", o.Condominium.Part), ("fremmed_grund", o.ForeignGround.Part), ("bfe", o.Bfe.Part), ("ejerforhold", o.Owners.Part),
        ];
    }

    // A DXF's entities: their type, layer (8) and text (1), from the group pairs.
    private static List<(string Type, string Layer, string Text)> DxfEntities(string dxf)
    {
        var lines = dxf.Replace("\r", "").Split('\n');
        var result = new List<(string Type, string Layer, string Text)>();
        (string Type, string Layer, string Text)? at = null;
        for (var k = 0; k + 1 < lines.Length; k += 2)
        {
            var (code, value) = (lines[k].Trim(), lines[k + 1]);
            if (code == "0")
            {
                if (at is { } done)
                {
                    result.Add(done);
                }
                at = (value.Trim(), "", "");
            }
            else if (at is { } e && code == "8")
            {
                at = e with { Layer = value.Trim() };
            }
            else if (at is { } e1 && code == "1")
            {
                at = e1 with { Text = value };
            }
        }
        if (at is { } last)
        {
            result.Add(last);
        }
        return result;
    }

    // What failed and how often (with the addresses' numbers), the key's numbers, the contexts, and the times.
    private static string LoadStats(List<Dictionary<string, string>> rows)
    {
        string V(Dictionary<string, string> r, string c) => r.GetValueOrDefault(c, "");
        double D(Dictionary<string, string> r, string c) => double.TryParse(V(r, c), NumberStyles.Float, Inv, out var v) ? v : 0;
        string Nrs(IEnumerable<Dictionary<string, string>> rs) => string.Join(", ", rs.Select(r => r["nr"]));
        var sb = new StringBuilder();
        var fetched = rows.Where(r => V(r, "dxf_kb").Length > 0).ToList();
        sb.Append($"addresses: {rows.Count}, fetched {fetched.Count}, errors {rows.Count(r => V(r, "error").Length > 0)}\n");
        foreach (var g in rows.Where(r => V(r, "error").Length > 0).GroupBy(r => Regex.Replace(V(r, "error"), @"\d+(\.\d+)?", "#")))
        {
            sb.Append($"  error ({g.Count()}): {g.Key}  [nr {Nrs(g)}]\n");
        }
        foreach (var c in new[] { "surface", "roads", "water", "lots", "buildings", "manholes", "addresses", "vegetation", "numbers" })
        {
            var missing = fetched.Where(r => V(r, c) == "NEJ").ToList();
            sb.Append($"{c}: missing {missing.Count}{(missing.Count > 0 ? $"  [nr {Nrs(missing)}]" : "")}\n");
        }
        var skipped = fetched.Where(r => V(r, "skipped_layers").Length > 0).ToList();
        sb.Append($"skipped layers: {skipped.Count}{(skipped.Count > 0 ? "  " + string.Join("; ", skipped.Select(r => $"nr {r["nr"]}: {r["skipped_layers"]}")) : "")}\n");

        var parts = rows.SelectMany(r => V(r, "facts_failed").Split("; ", StringSplitOptions.RemoveEmptyEntries).Select(f => (Row: r, Failure: f))).ToList();
        sb.Append($"\nfacts: addresses with a failed part {rows.Count(r => V(r, "facts_failed").Length > 0)}\n");
        foreach (var g in parts.GroupBy(p => Regex.Replace(Regex.Replace(p.Failure, @"""[^""]*""", "\"…\""), @"\d+(\.\d+)?", "#")).OrderByDescending(g => g.Count()))
        {
            sb.Append($"  ({g.Count()}) {g.Key}  [nr {Nrs(g.Select(p => p.Row).Distinct())}]\n");
        }
        foreach (var g in rows.Where(r => V(r, "facts_skipped").Length > 0).GroupBy(r => V(r, "facts_skipped")))
        {
            sb.Append($"  skipped {g.Key}: {g.Count()}\n");
        }

        var keyed = fetched.Where(r => V(r, "key_drawn") == "ja").ToList();
        sb.Append(string.Create(Inv, $"\nkey: drawn on {keyed.Count}; numbers {keyed.Sum(r => D(r, "key_numbers"))} of {fetched.Sum(r => D(r, "own_numbered"))} numbered own buildings; "
            + $"'too small' on {keyed.Count(r => D(r, "key_too_small") > 0)} ({keyed.Sum(r => D(r, "key_too_small"))} buildings)  [nr {Nrs(keyed.Where(r => D(r, "key_too_small") > 0))}]\n"));
        var bareTwo = fetched.Where(r => D(r, "own_numbered") >= 2 && V(r, "key_drawn") != "ja").ToList();
        sb.Append($"  two or more numbered but no key: {bareTwo.Count}{(bareTwo.Count > 0 ? $"  [nr {Nrs(bareTwo)}]" : "")}\n");
        sb.Append(string.Create(Inv, $"  own buildings {fetched.Sum(r => D(r, "own_buildings"))}, with BBRUUID {fetched.Sum(r => D(r, "own_bbruuid"))}, numbered {fetched.Sum(r => D(r, "own_numbered"))}\n"));

        var ctx = fetched.Where(r => V(r, "context_kb").Length > 0).ToList();
        sb.Append($"\ncontext from Fetch {fetched.Count(r => V(r, "context_source") == "fetch")}, from the button {fetched.Count(r => V(r, "context_source") == "button")}");
        sb.Append(string.Create(Inv, $"\ncontext: {ctx.Count} of {fetched.Count}; with surface {ctx.Count(r => V(r, "context_surface") == "ja")}; "
            + $"roofs {ctx.Sum(r => D(r, "context_roofs"))}, boxes {ctx.Sum(r => D(r, "context_boxes"))}, no mesh {ctx.Sum(r => D(r, "context_no_mesh"))}  [nr {Nrs(ctx.Where(r => D(r, "context_no_mesh") > 0))}]\n"));
        foreach (var g in fetched.Where(r => V(r, "context_error").Length > 0).GroupBy(r => V(r, "context_error")))
        {
            sb.Append($"  {g.Key}: {g.Count()}  [nr {Nrs(g)}]\n");
        }
        sb.Append("  largest: " + string.Join(", ", ctx.OrderByDescending(r => D(r, "context_kb")).Take(10).Select(r => $"nr {r["nr"]} {r["context_kb"]} kB ({r["context_buildings"]} buildings)")) + "\n");
        sb.Append("  largest dxf: " + string.Join(", ", fetched.OrderByDescending(r => D(r, "dxf_kb")).Take(5).Select(r => $"nr {r["nr"]} {r["dxf_kb"]} kB")) + "\n");

        sb.Append('\n');
        foreach (var c in new[] { "total_s", "point_s", "fetch_s", "facts_s", "context_s", "context_parse_s" })
        {
            var t = rows.Where(r => V(r, c).Length > 0).Select(r => (Nr: r["nr"], S: D(r, c))).OrderBy(x => x.S).ToList();
            if (t.Count > 0)
            {
                sb.Append(string.Create(Inv, $"{c}: median {t[t.Count / 2].S:0.0}, max {t[^1].S:0.0} (nr {t[^1].Nr}), over 30 s {t.Count(x => x.S > 30)}; slowest "))
                    .Append(string.Join(", ", t.AsEnumerable().Reverse().Take(5).Select(x => string.Create(Inv, $"nr {x.Nr} {x.S:0.0}")))).Append('\n');
            }
        }
        var grids = fetched.GroupBy(r => $"{V(r, "cell")} m, {V(r, "height_parts")} part(s)").Select(g => $"{g.Key}: {g.Count()}");
        sb.Append("grids: " + string.Join("; ", grids) + "\n");
        return sb.ToString();
    }

    // Matriklen's search for each text: what SearchAddress offers (lots first, then addresses), the first lot's point
    // (AddressPoint) and whether Lot finds the lot under it.
    public static async Task Cadastre_search()
    {
        var key = Environment.GetEnvironmentVariable("JEGA_DATAFORDELER_KEY")!;
        var outDir = Environment.GetEnvironmentVariable("JEGA_LIVE_OUT") is { Length: > 0 } o ? o : Path.GetTempPath();
        Directory.CreateDirectory(outDir);
        var fetcher = new SiteFetcher(key, "");
        string Safe(string? s) => Regex.Replace((s ?? "").Replace(key, "***"), @"(?i)(apiKey|token)=[^&\s""]+", "$1=***").Replace('\t', ' ').Replace('\n', ' ');
        var tsv = new StringBuilder("query\tparsed\tseconds\tlot_hits\taddress_hits\toffered\tfirst_lot\tpoint\tlot_under_point\terror\n");
        foreach (var query in File.ReadAllLines(Environment.GetEnvironmentVariable("JEGA_SURVEY_CADASTRE")!).Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith('#')))
        {
            var watch = Stopwatch.StartNew();
            var parsed = CadastreSearch.Parse(query) is { } q ? $"{q.Number} | {q.Ejerlav}" : "(no)";
            var (lots, addresses, offered, first, point, under, error) = (0, 0, "", "", "", "", "");
            try
            {
                var hits = await fetcher.SearchAddress(query);
                var lotHits = hits.Where(h => h.Id is { } id && CadastreSearch.FromId(id) is not null).ToList();
                (lots, addresses) = (lotHits.Count, hits.Count - lotHits.Count);
                offered = string.Join(" | ", hits.Take(4).Select(h => h.Text));
                if (lotHits.FirstOrDefault() is { } lot)
                {
                    first = lot.Text;
                    var (text, x, y) = await fetcher.AddressPoint(lot.Id!);
                    point = string.Create(Inv, $"{text} ({x:0.0}, {y:0.0})");
                    under = (await fetcher.Lot(x, y)).Count > 2 ? "ja" : "nej";
                }
            }
            catch (Exception e)
            {
                error = $"{e.GetType().Name}: {e.Message}";
            }
            tsv.Append(string.Join("\t", query, parsed, watch.Elapsed.TotalSeconds.ToString("0.0", Inv), lots, addresses, Safe(offered), Safe(first), Safe(point), under, Safe(error))).Append('\n');
        }
        File.WriteAllText(Path.Combine(outDir, "cadastre.tsv"), tsv.ToString());
    }

    private static (string Part, SitePart Status)[] Parts(SiteFacts facts) =>
    [
        ("planer", facts.Planning.Part), ("planer_ekstra", facts.PlanExtras.Part), ("husnummer", facts.HouseNumber.Part), ("jordstykke", facts.Parcels.Part),
        ("grund", facts.LotParcels.Part), ("matrikel", facts.Lot.Part), ("ejerlav", facts.Ejerlav.Part),
        ("bygninger", facts.Buildings.Part), ("byggesager", facts.Cases.Part), ("etager", facts.Floors),
        ("enheder", facts.Units.Part), ("landbrug", facts.Ownership.Agricultural.Part),
        ("ejerlejlighed", facts.Ownership.Condominium.Part), ("fremmed_grund", facts.Ownership.ForeignGround.Part),
        ("bfe", facts.Ownership.Bfe.Part), ("ejerforhold", facts.Ownership.Owners.Part),
    ];

    // Per part the counts by status and each reason with the addresses' numbers; then the times.
    private static string Stats(Dictionary<string, List<(int Nr, SitePart Status)>> parts, List<(int Nr, double Seconds)> times)
    {
        var sb = new StringBuilder();
        foreach (var (part, list) in parts)
        {
            sb.Append($"{part}: Ok {list.Count(x => x.Status.Status == SitePartStatus.Ok)}, Failed {list.Count(x => x.Status.Status == SitePartStatus.Failed)}, "
                + $"Skipped {list.Count(x => x.Status.Status == SitePartStatus.Skipped)}\n");
            foreach (var g in list.Where(x => x.Status.Status != SitePartStatus.Ok).GroupBy(x => (x.Status.Status, Why: Regex.Replace(x.Status.Why ?? "", @"""[^""]*""", "\"…\""))))
            {
                sb.Append($"  {g.Key.Status} ({g.Count()}): {g.Key.Why}  [nr {string.Join(", ", g.Select(x => x.Nr))}]\n");
            }
        }
        var s = times.Select(t => t.Seconds).OrderBy(t => t).ToList();
        if (s.Count > 0)
        {
            var median = s.Count % 2 == 1 ? s[s.Count / 2] : (s[s.Count / 2 - 1] + s[s.Count / 2]) / 2;
            var max = times.MaxBy(t => t.Seconds);
            sb.Append(string.Create(Inv, $"\ntimes: {s.Count} addresses, median {median:0.0} s, mean {s.Average():0.0} s, min {s[0]:0.0} s, max {max.Seconds:0.0} s (nr {max.Nr}), "
                + $"over 10 s: {s.Count(t => t > 10)}\n"));
            sb.Append("slowest: " + string.Join(", ", times.OrderByDescending(t => t.Seconds).Take(10).Select(t => string.Create(Inv, $"nr {t.Nr} {t.Seconds:0.0} s"))) + "\n");
        }
        return sb.ToString();
    }

    // What reads wrong in the sheet: a code without its text, a placeholder left, 0 %, a line twice, a long overview line,
    // many OBS lines, empty lines, odd spacing.
    private static List<string> Flags(SiteSheet sheet, string plain)
    {
        var flags = new List<string>();
        foreach (Match m in Regex.Matches(plain, @"(?<![\w-])(anvendelses)?kode \d+"))
        {
            flags.Add($"'{m.Value}' in '{LineAt(plain, m.Index)}'");
        }
        foreach (Match m in Regex.Matches(plain, @"\{\d+\}|\bnull\b|NaN|∞"))
        {
            flags.Add($"placeholder '{m.Value}' in '{LineAt(plain, m.Index)}'");
        }
        foreach (Match m in Regex.Matches(plain, @"(?<![\d,.])0 (%|m²|m\b|etager?)"))
        {
            flags.Add($"zero '{m.Value}' in '{LineAt(plain, m.Index)}'");
        }
        foreach (Match m in Regex.Matches(plain, @"[^\S\n]{2,}(?=\S)(?<!^\s+)|\s[.,;:](?!\d)|,,|\.\.(?!\.)|\(\s*\)|–\s*$|:\s*$", RegexOptions.Multiline))
        {
            var line = LineAt(plain, m.Index);
            if (!line.StartsWith("  ", StringComparison.Ordinal) && !Regex.IsMatch(line, @"^[A-ZÆØÅ ]+$") && !line.EndsWith(':') || line.Length < 3)
            {
                flags.Add($"spacing '{m.Value.Replace("\n", "\\n")}' in '{line}'");
            }
        }
        var obs = sheet.Overview.Obs;
        if (obs.Count > 10)
        {
            flags.Add($"{obs.Count} OBS lines");
        }
        foreach (var g in obs.GroupBy(x => x.Text).Where(g => g.Count() > 1))
        {
            flags.Add($"OBS twice: '{g.Key}'");
        }
        foreach (var l in sheet.Overview.Facts)
        {
            if (l.Text.Trim().Length == 0)
            {
                flags.Add($"empty overview line '{l.Label}'");
            }
            foreach (var t in l.Text.Split('\n'))
            {
                if (t.Length > 140)
                {
                    flags.Add($"long overview line {t.Length}: '{l.Label}: {t[..80]}…'");
                }
            }
            foreach (var g in l.Text.Split('\n').GroupBy(t => t).Where(g => g.Count() > 1))
            {
                flags.Add($"overview line twice in '{l.Label}': '{g.Key}'");
            }
        }
        foreach (var section in sheet.Sections)
        {
            foreach (var g in section.Lines.Where(l => l.Kind != SiteLineKind.Heading).GroupBy(l => (l.Label, l.Text)).Where(g => g.Count() > 1 && g.Key.Text.Length > 0))
            {
                flags.Add($"line twice in {section.Title}: '{g.Key.Label}: {g.Key.Text}'");
            }
            foreach (var l in section.Lines.Where(l => l.Label.Length == 0 && l.Text.Trim().Length == 0))
            {
                flags.Add($"empty line in {section.Title}");
            }
        }
        foreach (var word in new[] { "foreløbig", "fremmed grund", "ejerlejlighed", "landbrugsnotering", "ukendt", "kunne ikke nås", "ikke tjekket" })
        {
            if (plain.Contains(word, StringComparison.OrdinalIgnoreCase))
            {
                flags.Add($"has '{word}'");
            }
        }
        return flags;
    }

    private static string LineAt(string text, int index)
    {
        var start = text.LastIndexOf('\n', Math.Max(0, index - 1)) + 1;
        var end = text.IndexOf('\n', index);
        var line = text[start..(end < 0 ? text.Length : end)];
        return line.Length > 160 ? line[..160] + "…" : line;
    }

    // The whole sheet as text: what Kopiér writes (SiteSheetText.Plain), with every section after it.
    private static string PlainText(SiteSheet sheet) => SiteSheetText.Plain("", sheet, DateTime.UtcNow, Danish, details: true);

    // As SiteLiveTests: the same street and number and the same postcode.
    private static bool Same(string hit, string query)
    {
        static string Norm(string s) => Regex.Replace(s.ToLowerInvariant().Replace("allé", "alle"), @"[\s.\-]+", "");
        static string Postcode(string s) => Regex.Match(s, @"\b\d{4}\b(?!.*\b\d{4}\b)").Value;
        return Norm(hit.Split(',')[0]) == Norm(query.Split(',')[0]) && Postcode(hit) == Postcode(query);
    }

    private static string Slug(string s) => Regex.Replace(s.Split(',')[0].ToLowerInvariant(), @"[^a-z0-9æøå]+", "-").Trim('-');

    // ── Picking the addresses ──────────────────────────────────────────────

    private const string Wfs = "https://geoserver.plandata.dk/geoserver/wfs?service=WFS&version=2.0.0&request=GetFeature&outputFormat=application/json&srsName=EPSG:25832";

    // Towns, suburbs, islands, Bornholm and Sønderjylland: a point near each (UTM32, m, roughly); an address is picked
    // within a km or two of it.
    private static readonly (string Name, double X, double Y)[] Towns =
    [
        ("København K", 724500, 6175900), ("Nørrebro", 722800, 6178200), ("Valby", 719800, 6173000), ("Amager", 727000, 6172500),
        ("Hvidovre", 716500, 6172500), ("Ballerup", 710500, 6182500), ("Lyngby", 719500, 6186500), ("Brøndby", 713500, 6170500),
        ("Helsingør", 726000, 6213500), ("Hillerød", 706500, 6203500), ("Roskilde", 694000, 6172000), ("Køge", 700500, 6151000),
        ("Holbæk", 669000, 6179500), ("Slagelse", 648000, 6143000), ("Næstved", 676000, 6124500), ("Nykøbing F", 685500, 6073500),
        ("Nakskov", 637500, 6079000), ("Stege, Møn", 712000, 6099000), ("Odense", 590000, 6140000), ("Svendborg", 603000, 6103500),
        ("Rudkøbing, Langeland", 609500, 6091000), ("Marstal, Ærø", 597500, 6080500), ("Aarhus", 575500, 6224500), ("Viby J", 572000, 6220500),
        ("Randers", 563500, 6258500), ("Horsens", 553500, 6191500), ("Vejle", 533500, 6174500), ("Kolding", 530500, 6150500),
        ("Esbjerg", 465500, 6147500), ("Ribe", 484700, 6131500), ("Nordby, Fanø", 462500, 6144500), ("Herning", 498500, 6222500),
        ("Viborg", 524500, 6256500), ("Thisted", 481500, 6313500), ("Aalborg", 556000, 6320500), ("Frederikshavn", 592500, 6367000),
        ("Byrum, Læsø", 621000, 6349000), ("Tranebjerg, Samsø", 600500, 6194000), ("Rønne", 866500, 6124000), ("Nexø", 893000, 6121500),
        ("Allinge", 870500, 6143500), ("Tønder", 491500, 6087500), ("Aabenraa", 527500, 6099500), ("Sønderborg", 550500, 6086500),
        ("Haderslev", 531500, 6122500), ("Gråsten", 538500, 6087000),
    ];

    // A list for the runs above: addresses inside Plandata's polygons, in landzone and round towns, from DAR's address
    // points within a box, each checked to lie inside its polygon.
    public static async Task Pick_addresses()
    {
        var key = Environment.GetEnvironmentVariable("JEGA_DATAFORDELER_KEY")!;
        var fetcher = new SiteFetcher(key, "");
        // JEGA_SURVEY_SEED: another seed for other addresses (a fixed default, so a list can be made again).
        // JEGA_SURVEY_EXCLUDE: a list as this one writes, whose addresses are never picked again.
        var rnd = new Random(Environment.GetEnvironmentVariable("JEGA_SURVEY_SEED") is { Length: > 0 } seed ? int.Parse(seed, Inv) : 20261104);
        var picked = new List<(string Address, string Category, string Note)>();
        var seen = Environment.GetEnvironmentVariable("JEGA_SURVEY_EXCLUDE") is { Length: > 0 } exclude
            ? File.ReadAllLines(exclude).Select(l => l.Split('\t')[0].Trim()).Where(a => a.Length > 0).ToHashSet()
            : new HashSet<string>();
        var log = new StringBuilder();

        async Task FromLayer(string category, string typeName, string fields, string? filter, int total, int want, int startMax)
        {
            var start = startMax > 0 ? rnd.Next(startMax) : 0;
            var url = $"{Wfs}&typeNames={typeName}&count={total}&startIndex={start}&propertyName={fields},geometri"
                + (filter is null ? "" : "&CQL_FILTER=" + Uri.EscapeDataString(filter));
            var features = new List<(List<List<(double X, double Y)>> Rings, string Note)>();
            using (var doc = JsonDocument.Parse(await SiteFetcher.PlandataGet(url)))
            {
                foreach (var f in doc.RootElement.GetProperty("features").EnumerateArray())
                {
                    var rings = Rings(f.GetProperty("geometry"));
                    if (rings.Count == 0)
                    {
                        continue;
                    }
                    var props = f.GetProperty("properties");
                    string P(string n) => props.TryGetProperty(n, out var v) && v.ValueKind != JsonValueKind.Null ? v.ToString().Replace('\t', ' ').Replace('\n', ' ') : "";
                    features.Add((rings, string.Join("|", fields.Split(',').Select(P))));
                }
            }
            var got = 0;
            foreach (var (rings, note) in features.OrderBy(_ => rnd.Next()))
            {
                if (got >= want)
                {
                    break;
                }
                try
                {
                    if (await Inside(fetcher, rings, rnd) is { } a && seen.Add(a))
                    {
                        picked.Add((a, category, note));
                        got++;
                    }
                }
                catch (FetchException e)
                {
                    log.Append($"{category}: {e.Message.Replace(key, "***")}\n");
                }
            }
            log.Append($"{category}: {got} of {want} from {features.Count} features (start {start})\n");
        }

        await FromLayer("forslag", "pdk:theme_pdk_lokalplan_forslag", "plannr,plannavn,komnr", null, 400, 26, 0);
        await FromLayer("sommerhus", "pdk:theme_pdk_zonekort_v", "zonestatus,kommunenavn", "zone=3", 60, 18, 880);
        // Flooding's features are many and small, in runs per municipality: more runs until there are 12.
        for (var run = 0; run < 5 && picked.Count(p => p.Category == "oversvømmelse") < 12; run++)
        {
            await FromLayer("oversvømmelse", "pdk:theme_pdk_oversvoemerosion_vedtaget", "bem", null, 300, 12 - picked.Count(p => p.Category == "oversvømmelse"), 290000);
        }
        await FromLayer("kulturmiljø", "pdk:theme_pdk_vaerdifuldtkulturmiljoe_vedtaget", "bem", null, 150, 12, 3800);

        // Landzone: random points over the country until 18 addresses with no zone at them.
        var landzone = 0;
        for (var tries = 0; landzone < 18 && tries < 400; tries++)
        {
            var (cx, cy) = (rnd.Next(450000, 720000), rnd.Next(6060000, 6380000));
            try
            {
                if (await Near(fetcher, cx, cy, 800, rnd) is { } a && await ZoneAt(a.X, a.Y) is null && seen.Add(a.Text))
                {
                    picked.Add((a.Text, "landzone", ""));
                    landzone++;
                }
            }
            catch (FetchException e)
            {
                log.Append($"landzone: {e.Message.Replace(key, "***")}\n");
            }
        }
        log.Append($"landzone: {landzone} of 18\n");

        // Round the towns: one each, a second on the larger ones while the list is short.
        foreach (var (town, tx, ty) in Towns.Concat(Towns.Take(8)))
        {
            for (var attempt = 0; attempt < 4; attempt++)
            {
                try
                {
                    if (await Near(fetcher, tx + rnd.Next(-1500, 1500), ty + rnd.Next(-1500, 1500), 250, rnd) is { } a && seen.Add(a.Text))
                    {
                        picked.Add((a.Text, "tilfældig", town));
                        break;
                    }
                }
                catch (FetchException e)
                {
                    log.Append($"tilfældig {town}: {e.Message.Replace(key, "***")}\n");
                }
            }
        }

        var path = Environment.GetEnvironmentVariable("JEGA_SURVEY_PICK")!;
        File.WriteAllLines(path, picked.Select(p => $"{p.Address}\t{p.Category}\t{p.Note}"));
        File.WriteAllText(path + ".log", log.ToString() + string.Join("\n", picked.GroupBy(p => p.Category).Select(g => $"{g.Key}: {g.Count()}")) + "\n");
    }

    // The zone at a point: Plandata's zonestatus, null when none (landzone).
    private static async Task<string?> ZoneAt(double x, double y)
    {
        using var doc = JsonDocument.Parse(await SiteFetcher.PlandataGet(Plandata.Url(Plandata.Zone, x, y)));
        return doc.RootElement.GetProperty("features").EnumerateArray().Select(f => f.GetProperty("properties").GetProperty("zonestatus").GetString()).FirstOrDefault();
    }

    // An address inside the polygon: a random point in it, the addresses in a box round that point (at most 400 m), one
    // of those inside the polygon at random. Three tries; null when none.
    private static async Task<string?> Inside(SiteFetcher fetcher, List<List<(double X, double Y)>> rings, Random rnd)
    {
        var all = rings.SelectMany(r => r).ToList();
        var (minX, maxX, minY, maxY) = (all.Min(p => p.X), all.Max(p => p.X), all.Min(p => p.Y), all.Max(p => p.Y));
        for (var attempt = 0; attempt < 3; attempt++)
        {
            (double X, double Y)? point = null;
            for (var k = 0; k < 500 && point is null; k++)
            {
                var c = (X: minX + rnd.NextDouble() * (maxX - minX), Y: minY + rnd.NextDouble() * (maxY - minY));
                if (In(rings, c))
                {
                    point = c;
                }
            }
            if (point is not { } pt)
            {
                return null;
            }
            var half = Math.Min(200, Math.Max(maxX - minX, maxY - minY) / 2 + 1);
            var hits = (await AddressesIn(fetcher, pt.X - half, pt.Y - half, pt.X + half, pt.Y + half)).Where(a => In(rings, (a.X, a.Y))).ToList();
            if (hits.Count > 0)
            {
                return hits[rnd.Next(hits.Count)].Text;
            }
        }
        return null;
    }

    // An address in the box of $half m round the point, at random; null when none.
    private static async Task<(string Text, double X, double Y)?> Near(SiteFetcher fetcher, double x, double y, double half, Random rnd)
    {
        var hits = await AddressesIn(fetcher, x - half, y - half, x + half, y + half);
        return hits.Count == 0 ? null : hits[rnd.Next(hits.Count)];
    }

    // The current house numbers (status 3) whose access point is in the box: their text and point. At most 200 points.
    private static async Task<List<(string Text, double X, double Y)>> AddressesIn(SiteFetcher fetcher, double x1, double y1, double x2, double y2)
    {
        var now = DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", Inv);
        var polygon = string.Create(Inv, $"POLYGON(({x1:F2} {y1:F2}, {x2:F2} {y1:F2}, {x2:F2} {y2:F2}, {x1:F2} {y2:F2}, {x1:F2} {y1:F2}))");
        var data = await fetcher.Graph(Sources.Dar, $"{{ DAR_Adressepunkt(first: 200, virkningstid: \"{now}\", registreringstid: \"{now}\", "
            + $"where: {{ position: {{ within: {{ wkt: \"{polygon}\", crs: 25832 }} }} }}) {{ nodes {{ id_lokalId position {{ wkt }} }} }} }}", "survey DAR_Adressepunkt");
        var points = new Dictionary<string, (double X, double Y)>();
        foreach (var n in data.GetProperty("DAR_Adressepunkt").GetProperty("nodes").EnumerateArray())
        {
            var m = Regex.Match(n.GetProperty("position").GetProperty("wkt").GetString() ?? "", @"POINT\s*\(\s*([\d.]+)\s+([\d.]+)");
            if (m.Success && n.GetProperty("id_lokalId").GetString() is { } id)
            {
                points[id] = (double.Parse(m.Groups[1].Value, Inv), double.Parse(m.Groups[2].Value, Inv));
            }
        }
        var result = new List<(string, double, double)>();
        foreach (var chunk in points.Keys.Chunk(Sources.InListMax))
        {
            var numbers = await fetcher.Graph(Sources.Dar, $"{{ DAR_Husnummer(first: 200, virkningstid: \"{now}\", registreringstid: \"{now}\", "
                + $"where: {{ adgangspunkt: {{ in: {JsonSerializer.Serialize(chunk)} }}, status: {{ eq: \"3\" }} }}) {{ nodes {{ adgangsadressebetegnelse adgangspunkt }} }} }}",
                "survey DAR_Husnummer");
            foreach (var n in numbers.GetProperty("DAR_Husnummer").GetProperty("nodes").EnumerateArray())
            {
                if (n.GetProperty("adgangsadressebetegnelse").GetString() is { Length: > 0 } text && n.GetProperty("adgangspunkt").GetString() is { } ap
                    && points.TryGetValue(ap, out var p))
                {
                    result.Add((text, p.X, p.Y));
                }
            }
        }
        return result;
    }

    // A GeoJSON Polygon's or MultiPolygon's rings, all of them (outer and holes).
    private static List<List<(double X, double Y)>> Rings(JsonElement geometry)
    {
        var rings = new List<List<(double X, double Y)>>();
        if (geometry.ValueKind != JsonValueKind.Object)
        {
            return rings;
        }
        var type = geometry.GetProperty("type").GetString();
        var coords = geometry.GetProperty("coordinates");
        IEnumerable<JsonElement> polygons = type == "Polygon" ? [coords] : type == "MultiPolygon" ? coords.EnumerateArray() : [];
        foreach (var poly in polygons)
        {
            foreach (var ring in poly.EnumerateArray())
            {
                rings.Add([.. ring.EnumerateArray().Select(c => (c[0].GetDouble(), c[1].GetDouble()))]);
            }
        }
        return rings;
    }

    // Even-odd over every ring: inside an outer ring and not in a hole.
    private static bool In(List<List<(double X, double Y)>> rings, (double X, double Y) p)
    {
        var inside = false;
        foreach (var r in rings)
        {
            for (int i = 0, j = r.Count - 1; i < r.Count; j = i++)
            {
                if ((r[i].Y > p.Y) != (r[j].Y > p.Y) && p.X < (r[j].X - r[i].X) * (p.Y - r[i].Y) / (r[j].Y - r[i].Y) + r[i].X)
                {
                    inside = !inside;
                }
            }
        }
        return inside;
    }
}
