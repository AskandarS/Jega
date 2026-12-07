using System.Text.Json;
using System.Text.RegularExpressions;
using Jega.Core;

namespace Jega.Core.Tests;

// The rows are made up here, at "Testvej 13, 9999 Testby"; the only recorded answers are the public Skagens Museum's.
public class PropertyTests
{
    private static JsonElement Node(string json) => JsonDocument.Parse(json).RootElement;

    private static List<JsonElement> Nodes(string json) => [.. JsonDocument.Parse(json).RootElement.EnumerateArray()];

    // A semi-detached house of 1825 with a garage built in.
    private const string SemiDetached = """
        { "byg007Bygningsnummer": 2, "byg021BygningensAnvendelse": "132", "byg026Opfoerelsesaar": 1825, "byg027OmTilbygningsaar": null,
          "byg032YdervaeggensMateriale": "4", "byg033Tagdaekningsmateriale": "5", "byg036AsbestholdigtMateriale": "2",
          "byg038SamletBygningsareal": 224, "byg041BebyggetAreal": 224, "byg042ArealIndbyggetGarage": 18, "byg043ArealIndbyggetCarport": null,
          "byg044ArealIndbyggetUdhus": null, "byg049ArealAfOverdaekketAreal": 6, "byg054AntalEtager": 1, "byg055AfvigendeEtager": "11",
          "byg056Varmeinstallation": "1", "byg057Opvarmningsmiddel": null, "byg070Fredning": "8", "byg071BevaringsvaerdighedReference": null,
          "jordstykke": 123 }
        """;

    // ── The rows ────────────────────────────────────────────────────────────

    [Fact]
    public void A_parcel_in_both_versions_counts_once_the_gaeldende_figures_marked_provisional()
    {
        // As Matriklen answered live: the same id twice, 855 m² gældende and 65 m² foreløbig; and a second parcel.
        var lot = PropertyRows.Lot(Nodes("""
            [{ "id_lokalId": "1286954", "matrikelnummer": "12y", "registreretAreal": 65, "status": "Foreløbig" },
             { "id_lokalId": "1286954", "matrikelnummer": "12y", "registreretAreal": 855, "status": "Gældende" },
             { "id_lokalId": "77", "matrikelnummer": "12z", "registreretAreal": 100, "status": "Gældende" }]
            """));
        Assert.Equal(["12y", "12z"], lot.Parcels.Select(p => p.Number));
        Assert.Equal(955.0, lot.AreaM2);
        Assert.Equal([true, false], lot.Parcels.Select(p => p.Provisional));
    }

    [Fact]
    public void A_parcel_with_only_a_provisional_version_keeps_it() =>
        Assert.Equal(65.0, PropertyRows.Lot(Nodes("""[{ "id_lokalId": "n", "registreretAreal": 65, "status": "Foreløbig" }]""")).AreaM2);

    [Fact]
    public void Water_drainage_and_notes_from_the_node()
    {
        var b = PropertyRows.BuildingFromNode(Node("""{ "id_lokalId": "x", "byg030Vandforsyning": "1", "byg031Afloebsforhold": "30", "byg500Notatlinjer": "  Kælder ikke godkendt.  " }"""));
        Assert.Equal(1, b.WaterSupply);
        Assert.Equal(30, b.Drainage);
        Assert.Equal("Kælder ikke godkendt.", b.Notes);
        var none = PropertyRows.BuildingFromNode(Node("""{ "id_lokalId": "y", "byg500Notatlinjer": " " }"""));
        Assert.Null(none.Notes);
        Assert.Null(none.Drainage);
    }

    [Theory]
    [InlineData("Foreløbig", true)]
    [InlineData("Gældende", false)]
    [InlineData(null, false)]
    public void Provisional_only_when_Matriklen_says_foreløbig(string? status, bool provisional) =>
        Assert.Equal(provisional, PropertyRows.ParcelFromNode(Node(status == null ? """{ "id_lokalId": "p" }""" : $$"""{ "id_lokalId": "p", "status": "{{status}}" }""")).Provisional);

    [Fact]
    public void Owner_codes_each_once_none_set_none() =>
        Assert.Equal([10, 50], PropertyRows.OwnerCodes(Nodes("""[{ "ejendommensEjerforholdskode": "10" }, { "ejendommensEjerforholdskode": "50" }, { "ejendommensEjerforholdskode": "10" }, { "ejendommensEjerforholdskode": null }]""")));

    [Fact]
    public void Node_mapped_to_the_fact_sheet()
    {
        var b = PropertyRows.BuildingFromNode(Node(SemiDetached));
        Assert.Equal((2, 132, 4, 5, 2, 8, 18.0, 11, false),
            (b.Number, b.UseCode, b.WallMaterial, b.RoofMaterial, b.Asbestos, b.Listed, b.IntegratedGarageM2, b.DeviatingFloors, b.ConservationRef));
        Assert.Equal((1825, (int?)null, 224.0, 224.0, 1, 6.0, 1, (int?)null), (b.YearBuilt, b.YearExtended, b.FloorAreaM2, b.BuiltAreaM2, b.Storeys,
            b.CoveredAreaM2, b.Heating, b.HeatingFuel));
        Assert.Equal("123", b.ParcelId);
        // The floors are WithFloors's: unknown until then.
        Assert.Null(b.AtticM2);
    }

    [Fact]
    public void Missing_new_fields_map_to_null()
    {
        var b = PropertyRows.BuildingFromNode(Node("""{ "byg021BygningensAnvendelse": 120, "byg038SamletBygningsareal": 100, "byg041BebyggetAreal": 100 }"""));
        Assert.Null(b.Listed);
        Assert.Null(b.Status);
        Assert.Equal(120, b.UseCode);
    }

    [Fact]
    public void Status_and_id_kept_from_the_node()
    {
        var node = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(SemiDetached)!;
        node["status"] = Node("\"6\"");
        node["id_lokalId"] = Node("\"abc\"");
        var b = PropertyRows.BuildingFromNode(Node(JsonSerializer.Serialize(node)));
        Assert.Equal(6, b.Status);
        Assert.Equal("abc", b.Id);
    }

    [Fact]
    public void Floor_area_is_byg038_alone_never_the_built_area_in_its_place()
    {
        // A garage: BBR has its built area, no floor area.
        var b = PropertyRows.BuildingFromNode(Node("""{ "id_lokalId": "g", "byg021BygningensAnvendelse": "910", "byg041BebyggetAreal": 22 }"""));
        Assert.Null(b.FloorAreaM2);
        Assert.Equal(22.0, b.BuiltAreaM2);
    }

    [Fact]
    public void A_set_FBB_reference_is_said_an_empty_one_isn_t()
    {
        Assert.True(PropertyRows.BuildingFromNode(Node("""{ "id_lokalId": "a", "byg071BevaringsvaerdighedReference": "8f2c" }""")).ConservationRef);
        Assert.False(PropertyRows.BuildingFromNode(Node("""{ "id_lokalId": "a", "byg071BevaringsvaerdighedReference": "" }""")).ConservationRef);
    }

    [Fact]
    public void Only_standing_statuses_are_kept_and_the_left_out_list_never_drops_a_standing_one()
    {
        Assert.Equal([6, 3], Property.Standing);
        Assert.Empty(Property.NotStanding.Intersect(Property.Standing));
    }

    [Fact]
    public void Standing_buildings_in_number_order_without_the_case_data_and_an_unknown_status_kept_and_logged()
    {
        static SiteBuilding B(string id, int? number, int? status, int use = 120)
        {
            var nr = number?.ToString() ?? "null";
            var st = status is null ? "null" : $"\"{status}\"";
            return PropertyRows.BuildingFromNode(Node($$"""{ "id_lokalId": "{{id}}", "byg007Bygningsnummer": {{nr}}, "status": {{st}}, "byg021BygningensAnvendelse": "{{use}}" }"""));
        }
        var log = new List<string>();
        var kept = PropertyRows.StandingBuildings(
            [B("none", null, 6), B("three", 3, 3), B("demolished", 1, 9), B("one", 1, 6), B("case", 1, 3), B("odd", 2, 7), B("shelved", 4, 14),
             B("garage", 1, 6, 910), B("nostatus", 5, null)],
            ["case"], log.Add);
        Assert.Equal(["one", "garage", "odd", "three", "nostatus", "none"], kept.Select(b => b.Id));
        Assert.Equal("BBR building odd has unknown status 7: kept, check Property.NotStanding", Assert.Single(log));
    }

    [Fact]
    public void Distinct_unique_non_empty_strings()
    {
        Assert.Equal(["1", "2"], PropertyRows.Distinct(Nodes("""[{ "j": 1 }, { "j": "1" }, { "j": null }, { "j": "" }, {}, { "j": 2 }]"""), "j"));
    }

    [Fact]
    public void Cadastre_two_parcels_added_up_protection_only_whole_when_on_both()
    {
        var lot = PropertyRows.Lot(Nodes("""
            [{ "id_lokalId": "p1", "matrikelnummer": "5a", "registreretAreal": 500, "vejareal": 0, "ejerlavLokalId": 7, "samletFastEjendomLokalId": 9,
               "fredskov_omfang": "Hel", "fredskov_areal": 500 },
             { "id_lokalId": "p2", "matrikelnummer": "5b", "registreretAreal": 300, "vejareal": 20, "ejerlavLokalId": 7, "samletFastEjendomLokalId": 9 }]
            """));
        Assert.Equal(["5a", "5b"], lot.Parcels.Select(p => p.Number));
        Assert.Equal((800.0, 20.0), (lot.AreaM2, lot.RoadAreaM2));
        Assert.Equal(new SiteProtection(SiteProtectionKind.ProtectedForest, SiteExtent.Part, 500), Assert.Single(lot.Protections));
        Assert.Equal("7", PropertyRows.EjerlavId(lot));
        Assert.Equal(["9"], PropertyRows.PropertyIds(lot));
        // The parcel keeps its own: wholly covered.
        Assert.Equal(SiteExtent.Whole, Assert.Single(lot.Parcels[0].Protections).Extent);
    }

    [Fact]
    public void Cadastre_whole_when_every_parcel_is_wholly_covered_and_each_kind_apart()
    {
        var lot = PropertyRows.Lot(Nodes("""
            [{ "id_lokalId": "p1", "matrikelnummer": "318u", "registreretAreal": 160, "strandbeskyttelse_omfang": "Delvis", "strandbeskyttelse_areal": 48,
               "klitfredning_omfang": "Hel", "klitfredning_areal": 160 },
             { "id_lokalId": "p2", "matrikelnummer": "318v", "registreretAreal": 48, "klitfredning_omfang": "Hel", "klitfredning_areal": 48 }]
            """));
        Assert.Equal([
            new SiteProtection(SiteProtectionKind.BeachProtection, SiteExtent.Part, 48),
            new SiteProtection(SiteProtectionKind.DuneProtection, SiteExtent.Whole, 208)], lot.Protections);
        Assert.Equal(0, lot.RoadAreaM2);
    }

    [Fact]
    public void Cadastre_none_found_is_a_lot_without_parcels_and_an_area_missing_is_never_0()
    {
        var none = PropertyRows.Lot([]);
        Assert.Empty(none.Parcels);
        Assert.Null(none.AreaM2);
        Assert.Null(PropertyRows.EjerlavId(none));
        Assert.Null(PropertyRows.Lot(Nodes("""[{ "id_lokalId": "p1", "registreretAreal": 500 }, { "id_lokalId": "p2" }]""")).AreaM2);
    }

    [Fact]
    public void Floors_attic_and_basement_added_per_building_unknown_when_they_couldn_t_be_had()
    {
        var b = PropertyRows.BuildingFromNode(Node("""{ "id_lokalId": "h" }"""));
        var floors = Nodes("""
            [{ "bygning": "h", "eta025Etagetype": "0", "eta020SamletArealAfEtage": 120 },
             { "bygning": "h", "eta025Etagetype": "1", "eta021ArealAfUdnyttetDelAfTagetage": 76 },
             { "bygning": "h", "eta025Etagetype": "2", "eta020SamletArealAfEtage": 60, "eta022Kaelderareal": 20 },
             { "bygning": "other", "eta025Etagetype": "1", "eta021ArealAfUdnyttetDelAfTagetage": 999 }]
            """);
        var with = PropertyRows.WithFloors(b, floors);
        Assert.Equal((76.0, 60.0, 20.0), (with.AtticM2, with.BasementM2, with.BasementDeepM2));
        // None registered: 0, known.
        Assert.Equal((0.0, 0.0, 0.0), (PropertyRows.WithFloors(b, []).AtticM2, PropertyRows.WithFloors(b, []).BasementM2, PropertyRows.WithFloors(b, []).BasementDeepM2));
        Assert.Equal(0.0, with.NegativeFloorsM2);
        var unknown = PropertyRows.WithFloors(with, null);
        Assert.Equal(((double?)null, (double?)null, (double?)null, (double?)null, (double?)null),
            (unknown.AtticM2, unknown.BasementM2, unknown.BasementDeepM2, unknown.NegativeFloorsM2, unknown.BasementUnknownM2));
    }

    // Per basement row: eta022 missing is unknown height, never "no low part"; eta022 above the row is the whole row low.
    [Fact]
    public void Basement_rows_without_eta022_are_unknown_each_row_on_its_own()
    {
        var b = PropertyRows.BuildingFromNode(Node("""{ "id_lokalId": "h" }"""));
        var floors = Nodes("""
            [{ "bygning": "h", "eta025Etagetype": "2", "eta020SamletArealAfEtage": 1318, "eta022Kaelderareal": 100 },
             { "bygning": "h", "eta025Etagetype": "2", "eta020SamletArealAfEtage": 564, "eta022Kaelderareal": 600 },
             { "bygning": "h", "eta025Etagetype": "2", "eta020SamletArealAfEtage": 433 }]
            """);
        var with = PropertyRows.WithFloors(b, floors);
        Assert.Equal((2315.0, 664.0, 433.0), (with.BasementM2, with.BasementDeepM2, with.BasementUnknownM2));
        Assert.Equal((1218.0, 664.0, 433.0), BuildingRight.Basement(with));
        Assert.Equal(0.0, PropertyRows.WithFloors(b, []).BasementUnknownM2);
    }

    // Skagens Museum's building 7 has attics of +20 and −19 m²: 20 m² counted and the 19 m² said, never 1 m².
    [Fact]
    public void A_negative_floor_area_counts_0_and_is_said()
    {
        var b = PropertyRows.BuildingFromNode(Node("""{ "id_lokalId": "h" }"""));
        var floors = Nodes("""
            [{ "bygning": "h", "eta025Etagetype": "1", "eta020SamletArealAfEtage": 20, "eta021ArealAfUdnyttetDelAfTagetage": 20 },
             { "bygning": "h", "eta025Etagetype": "1", "eta020SamletArealAfEtage": -19, "eta021ArealAfUdnyttetDelAfTagetage": -19 },
             { "bygning": "h", "eta025Etagetype": "2", "eta020SamletArealAfEtage": 60, "eta022Kaelderareal": -5 }]
            """);
        var with = PropertyRows.WithFloors(b, floors);
        Assert.Equal((20.0, 60.0, 0.0, 24.0), (with.AtticM2, with.BasementM2, with.BasementDeepM2, with.NegativeFloorsM2));
    }

    [Fact]
    public void Units_counted_and_dwellings_are_1xx_or_510()
    {
        var units = PropertyRows.Units(Nodes("""
            [{ "enh020EnhedensAnvendelse": "120" }, { "enh020EnhedensAnvendelse": "199" }, { "enh020EnhedensAnvendelse": "510" },
             { "enh020EnhedensAnvendelse": "910" }, { "enh020EnhedensAnvendelse": null }, { "enh020EnhedensAnvendelse": "200" }]
            """));
        Assert.Equal(new SiteUnits(6, 3), units);
    }

    [Theory]
    [InlineData("2026-05-27T22:00:00.000000Z", "2026-05-28")]
    [InlineData("2026-01-14T23:00:00Z", "2026-01-15")]
    [InlineData("2026-05-28", "2026-05-28")]
    public void BBR_s_UTC_midnight_is_the_Danish_date(string iso, string date)
    {
        Assert.Equal(DateOnly.Parse(date, System.Globalization.CultureInfo.InvariantCulture), PropertyRows.DanishDate(iso));
    }

    [Fact]
    public void No_date_is_null_and_one_that_can_t_be_read_is_an_error_not_a_guess()
    {
        Assert.Null(PropertyRows.DanishDate(null));
        Assert.Null(PropertyRows.DanishDate(""));
        Assert.Throws<FormatException>(() => PropertyRows.DanishDate("i går"));
    }

    [Fact]
    public void The_house_number_is_the_one_with_the_address_s_text_never_the_nearest()
    {
        var numbers = Nodes("""
            [{ "id_lokalId": "h4", "adgangsadressebetegnelse": "Testvej 4, 9990 Skagen" },
             { "id_lokalId": "h4a", "adgangsadressebetegnelse": "Testvej 4A, 9990 Skagen" }]
            """);
        Assert.Equal("h4a", PropertyRows.HouseNumberAt(numbers, " Testvej 4A, 9990 Skagen")?.GetProperty("id_lokalId").GetString());
        Assert.Null(PropertyRows.HouseNumberAt(numbers, "Testvej 6, 9990 Skagen"));
        Assert.Null(PropertyRows.HouseNumberAt([], "Testvej 4, 9990 Skagen"));
    }

    [Fact]
    public void The_point_decides_and_the_text_only_chooses_among_several()
    {
        // One house number at the point: it, though DAR writes the street otherwise now than when the address was loaded.
        var one = Nodes("""[{ "id_lokalId": "h7", "adgangsadressebetegnelse": "Rådhus Alle 7, 2860 Søborg" }]""");
        Assert.Equal("h7", PropertyRows.HouseNumberAt(one, "Rådhus Allé 7, 2860 Søborg")?.GetProperty("id_lokalId").GetString());
        // Several: by the text, loosely (case, spaces, dots, Allé), then by street and number alone (a town name added).
        var two = Nodes("""
            [{ "id_lokalId": "h2", "adgangsadressebetegnelse": "Gl Testvej 2, Testrup, 9999 Testby" },
             { "id_lokalId": "h2a", "adgangsadressebetegnelse": "Gl Testvej 2A, Testrup, 9999 Testby" }]
            """);
        Assert.Equal("h2a", PropertyRows.HouseNumberAt(two, "Gl. Testvej 2 A, Testrup, 9999 Testby")?.GetProperty("id_lokalId").GetString());
        Assert.Equal("h2", PropertyRows.HouseNumberAt(two, "Gl. Testvej 2, 9999 Testby")?.GetProperty("id_lokalId").GetString());
        Assert.Null(PropertyRows.HouseNumberAt(two, "Gl. Testvej 4, 9999 Testby"));
    }

    [Fact]
    public async Task One_house_number_at_the_point_with_another_text_is_taken_and_logged()
    {
        var graph = House();
        graph.Answers["DAR_Husnummer"] = """[{ "id_lokalId": "hn13", "adgangsadressebetegnelse": "Testvej 13, Testrup, 9999 Testby", "jordstykke": "p1" }]""";
        var log = new List<string>();
        var facts = await Property.Fetch(graph.Ask, Address, log.Add);
        Assert.Equal("hn13", facts.HouseNumber.Value);
        Assert.True(facts.Lot.IsOk);
        Assert.Contains("Testvej 13, Testrup, 9999 Testby", Assert.Single(log));
    }

    [Fact]
    public async Task No_house_number_at_the_point_said_so()
    {
        var graph = House();
        graph.Answers["DAR_Adressepunkt"] = "[]";
        var facts = await Property.Fetch(graph.Ask, Address);
        Assert.Equal(SitePartStatus.Failed, facts.HouseNumber.Part.Status);
        // Not an answer Jega can't read: there is none to find.
        Assert.DoesNotContain("Jega", facts.HouseNumber.Part.Why);
        Assert.Contains("Testvej 13", facts.HouseNumber.Part.Why);
    }

    // ── The building cases ──────────────────────────────────────────────────

    // bdb4: the registered house, 117 m²; 0b6f: its version in the open case, 103 m², under construction; e4b6: its
    // version in a shelved case; f00d: a finished new carport, its own stamdata.
    private const string CaseBuildings = """
        [{ "id_lokalId": "bdb4", "byg007Bygningsnummer": 1, "status": "6", "byg021BygningensAnvendelse": "120", "byg038SamletBygningsareal": 117 },
         { "id_lokalId": "0b6f", "byg007Bygningsnummer": 1, "status": "3", "byg021BygningensAnvendelse": "120", "byg038SamletBygningsareal": 103 },
         { "id_lokalId": "e4b6", "byg007Bygningsnummer": 1, "status": "14", "byg021BygningensAnvendelse": "120", "byg038SamletBygningsareal": 103 },
         { "id_lokalId": "f00d", "byg007Bygningsnummer": 3, "status": "6", "byg021BygningensAnvendelse": "920", "byg041BebyggetAreal": 20 }]
        """;

    private const string CaseLevels = """
        [{ "byggesag": "sagA", "sagsdataBygning": "0b6f", "stamdataBygning": "bdb4" },
         { "byggesag": "sagB", "sagsdataBygning": "e4b6", "stamdataBygning": "bdb4" },
         { "byggesag": "sagC", "sagsdataBygning": "f00d", "stamdataBygning": "f00d" },
         { "byggesag": null, "sagsdataBygning": "f00d", "stamdataBygning": "f00d" }]
        """;

    private const string Cases = """
        [{ "id_lokalId": "sagA", "sag001Byggesagsnummer": "S2026-0001", "sag003Byggetilladelsesdato": "2026-05-27T22:00:00.000000Z",
           "sag005Paabegyndelsesdato": null, "sag010FuldfoerelseAfByggeri": null, "sag012Byggesagskode": "3", "status": "5" },
         { "id_lokalId": "sagB", "sag001Byggesagsnummer": "S2024-0002", "sag012Byggesagskode": "3", "status": "14" },
         { "id_lokalId": "sagC", "sag001Byggesagsnummer": "S2020-0003", "sag010FuldfoerelseAfByggeri": "2021-01-01T00:00:00Z", "status": "9" }]
        """;

    [Fact]
    public void The_future_version_of_a_registered_building_is_case_data_a_finished_new_building_is_not()
    {
        var all = Nodes(CaseBuildings).Select(PropertyRows.BuildingFromNode).ToList();
        var found = PropertyRows.OpenCases(Nodes(CaseLevels), Nodes(Cases), all);
        Assert.Equal(["0b6f", "e4b6"], found.CaseRows);
    }

    [Fact]
    public void Only_the_open_case_with_the_Danish_date()
    {
        var all = Nodes(CaseBuildings).Select(PropertyRows.BuildingFromNode).ToList();
        var open = Assert.Single(PropertyRows.OpenCases(Nodes(CaseLevels), Nodes(Cases), all).Open);
        Assert.Equal(("S2026-0001", (int?)3, (DateOnly?)new DateOnly(2026, 5, 28), (DateOnly?)null), (open.Number, open.Code, open.Permit, open.Started));
        var change = Assert.Single(open.Changes);
        Assert.Equal(("bdb4", "0b6f", 103.0), (change.ExistingId, change.New?.Id, change.New?.FloorAreaM2));
    }

    [Fact]
    public void A_case_for_a_new_building_has_no_existing_one_and_a_row_not_among_the_buildings_no_new_version()
    {
        var found = PropertyRows.OpenCases(
            Nodes("""[{ "byggesag": "s", "sagsdataBygning": "new", "stamdataBygning": "new" }, { "byggesag": "s", "sagsdataBygning": "gone", "stamdataBygning": "bdb4" }]"""),
            Nodes("""[{ "id_lokalId": "s", "sag001Byggesagsnummer": "S1", "sag012Byggesagskode": "1", "status": "5" }]"""),
            [PropertyRows.BuildingFromNode(Node("""{ "id_lokalId": "new", "status": "3" }"""))]);
        var open = Assert.Single(found.Open);
        Assert.Equal([("new", (string?)null), ((string?)null, "bdb4")], open.Changes.Select(c => (c.New?.Id, c.ExistingId)));
        // "gone" isn't among the rows: its status unknown, so it is case data; "new" is its own stamdata.
        Assert.Equal(["gone"], found.CaseRows);
    }

    // ── The whole fetch, against a fake GraphQL ────────────────────────────

    // Answers all of an entity's nodes whatever the query's filter, unless $Filter is given: then only those it keeps.
    private sealed class FakeGraph
    {
        public Dictionary<string, string> Answers { get; } = [];

        public Dictionary<string, string> Failures { get; } = [];

        public List<(string Service, string Entity, string Query)> Queries { get; } = [];

        public Func<string, string, List<JsonElement>, List<JsonElement>>? Filter { get; init; }

        public Task<JsonElement> Ask(string service, string query, string what, CancellationToken ct)
        {
            var entity = Regex.Match(query, @"^\{ (\w+)\(").Groups[1].Value;
            lock (Queries)
            {
                Queries.Add((service, entity, query));
            }
            Assert.Equal(Datafordeler.What(entity), what);
            if (Failures.TryGetValue(entity, out var why))
            {
                throw new FetchException(why);
            }
            var nodes = Nodes(Answers.GetValueOrDefault(entity, "[]"));
            if (Filter is not null)
            {
                nodes = Filter(entity, query, nodes);
            }
            var data = $$"""{ "{{entity}}": { "pageInfo": { "hasNextPage": false, "endCursor": null }, "nodes": [{{string.Join(",", nodes.Select(n => n.GetRawText()))}}] } }""";
            return Task.FromResult(Node(data));
        }
    }

    private static readonly SiteAddress Address = new("Testvej 13, 9999 Testby", 550_000, 6_300_000, "0851");

    // A house on its own parcel (p1) whose grund has a second one (p2): the house with an open case (as above), a
    // carport and a demolished shed; a unit in the house, one an ejerlejlighed; a farm note on the property.
    private static FakeGraph House() => new()
    {
        Answers =
        {
            ["DAR_Adressepunkt"] = """[{ "id_lokalId": "ap1" }, { "id_lokalId": "ap2" }]""",
            ["DAR_Husnummer"] = """
                [{ "id_lokalId": "hn13", "adgangsadressebetegnelse": "Testvej 13, 9999 Testby", "jordstykke": "p1" },
                 { "id_lokalId": "hn15", "adgangsadressebetegnelse": "Testvej 15, 9999 Testby", "jordstykke": "p9" }]
                """,
            ["BBR_GrundJordstykke"] = """[{ "grund": "g1", "jordstykke": "p1" }, { "grund": "g1", "jordstykke": "p2" }]""",
            ["MAT_Jordstykke"] = """
                [{ "id_lokalId": "p1", "matrikelnummer": "12a", "registreretAreal": 700, "vejareal": 0, "ejerlavLokalId": "e1", "samletFastEjendomLokalId": "sfe1" },
                 { "id_lokalId": "p2", "matrikelnummer": "12b", "registreretAreal": 100, "vejareal": 0, "ejerlavLokalId": "e1", "samletFastEjendomLokalId": "sfe1" }]
                """,
            ["MAT_Ejerlav"] = """[{ "ejerlavsnavn": "Testby By, Testby" }]""",
            ["MAT_SamletFastEjendom"] = """[{ "landbrugsnotering": "Landbrug" }]""",
            ["BBR_Bygning"] = """
                [{ "id_lokalId": "bdb4", "byg007Bygningsnummer": 1, "status": "6", "byg021BygningensAnvendelse": "120", "byg038SamletBygningsareal": 117, "jordstykke": "p1" },
                 { "id_lokalId": "0b6f", "byg007Bygningsnummer": 1, "status": "3", "byg021BygningensAnvendelse": "120", "byg038SamletBygningsareal": 103, "jordstykke": "p1" },
                 { "id_lokalId": "f00d", "byg007Bygningsnummer": 2, "status": "6", "byg021BygningensAnvendelse": "920", "byg041BebyggetAreal": 20, "jordstykke": "p2" },
                 { "id_lokalId": "dead", "byg007Bygningsnummer": 3, "status": "9", "byg021BygningensAnvendelse": "930", "jordstykke": "p2" }]
                """,
            ["BBR_Sagsniveau"] = """[{ "byggesag": "sagA", "sagsdataBygning": "0b6f", "stamdataBygning": "bdb4" }]""",
            ["BBR_BBRSag"] = """
                [{ "id_lokalId": "sagA", "sag001Byggesagsnummer": "S2026-0001", "sag003Byggetilladelsesdato": "2026-05-27T22:00:00.000000Z",
                   "sag012Byggesagskode": "3", "status": "5" }]
                """,
            ["BBR_Etage"] = """
                [{ "bygning": "bdb4", "eta025Etagetype": "1", "eta021ArealAfUdnyttetDelAfTagetage": 40 },
                 { "bygning": "0b6f", "eta025Etagetype": "1", "eta021ArealAfUdnyttetDelAfTagetage": 30 }]
                """,
            ["BBR_Enhed"] = """[{ "id_lokalId": "u1", "enh020EnhedensAnvendelse": "120" }, { "id_lokalId": "u2", "enh020EnhedensAnvendelse": "120" }]""",
            ["BBR_EnhedEjendomsrelation"] = """[{ "ejerlejlighed": null }, { "ejerlejlighed": "ejl1" }]""",
            ["BBR_BygningEjendomsrelation"] = """[]""",
        },
    };

    [Fact]
    public async Task Every_part_from_the_house_number_to_the_ownership()
    {
        var graph = House();
        var log = new List<string>();
        var facts = await Property.Fetch(graph.Ask, Address, log.Add);

        Assert.Equal("hn13", facts.HouseNumber.Value);
        Assert.Equal(["p1"], facts.Parcels.Value!);
        Assert.Equal(["p2"], facts.LotParcels.Value!);
        Assert.Equal(["12a", "12b"], facts.Lot.Value!.Parcels.Select(p => p.Number));
        Assert.Equal(800.0, facts.Lot.Value.AreaM2);
        Assert.Equal("Testby By, Testby", facts.Ejerlav.Value);

        // The case's version and the demolished shed left out; in number order; the floors on them.
        var buildings = facts.Buildings.Value!;
        Assert.Equal(["bdb4", "f00d"], buildings.Select(b => b.Id));
        Assert.Equal(40.0, buildings[0].AtticM2);
        Assert.Equal(0.0, buildings[1].AtticM2);
        var open = Assert.Single(facts.Cases.Value!);
        Assert.Equal(("S2026-0001", new DateOnly(2026, 5, 28)), (open.Number, open.Permit!.Value));
        // The case's new version has its floors too.
        Assert.Equal(30.0, Assert.Single(open.Changes).New!.AtticM2);
        Assert.True(facts.Floors.IsOk);
        Assert.Equal(new SiteUnits(2, 2), facts.Units.Value);
        Assert.Equal("Landbrug", facts.Ownership.Agricultural.Value);
        Assert.True(facts.Ownership.Condominium.Value);
        Assert.False(facts.Ownership.ForeignGround.Value);
        Assert.Empty(log);

        // Each register on its own service, every query at a point in time; the house number's buildings asked too.
        Assert.All(graph.Queries, q => Assert.Equal(q.Entity[..3] switch { "DAR" => "DAR/v3", "BBR" => "BBR/v3", _ => "MAT/v2" }, q.Service));
        Assert.All(graph.Queries, q => Assert.Matches(@"virkningstid: ""\d{4}-\d\d-\d\dT\d\d:\d\d:\d\dZ"", registreringstid: """, q.Query));
        Assert.Contains(graph.Queries, q => q.Entity == "BBR_Bygning" && q.Query.Contains("husnummer: { eq: \"hn13\" }"));
        Assert.Contains(graph.Queries, q => q.Entity == "BBR_Bygning" && q.Query.Contains("jordstykke: { in: [\"p1\",\"p2\"] }"));
        Assert.Contains(graph.Queries, q => q.Entity == "DAR_Husnummer" && q.Query.Contains("adgangspunkt: { in: [\"ap1\",\"ap2\"] }, status: { eq: \"3\" }"));
        // The units and their ejerlejlighed ask only by the standing buildings, not the case's version.
        Assert.Contains(graph.Queries, q => q.Entity == "BBR_Enhed" && q.Query.Contains("bygning: { in: [\"bdb4\",\"f00d\"] }"));
        Assert.Contains(graph.Queries, q => q.Entity == "BBR_Etage" && q.Query.Contains("bygning: { in: [\"bdb4\",\"f00d\",\"0b6f\"] }"));
    }

    // A lot without an address, picked by its matrikelnummer (CadastreSearch): no house number at the point,
    // the parcel under it the anchor; the house number Ok with none, the buildings by the parcels alone.
    [Fact]
    public async Task No_house_number_at_the_point_the_parcel_under_it_is_the_lot()
    {
        var graph = House();
        graph.Answers["DAR_Adressepunkt"] = "[]";
        var log = new List<string>();
        var asked = new List<(double, double)>();
        Task<string?> ParcelAt(double x, double y, CancellationToken ct)
        {
            asked.Add((x, y));
            return Task.FromResult<string?>("p1");
        }
        var facts = await Property.Fetch(graph.Ask, Address with { Text = "matr. 12a, Testby By, Testby" }, log.Add, default, ParcelAt);

        Assert.Equal([(550_000.0, 6_300_000.0)], asked);
        Assert.True(facts.HouseNumber.IsOk);
        Assert.Null(facts.HouseNumber.Value);
        Assert.Equal(["p1"], facts.Parcels.Value!);
        Assert.Equal(["12a", "12b"], facts.Lot.Value!.Parcels.Select(p => p.Number));
        Assert.True(facts.Buildings.IsOk);
        Assert.DoesNotContain(graph.Queries, q => q.Entity == "BBR_Bygning" && q.Query.Contains("husnummer"));
        Assert.Contains(log, l => l.Contains("the parcel under it (p1) is the lot"));
    }

    [Fact]
    public async Task No_house_number_and_no_parcel_lookup_fails_as_before()
    {
        var graph = House();
        graph.Answers["DAR_Adressepunkt"] = "[]";
        var facts = await Property.Fetch(graph.Ask, Address);
        Assert.Equal(SitePartStatus.Failed, facts.HouseNumber.Part.Status);
        Assert.Equal(SitePartStatus.Skipped, facts.Buildings.Part.Status);
    }

    [Fact]
    public async Task BFE_with_the_landbrugsnotering_then_the_owner_kind_by_BFE_as_a_number()
    {
        var graph = House();
        graph.Answers["MAT_SamletFastEjendom"] = """[{ "landbrugsnotering": null, "BFEnummer": 1234567 }]""";
        graph.Answers["BBR_Ejendomsrelation"] = """[{ "ejendommensEjerforholdskode": "50" }, { "ejendommensEjerforholdskode": "50" }]""";
        var facts = await Property.Fetch(graph.Ask, Address);

        Assert.Equal(["1234567"], facts.Ownership.Bfe.Value!);
        Assert.Equal([50], facts.Ownership.Owners.Value!);
        Assert.Equal("", facts.Ownership.Agricultural.Value);
        // One query for both MAT fields; BBR's bfeNummer is a Long: unquoted.
        Assert.Single(graph.Queries, q => q.Entity == "MAT_SamletFastEjendom" && q.Query.Contains("landbrugsnotering BFEnummer"));
        Assert.Contains(graph.Queries, q => q.Entity == "BBR_Ejendomsrelation" && q.Query.Contains("bfeNummer: { in: [1234567] }"));
    }

    [Fact]
    public async Task Matriklens_property_down_bfe_failed_owner_skipped_with_its_why()
    {
        var graph = House();
        graph.Failures["MAT_SamletFastEjendom"] = "Datafordeleren MAT_SamletFastEjendom: HTTP 503.";
        var facts = await Property.Fetch(graph.Ask, Address);

        Assert.Equal(SitePartStatus.Failed, facts.Ownership.Bfe.Part.Status);
        Assert.Equal(SitePart.Skipped(facts.Ownership.Bfe.Part), facts.Ownership.Owners.Part);
        Assert.DoesNotContain(graph.Queries, q => q.Entity == "BBR_Ejendomsrelation");
    }

    [Fact]
    public async Task An_address_text_no_house_number_at_the_point_has_fails_and_nothing_else_is_asked()
    {
        var graph = House();
        var facts = await Property.Fetch(graph.Ask, Address with { Text = "Testvej 17, 9999 Testby" });
        Assert.Equal(SitePartStatus.Failed, facts.HouseNumber.Part.Status);
        Assert.Contains("DAR_Husnummer", facts.HouseNumber.Part.Why);
        Assert.Contains("Testvej 17", facts.HouseNumber.Part.Why);
        Assert.All(new[] { facts.Parcels.Part, facts.LotParcels.Part, facts.Lot.Part, facts.Ejerlav.Part, facts.Buildings.Part, facts.Cases.Part,
            facts.Floors, facts.Units.Part, facts.Ownership.Agricultural.Part, facts.Ownership.Condominium.Part, facts.Ownership.ForeignGround.Part },
            p => Assert.NotEqual(SitePartStatus.Ok, p.Status));
        Assert.All(graph.Queries, q => Assert.StartsWith("DAR_", q.Entity));
    }

    [Fact]
    public async Task DAR_down_every_part_skipped_with_its_cause()
    {
        var graph = House();
        graph.Failures["DAR_Husnummer"] = "Datafordeleren DAR_Husnummer: HTTP 503.";
        var facts = await Property.Fetch(graph.Ask, Address);
        Assert.Equal(SitePart.Failed("Datafordeleren DAR_Husnummer: HTTP 503."), facts.HouseNumber.Part);
        Assert.Equal(new SitePart(SitePartStatus.Skipped, "Datafordeleren DAR_Husnummer: HTTP 503."), facts.Lot.Part);
        Assert.Equal(new SitePart(SitePartStatus.Skipped, "Datafordeleren DAR_Husnummer: HTTP 503."), facts.Ejerlav.Part);
        Assert.Equal(new SitePart(SitePartStatus.Skipped, "Datafordeleren DAR_Husnummer: HTTP 503."), facts.Buildings.Part);
        Assert.Equal(new SitePart(SitePartStatus.Skipped, "Datafordeleren DAR_Husnummer: HTTP 503."), facts.Ownership.Condominium.Part);
        Assert.Null(facts.Buildings.Value);
    }

    [Fact]
    public async Task BBR_down_the_buildings_say_why_the_cadastre_still_comes()
    {
        var graph = House();
        graph.Failures["BBR_Bygning"] = "Datafordeleren BBR_Bygning: HTTP 503.";
        var facts = await Property.Fetch(graph.Ask, Address);
        Assert.Equal(SitePart.Failed("Datafordeleren BBR_Bygning: HTTP 503."), facts.Buildings.Part);
        foreach (var p in new[] { facts.Cases.Part, facts.Floors, facts.Units.Part, facts.Ownership.Condominium.Part, facts.Ownership.ForeignGround.Part })
        {
            Assert.Equal(new SitePart(SitePartStatus.Skipped, "Datafordeleren BBR_Bygning: HTTP 503."), p);
        }
        Assert.True(facts.Lot.IsOk);
        Assert.True(facts.Ownership.Agricultural.IsOk);
    }

    [Fact]
    public async Task Cases_down_said_and_no_row_left_out_as_case_data()
    {
        var graph = House();
        graph.Failures["BBR_BBRSag"] = "Datafordeleren BBR_BBRSag: HTTP 500.";
        var facts = await Property.Fetch(graph.Ask, Address);
        Assert.Equal(SitePart.Failed("Datafordeleren BBR_BBRSag: HTTP 500."), facts.Cases.Part);
        // Without the cases the case's version is counted as a building (the sheet says it may be counted twice).
        Assert.Equal(["bdb4", "0b6f", "f00d"], facts.Buildings.Value!.Select(b => b.Id));
    }

    [Fact]
    public async Task Floors_down_unknown_on_every_building_never_0()
    {
        var graph = House();
        graph.Failures["BBR_Etage"] = "Datafordeleren BBR_Etage: HTTP 500.";
        var facts = await Property.Fetch(graph.Ask, Address);
        Assert.Equal(SitePartStatus.Failed, facts.Floors.Status);
        Assert.True(facts.Buildings.IsOk);
        Assert.All(facts.Buildings.Value!, b => Assert.Null(b.AtticM2));
        Assert.Null(Assert.Single(Assert.Single(facts.Cases.Value!).Changes).New!.AtticM2);
    }

    [Fact]
    public async Task Grund_down_only_the_own_parcel_counts()
    {
        var graph = House();
        graph.Failures["BBR_GrundJordstykke"] = "Datafordeleren BBR_GrundJordstykke: HTTP 500.";
        var facts = await Property.Fetch(graph.Ask, Address);
        Assert.Equal(SitePartStatus.Failed, facts.LotParcels.Part.Status);
        Assert.True(facts.Lot.IsOk);
        Assert.Contains(graph.Queries, q => q.Entity == "MAT_Jordstykke" && q.Query.Contains("id_lokalId: { in: [\"p1\"] }"));
    }

    [Fact]
    public async Task Units_down_the_condominium_is_unknown_never_no()
    {
        var graph = House();
        graph.Failures["BBR_Enhed"] = "Datafordeleren BBR_Enhed: HTTP 500.";
        var facts = await Property.Fetch(graph.Ask, Address);
        Assert.Equal(new SitePart(SitePartStatus.Skipped, "Datafordeleren BBR_Enhed: HTTP 500."), facts.Ownership.Condominium.Part);
        Assert.False(facts.Ownership.Condominium.IsOk);
    }

    [Fact]
    public async Task No_parcel_and_no_buildings_are_data_not_failures()
    {
        var graph = House();
        graph.Answers["DAR_Husnummer"] = """[{ "id_lokalId": "hn13", "adgangsadressebetegnelse": "Testvej 13, 9999 Testby", "jordstykke": null }]""";
        graph.Answers["BBR_Bygning"] = "[]";
        var facts = await Property.Fetch(graph.Ask, Address);
        Assert.Empty(facts.Parcels.Value!);
        Assert.Empty(facts.Lot.Value!.Parcels);
        Assert.Equal("", facts.Ejerlav.Value);
        Assert.Equal("", facts.Ownership.Agricultural.Value);
        Assert.Empty(facts.Buildings.Value!);
        Assert.Empty(facts.Cases.Value!);
        Assert.Equal(new SiteUnits(0, 0), facts.Units.Value);
        Assert.False(facts.Ownership.Condominium.Value);
        Assert.False(facts.Ownership.ForeignGround.Value);
        Assert.True(facts.Floors.IsOk);
        // Nothing asked that has nothing to ask by.
        Assert.DoesNotContain(graph.Queries, q => q.Entity is "MAT_Jordstykke" or "BBR_Sagsniveau" or "BBR_Etage" or "BBR_Enhed");
    }

    [Fact]
    public async Task An_unknown_building_status_is_kept_and_logged()
    {
        var graph = House();
        graph.Answers["BBR_Bygning"] = """[{ "id_lokalId": "odd", "byg007Bygningsnummer": 1, "status": "7", "byg021BygningensAnvendelse": "120" }]""";
        var log = new List<string>();
        var facts = await Property.Fetch(graph.Ask, Address, log.Add);
        Assert.Equal("odd", Assert.Single(facts.Buildings.Value!).Id);
        Assert.Contains("unknown status 7", Assert.Single(log));
    }

    [Fact]
    public async Task An_in_list_over_100_ids_is_asked_in_parts()
    {
        // A grund of 250 parcels: Matriklen asked 100, 100 and 50 at a time.
        var graph = House();
        graph.Answers["BBR_GrundJordstykke"] = "[" + string.Join(",", Enumerable.Range(1, 250).Select(i => $$"""{ "grund": "g1", "jordstykke": "p{{i}}" }""")) + "]";
        await Property.Fetch(graph.Ask, Address);
        var sizes = graph.Queries.Where(q => q.Entity == "MAT_Jordstykke")
            .Select(q => Regex.Match(q.Query, @"id_lokalId: \{ in: (\[[^\]]*\]) \}").Groups[1].Value)
            .Select(list => JsonSerializer.Deserialize<string[]>(list)!.Length).ToList();
        Assert.Equal([100, 100, 50], sizes);
        Assert.All(graph.Queries, q => Assert.True(Regex.Matches(q.Query, "\"p\\d+\"").Count <= Sources.InListMax));
    }

    [Fact]
    public async Task Pages_are_followed_until_the_last()
    {
        var calls = 0;
        Task<JsonElement> Paged(string service, string query, string what, CancellationToken ct)
        {
            var entity = Regex.Match(query, @"^\{ (\w+)\(").Groups[1].Value;
            if (entity != "BBR_Enhed")
            {
                return House().Ask(service, query, what, ct);
            }
            calls++;
            var page = query.Contains("after: \"c1\"")
                ? """{ "BBR_Enhed": { "pageInfo": { "hasNextPage": false, "endCursor": "c2" }, "nodes": [{ "id_lokalId": "u2", "enh020EnhedensAnvendelse": "510" }] } }"""
                : """{ "BBR_Enhed": { "pageInfo": { "hasNextPage": true, "endCursor": "c1" }, "nodes": [{ "id_lokalId": "u1", "enh020EnhedensAnvendelse": "120" }] } }""";
            Assert.Contains("first: 100", query);
            return Task.FromResult(Node(page));
        }
        var facts = await Property.Fetch(Paged, Address);
        Assert.Equal(2, calls);
        Assert.Equal(new SiteUnits(2, 2), facts.Units.Value);
    }

    [Fact]
    public async Task An_answer_that_can_t_be_read_fails_its_part_with_the_source()
    {
        Task<JsonElement> Broken(string service, string query, string what, CancellationToken ct) =>
            Regex.Match(query, @"^\{ (\w+)\(").Groups[1].Value == "MAT_Ejerlav"
                ? Task.FromResult(Node("""{ "something": "else" }"""))
                : House().Ask(service, query, what, ct);
        var facts = await Property.Fetch(Broken, Address);
        Assert.Equal(SitePartStatus.Failed, facts.Ejerlav.Part.Status);
        Assert.Contains("Datafordeleren MAT_Ejerlav", facts.Ejerlav.Part.Why);
        Assert.True(facts.Lot.IsOk);
    }

    // An answer in a shape not seen (read) is the service's, an answer Jega can't read, logged once as a part missing; a
    // fault in a part (BBR_Enhed's call throwing) is Jega's own, said as such and logged once with its stack trace.
    [Fact]
    public async Task An_unreadable_answer_is_the_service_s_and_a_fault_in_a_part_jega_s()
    {
        Task<JsonElement> Broken(string service, string query, string what, CancellationToken ct) =>
            Regex.Match(query, @"^\{ (\w+)\(").Groups[1].Value switch
            {
                "MAT_Ejerlav" => Task.FromResult(Node("""{ "something": "else" }""")),
                "BBR_Enhed" => Task.FromException<JsonElement>(new InvalidOperationException("shape not seen before")),
                _ => House().Ask(service, query, what, ct),
            };
        var heard = new List<string>();
        PropertyFacts facts;
        using (Log.Capture(heard.Add))
        {
            facts = await Property.Fetch(Broken, Address);
        }
        FakeServices.AssertUnreadable(Datafordeler.What("MAT_Ejerlav"), facts.Ejerlav.Part.Why);
        Assert.Equal(Texts.Fill(Resources.Strings.Fetch_JegaFault, Datafordeler.What("BBR_Enhed")), facts.Units.Part.Why);
        Assert.Single(heard, l => l.Contains("msg=\"part missing\"") && l.Contains("MAT_Ejerlav") && l.Contains("detail="));
        var fault = Assert.Single(heard, l => l.Contains("msg=fault"));
        Assert.Matches(@"type=System.InvalidOperationException why=""shape not seen before"" stack=""\s*at ", fault);
    }

    // A throw in Jega's own mapping of an answer read well (here DanishDate, on a date .NET can't hold) is Jega's fault,
    // logged with its stack trace, not the service's answer: the mapping must cope with what the service sends.
    [Fact]
    public async Task A_fault_mapping_a_read_answer_is_jega_s_not_the_service_s()
    {
        var graph = House();
        graph.Answers["BBR_BBRSag"] = """[{ "id_lokalId": "sagA", "sag003Byggetilladelsesdato": "0001-01-01T00:30:00+01:00", "status": "5" }]""";
        var heard = new List<string>();
        PropertyFacts facts;
        using (Log.Capture(heard.Add))
        {
            facts = await Property.Fetch(graph.Ask, Address);
        }
        Assert.Equal(Texts.Fill(Resources.Strings.Fetch_JegaFault, Datafordeler.What("BBR_Sagsniveau")), facts.Cases.Part.Why);
        Assert.DoesNotContain(heard, l => l.Contains("msg=\"part missing\""));
        var fault = Assert.Single(heard, l => l.Contains("msg=fault"));
        Assert.Matches(@"type=System\.\w+Exception .*stack=""\s*at .*DanishDate", fault);
        Assert.True(facts.Buildings.IsOk);
    }

    // The user's cancel can end a call in another exception (the connection closing under it): still a cancel, never a
    // part failed as a fault in Jega.
    [Fact]
    public async Task Cancelled_ending_in_another_exception_is_still_cancelled_and_no_fault()
    {
        using var cts = new CancellationTokenSource();
        Task<JsonElement> Closing(string service, string query, string what, CancellationToken ct)
        {
            if (Regex.Match(query, @"^\{ (\w+)\(").Groups[1].Value != "BBR_Bygning")
            {
                return House().Ask(service, query, what, ct);
            }
            cts.Cancel();
            return Task.FromException<JsonElement>(new HttpRequestException("the connection was closed"));
        }
        var heard = new List<string>();
        using (Log.Capture(heard.Add))
        {
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Property.Fetch(Closing, Address, ct: cts.Token));
        }
        Assert.DoesNotContain(heard, l => l.Contains("msg=fault"));
    }

    // The grund's vand and afløb is a help, not a part: a cancel ending its call in a FetchException is still a cancel,
    // never the grund logged as missing.
    [Fact]
    public async Task Cancelled_under_the_grunds_water_is_cancelled_and_no_part_missing()
    {
        using var cts = new CancellationTokenSource();
        var graph = HouseOnGround();
        Task<JsonElement> Closing(string service, string query, string what, CancellationToken ct)
        {
            if (Regex.Match(query, @"^\{ (\w+)\(").Groups[1].Value != "BBR_Grund")
            {
                return graph.Ask(service, query, what, ct);
            }
            cts.Cancel();
            return Task.FromException<JsonElement>(new FetchException("Datafordeleren BBR_Grund: no answer", noAnswer: true));
        }
        var heard = new List<string>();
        using (Log.Capture(heard.Add))
        {
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Property.Fetch(Closing, Address, ct: cts.Token));
        }
        Assert.DoesNotContain(heard, l => l.Contains("msg=\"part missing\""));
    }

    // A fault in Jega reading the grund (only a help) leaves the buildings with their own vand and afløb, the fault
    // logged with its stack trace; never the whole property failed for it.
    [Fact]
    public async Task A_fault_reading_the_grunds_water_keeps_the_buildings()
    {
        var graph = HouseOnGround();
        Task<JsonElement> Broken(string service, string query, string what, CancellationToken ct) =>
            Regex.Match(query, @"^\{ (\w+)\(").Groups[1].Value == "BBR_Grund"
                ? Task.FromException<JsonElement>(new InvalidOperationException("shape not seen before"))
                : graph.Ask(service, query, what, ct);
        var heard = new List<string>();
        PropertyFacts facts;
        using (Log.Capture(heard.Add))
        {
            facts = await Property.Fetch(Broken, Address);
        }
        Assert.True(facts.Buildings.IsOk, facts.Buildings.Part.Why);
        Assert.Equal((int?)null, facts.Buildings.Value!.Single().WaterSupply);
        var fault = Assert.Single(heard, l => l.Contains("msg=fault"));
        Assert.Contains("BBR_Grund", fault);
    }

    // The house of House() with its grund (g1), whose vand and afløb it has none of its own: GroundWater asks BBR_Grund.
    private static FakeGraph HouseOnGround()
    {
        var graph = House();
        graph.Answers["BBR_Bygning"] = """[{ "id_lokalId": "bdb4", "byg007Bygningsnummer": 1, "status": "6", "byg021BygningensAnvendelse": "120", "jordstykke": "p1", "grund": "g1" }]""";
        return graph;
    }

    [Fact]
    public async Task Cancelled_is_cancelled_not_a_failed_part()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        Task<JsonElement> Cancelled(string service, string query, string what, CancellationToken ct) =>
            Task.FromException<JsonElement>(new OperationCanceledException(ct));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Property.Fetch(Cancelled, Address, ct: cts.Token));
    }

    [Fact]
    public async Task Graph_without_a_key_says_so()
    {
        var e = await Assert.ThrowsAsync<FetchException>(() => new SiteFetcher("", "").Graph(Sources.Bbr, "{ x }", "Datafordeleren BBR_Bygning"));
        Assert.Contains("key", e.Message);
    }

    // ── Skagens Museum, as Jega fetched it ──────────────────────────────────

    // The answers PropertyLiveTests records with JEGA_LIVE_OUT, replayed in the order they came.
    [MuseumFact]
    public async Task Skagens_Museum_from_its_recorded_answers()
    {
        var data = Path.Combine(AppContext.BaseDirectory, "Data");
        // Only the registers' answers (arrays): the plandata and the other museum files are of other shapes.
        var answers = Directory.GetFiles(data, "skagens-museum-*.json")
            .Where(f => Regex.IsMatch(Path.GetFileName(f), "^skagens-museum-(dar|bbr|mat)-"))
            .Select(f => (File: Path.GetFileNameWithoutExtension(f), Answers: Nodes(File.ReadAllText(f))))
            .ToDictionary(f => f.File["skagens-museum-".Length..], f => new Queue<JsonElement>(f.Answers));
        Task<JsonElement> Replay(string service, string query, string what, CancellationToken ct)
        {
            var entity = Regex.Match(query, @"^\{ (\w+)\(").Groups[1].Value;
            var key = entity.Split('_')[0].ToLowerInvariant() + "-" + entity[(entity.IndexOf('_') + 1)..].ToLowerInvariant();
            lock (answers)
            {
                return Task.FromResult(answers[key].Dequeue());
            }
        }
        var facts = await Property.Fetch(Replay, new SiteAddress("Brøndumsvej 4, 9990 Skagen", 0, 0, null));
        Assert.True(facts.HouseNumber.IsOk, facts.HouseNumber.Part.Why);
        Assert.True(facts.Lot.IsOk, facts.Lot.Part.Why);
        Assert.NotEmpty(facts.Lot.Value!.Parcels);
        Assert.True(facts.Buildings.IsOk, facts.Buildings.Part.Why);
        Assert.Contains(facts.Buildings.Value!, b => b.UseCode == 412);
        // As recorded in Data/: matr. 225, Skagen Bygrunde, 5858 m²; buildings 1, 2, 3, 5, 7, 9 standing (the
        // demolished and historic ones and the 2019 case's version left out); the case still open.
        Assert.Equal("0a3f509b-83b4-32b8-e044-0003ba298018", facts.HouseNumber.Value);
        Assert.Equal(("225", 5858.0, "Skagen Bygrunde"), (facts.Lot.Value.Parcels[0].Number, facts.Lot.Value.AreaM2, facts.Ejerlav.Value));
        Assert.Equal([1, 2, 3, 5, 7, 9], facts.Buildings.Value!.Select(b => b.Number ?? 0));
        Assert.Equal("BYG-2019-02967", Assert.Single(facts.Cases.Value!).Number);
        Assert.Equal(2, facts.Buildings.Value!.Count(b => b.Listed == 2));
    }

    private sealed class MuseumFactAttribute : FactAttribute
    {
        public MuseumFactAttribute()
        {
            if (!File.Exists(Fixtures.DataPath("skagens-museum-dar-husnummer.json")))
            {
                Skip = "Needs Skagens Museum's property answers in Data/ (PropertyLiveTests with JEGA_LIVE_OUT).";
            }
        }
    }
}
