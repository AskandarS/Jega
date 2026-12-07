using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Jega.Core;

namespace Jega.Core.Tests;

// Nothing is asserted about the registers' answers: per address the sheet and each part's status land in JEGA_LIVE_OUT
// (default: the temp folder) as site-NN-*.txt, all parts in site-parts.tsv. Needs a Datafordeler key in
// JEGA_DATAFORDELER_KEY; the key is never written.
public class SiteLiveTests
{
    private static readonly CultureInfo Danish = CultureInfo.GetCultureInfo("da-DK");

    // Public buildings only, never a private home or a client's address. What each is meant to try is after it.
    private static readonly (string Query, string Kind)[] Addresses =
    [
        ("Brøndumsvej 4, 9990 Skagen", "Skagens Museum, the test case"),
        ("Rådhuspladsen 1, 1550 København V", "Københavns Rådhus, city centre, listed"),
        ("Søren Kierkegaards Plads 1, 1221 København K", "Det Kgl. Bibliotek, harbour front"),
        ("Sølvgade 48, 1307 København K", "Statens Museum for Kunst, listed"),
        ("Vesterbrogade 3, 1620 København V", "Tivoli, many buildings, old use codes"),
        ("Prins Jørgens Gård 1, 1218 København K", "Christiansborg, Folketinget"),
        ("Bernstorffsgade 16, 1577 København V", "Københavns Hovedbanegård, station"),
        ("Arne Jacobsens Allé 12, 2300 København S", "Fields, shopping centre"),
        ("Rådhus Allé 7, 2860 Søborg", "Gladsaxe Rådhus, suburb"),
        ("Hold-An Vej 7, 2750 Ballerup", "Ballerup Rådhus, suburb"),
        ("Bygaden 2, 2630 Taastrup", "Høje-Taastrup Rådhus, suburb"),
        ("Gl. Strandvej 13, 3050 Humlebæk", "Louisiana, coast"),
        ("Kronborg 2C, 3000 Helsingør", "Kronborg, listed, letter in the number"),
        ("Frederiksborg Slot 10, 3400 Hillerød", "Frederiksborg Slot, listed"),
        ("Dyrehavevej 29, 3400 Hillerød", "Hospital, building cases likely"),
        ("Domkirkepladsen 3, 4000 Roskilde", "Roskilde Domkirke, listed"),
        ("Rådhusbuen 1, 4000 Roskilde", "Roskilde Rådhus"),
        ("Herlufsholm Allé 170, 4700 Næstved", "Herlufsholm, school, landzone?"),
        ("Stengårdsvej 8, 4791 Borre", "GeoCenter Møns Klint, Møn, coast"),
        ("Slangealleen 2, 4320 Lejre", "Sagnlandet Lejre, landzone"),
        ("Flakhaven 2, 5000 Odense C", "Odense Rådhus"),
        ("Østre Stationsvej 27, 5000 Odense C", "Odense Banegård, station"),
        ("Egeskov Gade 18, 5772 Kværndrup", "Egeskov, landzone, listed"),
        ("Statene 2, 5970 Ærøskøbing", "Ærø Kommune, island"),
        ("Rådhuspladsen 2, 8000 Aarhus C", "Aarhus Rådhus, listed"),
        ("Aros Allé 2, 8000 Aarhus C", "ARoS"),
        ("Hack Kampmanns Plads 2, 8000 Aarhus C", "Dokk1, library"),
        ("Viborgvej 2, 8000 Aarhus C", "Den Gamle By, many buildings"),
        ("Skolegyde 1, 8000 Aarhus C", "Aarhus Katedralskole, school"),
        ("Moesgård Allé 15, 8270 Højbjerg", "Moesgaard Museum, landzone"),
        ("M.P. Bruuns Gade 25, 8000 Aarhus C", "Bruuns Galleri, shopping centre"),
        ("Søtofte 10, 8305 Samsø", "Samsø Kommune, island"),
        ("Søvej 1, 8600 Silkeborg", "Silkeborg Rådhus"),
        ("Prinsens Allé 5, 8800 Viborg", "Viborg Rådhus"),
        ("Laksetorvet 1, 8900 Randers C", "Randers Rådhus"),
        ("Rådhustorvet 4, 8700 Horsens", "Horsens Rådhus"),
        ("Skolegade 1, 7100 Vejle", "Vejle Rådhus"),
        ("Akseltorv 1, 6000 Kolding", "Kolding Rådhus"),
        ("Torvegade 74, 6700 Esbjerg", "Esbjerg Rådhus"),
        ("Torvet 15, 6760 Ribe", "Ribe Domkirke, listed"),
        ("Skolevej 5, 6720 Fanø", "Fanø Kommune, island"),
        ("Fyrvej 27, 7620 Lemvig", "Bovbjerg Fyr, coast"),
        ("Hjerlhedevej 14, 7830 Vinderup", "Hjerl Hede, landzone, farm buildings"),
        ("Torvet 5, 7400 Herning", "Herning Rådhus"),
        ("Gammeltorv 2, 9000 Aalborg", "Aalborg Rådhus, listed"),
        ("Vendilavej 11, 9400 Nørresundby", "Lindholm Høje, landzone"),
        ("Willemoesvej 2, 9850 Hirtshals", "Nordsøen Oceanarium, coast"),
        ("Doktorvejen 2, 9940 Læsø", "Læsø Kommune, island"),
        ("Fyrvej 36, 9990 Skagen", "Skagen Grå Fyr, coast, dunes"),
        ("Sankt Mortensgade 29, 3700 Rønne", "Bornholms Museum, Bornholm"),
        ("Vietsvej 25, 3760 Gudhjem", "Østerlars Rundkirke, Bornholm, landzone"),
    ];

    [LiveFact("JEGA_DATAFORDELER_KEY")]
    public async Task Public_addresses_to_sheets()
    {
        var key = Environment.GetEnvironmentVariable("JEGA_DATAFORDELER_KEY")!;
        var outDir = Environment.GetEnvironmentVariable("JEGA_LIVE_OUT") is { Length: > 0 } o ? o : Path.GetTempPath();
        Directory.CreateDirectory(outDir);
        var fetcher = new SiteFetcher(key, "");
        // A reason never carries the key, but to be sure: it is taken out of everything written.
        string Safe(string? s) => Regex.Replace((s ?? "").Replace(key, "***"), @"(?i)(apiKey|token)=[^&\s""]+", "$1=***");
        var tsv = new StringBuilder("nr\tquery\tfound\tpart\tstatus\twhy\n");

        for (var i = 0; i < Addresses.Length; i++)
        {
            var (query, kind) = Addresses[i];
            var name = $"site-{i + 1:00}-{Slug(query)}";
            var report = new StringBuilder($"{query}  ({kind})\n");
            try
            {
                var hits = await fetcher.SearchAddress(query);
                // Only the address asked for (street, number and postcode), never another one the search offers instead:
                // that could be someone's home.
                var hit = hits.FirstOrDefault(h => h.Id is not null && Same(h.Text, query));
                if (hit is null)
                {
                    report.Append($"search: not found; offered {string.Join(" | ", hits.Take(3).Select(h => h.Text))}\n");
                    tsv.Append($"{i + 1}\t{query}\t\tsearch\tFailed\tnot found\n");
                    File.WriteAllText(Path.Combine(outDir, name + ".txt"), report.ToString());
                    continue;
                }
                var (text, x, y) = await fetcher.AddressPoint(hit.Id!);
                report.Append(string.Create(CultureInfo.InvariantCulture, $"found: {text} ({x:0.00}, {y:0.00}), DAR id {hit.Id}\n"));

                var address = new SiteAddress(text, x, y, null);
                var log = new List<string>();
                // The zone layer's answer kept, to show when it gives no zone.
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
                // The same with the address as it was typed here, as a project keeps a text DAR may write otherwise
                // later (a street renamed, a supplementary town name added): does the house number still come?
                var typed = Property.Fetch(fetcher.Graph, address with { Text = query });
                await Task.WhenAll(planning, extras, property, typed);
                var p = property.Result;
                report.Append($"husnummer with the typed text: {typed.Result.HouseNumber.Part.Status}"
                    + $"{(typed.Result.HouseNumber.Part.Why is { } typedWhy ? " – " + Safe(typedWhy) : "")}\n");
                tsv.Append($"{i + 1}\t{query}\t{text}\thusnummer_typed\t{typed.Result.HouseNumber.Part.Status}\t{Safe(typed.Result.HouseNumber.Part.Why)}\n");
                if (planning.Result is { IsOk: true, Value.Zone: null } && zoneAnswer is not null)
                {
                    report.Append($"zone answer: {Safe(Encoding.UTF8.GetString(zoneAnswer))}\n");
                }
                var facts = new SiteFacts(address, p.HouseNumber, planning.Result, extras.Result, p.Parcels, p.LotParcels, p.Lot, p.Ejerlav, p.Buildings, p.Cases,
                    p.Floors, p.Units, p.Ownership,
                    // Jega's own data (Load from Address) isn't fetched here: none, so their sections are left out.
                    SitePart<IReadOnlyList<SiteRoof>>.Ok([]), new SitePart<SiteTerrain>(SitePart.Ok, null), null, DateTime.UtcNow);

                var parts = new (string Part, SitePart Status)[]
                {
                    ("planer", facts.Planning.Part), ("planer_ekstra", facts.PlanExtras.Part), ("husnummer", facts.HouseNumber.Part), ("jordstykke", facts.Parcels.Part),
                    ("grund", facts.LotParcels.Part), ("matrikel", facts.Lot.Part), ("ejerlav", facts.Ejerlav.Part),
                    ("bygninger", facts.Buildings.Part), ("byggesager", facts.Cases.Part), ("etager", facts.Floors),
                    ("enheder", facts.Units.Part), ("landbrug", facts.Ownership.Agricultural.Part),
                    ("ejerlejlighed", facts.Ownership.Condominium.Part), ("fremmed_grund", facts.Ownership.ForeignGround.Part),
                    ("bfe", facts.Ownership.Bfe.Part), ("ejerforhold", facts.Ownership.Owners.Part),
                };
                foreach (var (part, status) in parts)
                {
                    report.Append($"{part}: {status.Status}{(status.Why is { } why ? " – " + Safe(why) : "")}\n");
                    tsv.Append($"{i + 1}\t{query}\t{text}\t{part}\t{status.Status}\t{Safe(status.Why)}\n");
                }
                foreach (var line in log)
                {
                    report.Append($"log: {Safe(line)}\n");
                }

                var sheet = SiteSheetBuilder.Build(facts, BbrCodes.Text, Danish);
                report.Append('\n').Append(Safe(PlainText(sheet)));
            }
            catch (FetchException e)
            {
                report.Append($"search: {Safe(e.Message)}\n");
                tsv.Append($"{i + 1}\t{query}\t\tsearch\tFailed\t{Safe(e.Message)}\n");
            }
            File.WriteAllText(Path.Combine(outDir, name + ".txt"), report.ToString());
        }
        File.WriteAllText(Path.Combine(outDir, "site-parts.tsv"), tsv.ToString());
    }

    // The whole sheet as text: what Kopiér writes (SiteSheetText.Plain), with every section after it.
    private static string PlainText(SiteSheet sheet) => SiteSheetText.Plain("", sheet, DateTime.UtcNow, Danish, details: true);

    // The hit for the query: the same street and number and the same postcode, spaces, case, dots and Allé/Alle aside
    // (DAR writes "Rådhus Alle", "Gl Strandvej", and a supplementary town name between them: "Bygaden 2, Høje Taastrup").
    private static bool Same(string hit, string query)
    {
        static string Norm(string s) => Regex.Replace(s.ToLowerInvariant().Replace("allé", "alle"), @"[\s.\-]+", "");
        static string Postcode(string s) => Regex.Match(s, @"\b\d{4}\b(?!.*\b\d{4}\b)").Value;
        return Norm(hit.Split(',')[0]) == Norm(query.Split(',')[0]) && Postcode(hit) == Postcode(query);
    }

    private static string Slug(string s) => Regex.Replace(s.Split(',')[0].ToLowerInvariant(), @"[^a-z0-9æøå]+", "-").Trim('-');
}
