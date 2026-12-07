namespace Jega.Core;

// A layer on Datafordeleren's WFS: its name in the log and the stored surroundings, its service, its type names.
internal sealed record WfsLayer(string Name, string Service, string Types);

// Everything Jega calls, in one place: the services, the registers' versions, the services' own limits, and what is
// asked of each. Names and values only; how they are put together is in the clients (Net\) and the hub.
internal static class Sources
{
    // ── The services ────────────────────────────────────────────────────────

    public const string WfsUrl = "https://wfs.datafordeler.dk/";
    public const string WcsUrl = "https://wcs.datafordeler.dk/DHMNEDBOER/dhm_wcs/1.0.0/WCS";
    public const string GraphUrl = "https://graphql.datafordeler.dk/";
    public const string AddressPickerUrl = "https://adressevaelger.dk";
    public const string PlandataUrl = "https://geoserver.plandata.dk/geoserver/wfs";

    // ── The transport ───────────────────────────────────────────────────────

    // Each try on its own, so a slow service says "timeout" rather than hold up every try after it.
    public const int TryTimeoutSeconds = 30;

    // The building numbers are a help: a BBR that is slow or retrying mustn't hold up the load.
    public const int BuildingNumbersTimeoutSeconds = 15;

    // ── Datafordeleren's GraphQL ────────────────────────────────────────────

    // One register and version per call; a version goes with the fields asked of it below.
    public const string Dar = "DAR/v3";
    public const string Bbr = "BBR/v3";
    public const string Mat = "MAT/v2";

    // Datafordeleren refuses more than 100 ids in one "in" list (DAF-GQL-0016).
    public const int InListMax = 100;

    // Nodes asked per page (first:): the clients', Property's, and the address field's fallback (one page).
    public const int PageSize = 1000;
    public const int PropertyPageSize = 100;
    public const int RegisterSearchMax = 100;

    // DAR (schema-DAR_v3.graphql)
    public const string DarSearchFields = "id_lokalId husnummertekst adgangsadressebetegnelse";
    public const string DarHouseNumberFields = "adgangsadressebetegnelse adgangspunkt";
    public const string DarPointFields = "position { wkt }";
    public const string DarPointsInBoxFields = "id_lokalId position { wkt }";
    public const string DarPointIdFields = "id_lokalId";
    public const string DarNumbersOnPointsFields = "husnummertekst adgangspunkt navngivenVej geoDanmarkBygning";
    public const string DarStreetFields = "id_lokalId vejnavn vejnavnebeliggenhed_vejnavnelinje { wkt }";
    public const string DarNumberAtPointFields = "id_lokalId adgangsadressebetegnelse jordstykke";

    // BBR (schema-BBR_v3.graphql). The building's last four: vand, afløb, the municipality's notes, and the grund, whose
    // vand and afløb most buildings go by.
    public const string BbrBuildingFields = "byg007Bygningsnummer byg021BygningensAnvendelse byg026Opfoerelsesaar byg027OmTilbygningsaar "
        + "byg032YdervaeggensMateriale byg033Tagdaekningsmateriale byg036AsbestholdigtMateriale "
        + "byg038SamletBygningsareal byg041BebyggetAreal byg042ArealIndbyggetGarage byg043ArealIndbyggetCarport "
        + "byg044ArealIndbyggetUdhus byg049ArealAfOverdaekketAreal byg054AntalEtager byg055AfvigendeEtager "
        + "byg056Varmeinstallation byg057Opvarmningsmiddel byg070Fredning byg071BevaringsvaerdighedReference jordstykke status id_lokalId "
        + "byg030Vandforsyning byg031Afloebsforhold byg500Notatlinjer grund";
    public const string BbrBuildingNumberFields = "id_lokalId byg007Bygningsnummer";
    public const string BbrFloorFields = "bygning eta020SamletArealAfEtage eta021ArealAfUdnyttetDelAfTagetage eta022Kaelderareal eta025Etagetype";
    public const string BbrCaseLevelFields = "byggesag sagsdataBygning stamdataBygning";
    public const string BbrCaseFields = "id_lokalId sag001Byggesagsnummer sag003Byggetilladelsesdato sag005Paabegyndelsesdato "
        + "sag010FuldfoerelseAfByggeri sag012Byggesagskode status";
    public const string BbrUnitFields = "id_lokalId enh020EnhedensAnvendelse";
    public const string BbrGroundFields = "id_lokalId gru009Vandforsyning gru010Afloebsforhold";
    public const string BbrGroundOfParcelFields = "grund";
    public const string BbrParcelsOfGroundFields = "jordstykke";
    public const string BbrOwnershipFields = "ejendommensEjerforholdskode";
    public const string BbrForeignGroundFields = "bygningPaaFremmedGrund";
    public const string BbrCondominiumFields = "ejerlejlighed";

    // Matriklen (schema-MAT_v2.graphql). The parcel's protections aren't in the WFS; status is Gældende, Foreløbig,
    // Historisk or Ikke gennemført.
    public const string MatParcelFields = "id_lokalId matrikelnummer registreretAreal ejerlavLokalId vejareal samletFastEjendomLokalId "
        + "strandbeskyttelse_omfang strandbeskyttelse_areal klitfredning_omfang klitfredning_areal fredskov_omfang fredskov_areal status";
    public const string MatEjerlavFields = "ejerlavskode ejerlavsnavn";
    public const string MatEjerlavNameFields = "ejerlavsnavn";
    public const string MatPropertyFields = "landbrugsnotering BFEnummer";

    // ── Datafordeleren's WFS ────────────────────────────────────────────────

    private const string GeoDanmark = "GEODANMARKVEKTOR/GeoDanmark60_NOHIST_GML3";

    public static readonly WfsLayer Lots = new("lots", "MATRIKLEN2/MatGaeldendeOgForeloebigWFS", "mat:Jordstykke_Gaeldende");
    public static readonly WfsLayer Buildings = new("buildings", GeoDanmark, "gdk60:Bygning");
    public static readonly WfsLayer Roads = new("roads", GeoDanmark, "gdk60:Vejkant");

    // Every kind of water in one call (WFS 2.0, one query per type): all of it is drawn as VAND.
    public static readonly WfsLayer Water = new("water", GeoDanmark,
        "(gdk60:Soe)(gdk60:Bassin)(gdk60:Vandloebsmidte)(gdk60:Vandloebskant)(gdk60:Afvandingsgroeft)(gdk60:Vaadomraade)(gdk60:Kyst)");

    // Points with a level, seen from the air: a cover of any kind (GeoDanmark doesn't say what is under it), and the
    // road gullies.
    public static readonly WfsLayer Manholes = new("manholes", GeoDanmark, "gdk60:Broenddaeksel");
    public static readonly WfsLayer Gullies = new("gullies", GeoDanmark, "gdk60:Nedloebsrist");

    // Seen from the air: the trees (points, no species or size), the tree groups and woods (outlines), the hedges (lines).
    public static readonly WfsLayer Trees = new("trees", GeoDanmark, "gdk60:Trae");
    public static readonly WfsLayer TreeGroups = new("treeGroups", GeoDanmark, "(gdk60:Traegruppe)(gdk60:Skov)");
    public static readonly WfsLayer Hedges = new("hedges", GeoDanmark, "gdk60:Hegn");

    public static readonly IReadOnlyList<WfsLayer> WfsLayers = [Lots, Buildings, Roads, Water, Manholes, Gullies, Trees, TreeGroups, Hedges];

    // ── Danmarks Højdemodel (WCS) ───────────────────────────────────────────

    public const string DhmTerrain = "dhm_terraen";
    public const string DhmSurface = "dhm_overflade";

    // ── Plandata.dk (WFS, no key) ───────────────────────────────────────────

    // Per layer: a point in central København can lie in many temalokalplaner, and a delområde whose plan is cut off
    // goes under the wrong one.
    public const int PlandataMaxFeatures = 25;

    // A field the layer doesn't have gives HTTP 400.
    public static readonly Plandata.Layer PlanZone = new("zone", "pdk:theme_pdk_zonekort_v", "zonestatus");

    // The frame's datovedt: Plandata.Build keeps the newest frame; the delområde's lokplan_id is its lokalplan's planid.
    public static readonly Plandata.Layer PlanFrames = new("plan_frame", "pdk:theme_pdk_kommuneplanramme_vedtaget_v",
        "plannr,plannavn,anvendelsegenerel,bebygpct,bebygpctaf,maxbygnhjd,maxetager,doklink,notanvgen,notbebygom,datovedt");
    public static readonly Plandata.Layer PlanLocal = new("local_plan", "pdk:theme_pdk_lokalplan_vedtaget",
        "planid,plannr,plannavn,anvendelsegenerel,datovedt,doklink,bevarbest,bebygpct,bebygpctaf,kompleks," + PlanByUseFields);
    public static readonly Plandata.Layer PlanSubareas = new("local_plan_sub", "pdk:theme_pdk_lokalplandelomraade_vedtaget",
        "lokplan_id,delnr,anvendelsegenerel,bebygpct,bebygpctaf,kompleks,maxbygnhjd,maxetager," + PlanByUseFields);

    // The plot ratio by use, sets 1-10 on both layers: specifik anvendelse, its percentage and what that is of.
    public const int PlanByUseSets = 10;
    private static string PlanByUseFields =>
        string.Join(",", Enumerable.Range(1, PlanByUseSets).Select(i => $"anvspec{i},bygpct{i},bygpcth{i}"));

    // Lokalplan proposals (planloven § 17): datoforsl is when it was put forward, yyyymmdd.
    public static readonly Plandata.Layer PlanProposals = new("lokalplanforslag", "pdk:theme_pdk_lokalplan_forslag", "plannr,plannavn,datoforsl,doklink");

    // The kommuneplan's guidelines: areas at risk of flooding or erosion; valuable cultural environments (bem: the name).
    public static readonly Plandata.Layer PlanFlooding = new("oversvømmelse", "pdk:theme_pdk_oversvoemerosion_vedtaget", "bem");
    public static readonly Plandata.Layer PlanCulture = new("kulturmiljø", "pdk:theme_pdk_vaerdifuldtkulturmiljoe_vedtaget", "bem");

    // In this order: the first that fails gives the part's reason. The extras apart, so one failing takes nothing from
    // the plans.
    public static readonly IReadOnlyList<Plandata.Layer> PlanLayers = [PlanZone, PlanFrames, PlanLocal, PlanSubareas];
    public static readonly IReadOnlyList<Plandata.Layer> PlanExtras = [PlanProposals, PlanFlooding, PlanCulture];

    // ── Adressevælger ───────────────────────────────────────────────────────

    public const string AddressSearchPath = "/husnumre/soeg";
    public const string AddressPointPath = "/husnumre/";

    // A street in many towns lists them all only with this many.
    public const int AddressSearchMax = 200;
}
