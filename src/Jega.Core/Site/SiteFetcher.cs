using System.Text.Json;
using Jega.Core.Resources;
using static Jega.Core.Texts;

namespace Jega.Core;

/// <summary>
/// Fetches the site straight from the public services with the user's own keys, as a terrain CSV and a site plan DXF,
/// so the rest of Jega reads them as a terrain of the user's own. Coordinates ETRS89/UTM32 (m).
/// </summary>
public sealed class SiteFetcher
{
    /// <summary>The credit the open data's terms ask for, wherever Jega shows what it fetched (DATA.md).</summary>
    public static string Credit => Strings.Fetch_Credit;

    /// <summary>Adressevælger's documented example token, which works while its user management isn't live.</summary>
    public const string DefaultAddressToken = "adressevaelger123";

    private const double Cell = HeightCells.Size;

    /// <summary>The lot (cadastral parcel) the address point lies on, its outline in UTM32 m.</summary>
    public Task<List<PointM>> Lot(double x, double y, CancellationToken ct = default) => Hub.Wfs.Lot(x, y, ct);

    // Every call goes through it, so its clients and the address field's fallback last as long as this fetcher.
    internal SiteHub Hub { get; }

    private WfsClient Wfs => Hub.Wfs;

    private AddressLookup Addressing => Hub.Addresses;

    /// <summary>With the user's Datafordeler key and Adressevælger token (empty: DefaultAddressToken).</summary>
    public SiteFetcher(string datafordelerKey, string addressToken) : this(datafordelerKey, addressToken, ServiceHttp.Shared)
    {
    }

    // The tests give their own network.
    internal SiteFetcher(string datafordelerKey, string addressToken, ServiceHttp http) =>
        Hub = new SiteHub(datafordelerKey, addressToken.Trim() is { Length: > 0 } t ? t : DefaultAddressToken, http);

    /// <summary>Said once the address field has left Adressevælger (AddressFallback): in the address window and in the
    /// receipt after Load from Address; null while Adressevælger answers.</summary>
    public string? AddressFallbackNote => Addressing.FallbackNote;

    /// <summary>The address field's suggestions: for text that reads as a lot ("225 Skagen Bygrunde") its lots, then the
    /// addresses. The lots may fail while the addresses answer; the addresses only when there are lots.</summary>
    public async Task<List<AddressSearch.Suggestion>> SearchAddress(string text, CancellationToken ct = default)
    {
        if (CadastreSearch.Parse(text) is not { } cadastre)
        {
            return await Addressing.Search(text, ct);
        }
        var lots = Hub.Cadastre.Search(cadastre, ct);
        var addresses = Addressing.Search(text, ct);
        try
        {
            await Task.WhenAll(lots, addresses);
        }
        catch (FetchException) when (addresses.IsCompletedSuccessfully || lots is { IsCompletedSuccessfully: true, Result.Count: > 0 })
        {
            // Swallowed here, the suggestions going on without that half, so said here.
            foreach (var (part, half) in new[] { ("lots", lots), ("addresses", addresses) })
            {
                if (half.Exception?.InnerException is FetchException e)
                {
                    Log.Warn("search part missing", [("part", part), .. Log.Fields(e)]);
                }
            }
        }
        catch (Exception thrown) when (FaultAside(thrown, lots, addresses))
        {
        }
        return [.. (lots.IsCompletedSuccessfully ? lots.Result : []), .. (addresses.IsCompletedSuccessfully ? addresses.Result : [])];
    }

    // Only the first half's failure is thrown on: a fault in Jega's own code in the other is logged here, or never.
    // False, so the first goes on to the window as it is.
    private static bool FaultAside(Exception thrown, params Task[] halves)
    {
        foreach (var half in halves)
        {
            if (half.Exception?.InnerException is { } e && e != thrown && e is not (FetchException or OperationCanceledException))
            {
                Log.Fault("address search", e);
            }
        }
        return false;
    }

    /// <summary>
    /// One tiny search, its answer thrown away: the first call in Revit is slow (loading and compiling the HTTP and
    /// JSON code, DNS, TLS, proxy detection), so the window makes it on opening, before the first real search.
    /// </summary>
    public Task WarmUp() => Addressing.WarmUp();

    /// <summary>The address's official text and its point (the DXF's and CSV's 0,0); for a lot's id (CadastreSearch),
    /// its text and a point inside it.</summary>
    public Task<(string Text, double X, double Y)> AddressPoint(string id, CancellationToken ct = default) =>
        CadastreSearch.FromId(id) is { } lot ? CadastrePoint(lot.Code, lot.Number, ct) : Addressing.Point(id, ct);

    // ── A lot without an address (CadastreSearch) ───────────────────────────

    /// <summary>
    /// A lot picked by its number in an ejerlav: its text ("matr. 225, Skagen Bygrunde") and a point inside it
    /// (Geometry.LotCentre), which stands for the address point from here on. None in Matriklen: a FetchException.
    /// </summary>
    public Task<(string Text, double X, double Y)> CadastrePoint(long code, string number, CancellationToken ct = default) =>
        Hub.Cadastre.Point(code, number, ct);

    /// <summary>
    /// The id (id.lokalId) of the Jordstykke the point lies on, from Matriklen's WFS; null when none. For Grunden on a lot
    /// without an address (Property: no house number at the point, the parcel under it is the anchor).
    /// </summary>
    public Task<string?> ParcelAt(double x, double y, CancellationToken ct = default) => Wfs.ParcelAt(x, y, ct);

    /// <summary>The current house numbers (status 3) in the box (UTM32, m), with their streets.</summary>
    public Task<List<HouseNumber>> Addresses((double X1, double Y1, double X2, double Y2) box, CancellationToken ct = default) =>
        Hub.Register.Fetch(box, ct);

    /// <summary>
    /// One GraphQL query to a register on Datafordeleren ($service: Dar, Bbr or Mat): the answer's "data". Any failure is
    /// a FetchException naming $what ("Datafordeleren BBR_Bygning"); for Property, which builds its own queries.
    /// </summary>
    public Task<JsonElement> Graph(string service, string query, string what, CancellationToken ct = default) =>
        Hub.Registers.Query(service, query, what, ct);

    // Plandata's WFS is open, no key: a failure is a FetchException named as the layer ("Plandata zone",
    // Plandata.What); a server error, no answer and 429 are tried again first (ServiceHttp).
    internal static Task<byte[]> PlandataGet(string url, CancellationToken ct = default) => ServiceHttp.Shared.Get(url, Jega.Core.Plandata.What(url), ct);

    /// <summary>
    /// Grunden's facts for $address, each part failing on its own. Throws only when cancelled: a source that is down is
    /// said on its line in Grunden, and the load goes on.
    /// </summary>
    public async Task<FetchedFacts> FetchFacts(SiteAddress address, Action<string>? log = null, CancellationToken ct = default) =>
        (await Hub.Get(new SiteRequest(address.X, address.Y, SiteParts.Facts) { Address = address, FactsLog = log }, ct)).Facts!;

    /// <summary>The site for Load from Address, 0,0 at $look.Origin; $cell: terrain spacing (m); $siteplanMarginM null:
    /// Config's. The surroundings are kept whole, whatever $look hides.</summary>
    public async Task<LoadedSite> Fetch(double x, double y, SiteplanDxf.Look look, double? siteplanMarginM = null,
        IProgress<string>? progress = null, CancellationToken ct = default, List<PointM>? lot = null, double cell = Cell)
    {
        var siteplanMargin = siteplanMarginM ?? Config.Current.Siteplan.MarginM;
        Hub.RequireKey();
        // The lot the address point lies on.
        if (lot is null)
        {
            progress?.Report(Strings.Fetch_StepLot);
            lot = await Lot(x, y, ct);
        }
        var plan = HeightPlan.PlanTerrain(lot, cell);
        if (!plan.Fits)
        {
            throw new FetchException(Fill(Strings.Fetch_LotTooLarge, cell, plan.Points, HeightPlan.MaxPoints));
        }
        // Its surroundings for the drawing, and the height model round it once for everything: the terrain and the
        // surface on the same cells, over the context's box (HeightMargin), fetched in parallel. Only the lot (above)
        // and the terrain are needed; every layer round them is a help, the load goes on without it.
        var heights = HeightPlan.PlanHeights(lot, cell);
        progress?.Report(heights.Parts > 1 ? Fill(Strings.Fetch_StepSurroundingsParts, heights.Parts) : Strings.Fetch_StepSurroundings);
        var site = await Hub.Get(new SiteRequest(x, y, SiteParts.Plan | SiteParts.Surface) { Lot = lot, Cell = cell, Reach = HeightPlan.Reach(siteplanMargin) }, ct);
        progress?.Report(Strings.Fetch_StepSiteplan);
        return Make(site, siteplanMargin, look);
    }

    // What Fetch gives, from a site already fetched: nothing here calls the network. $site must have the lot and the
    // terrain; without the surface (or its grid not matching) no roofs and no context, the rest as always.
    internal static LoadedSite Make(SiteContext site, double siteplanMargin, SiteplanDxf.Look look)
    {
        var (x, y, lot, cell, dtm, origin) = (site.X, site.Y, site.Lot!, site.Cell, site.Terrain!, look.Origin);
        // The terrain CSV is the lot plus 5 m cut from the height model.
        var terrain = dtm.Crop(HeightPlan.Box(lot, Config.Current.Fetch.TerrainMarginM, cell));
        // The site's 0,0: the project's origin, else the address point.
        var zero = origin ?? new PointM(x, y);
        var csv = terrain.TerrainCsv(zero.X, zero.Y);
        // Without the buildings: none drawn, and no roofs or context either (Context Buildings fetches them when asked).
        var drawn = site.ForDrawing();
        var buildingList = drawn.Buildings!;
        var context = site.Surface is null || site.Buildings is null || !HeightPlan.ContextFromFetch(lot, cell) ? null
            : Context.Write(buildingList, dtm, site.Surface, lot, site.HeightBox, x, y, origin);
        var lotMm = Geometry.Open([.. lot.Select(p => ProjectOrigin.ToMm(zero, p))]);
        // The drawing from the terrain as it is kept (the CSV's), so drawn again from the model it is the same.
        var (dxf, skipped) = SiteplanDxf.Write(drawn, new SiteplanDxf.Request(terrain, SiteContext.Window(lot, x, y, siteplanMargin), look));
        return new LoadedSite(site, csv, dxf, BuildingHeights.HouseGround(buildingList, site.LotRings, terrain), lotMm, SurroundingsJson.Write(drawn),
            context, skipped);
    }

    /// <summary>
    /// The context file (Context.Write) for the lot, $lotMm in mm from $origin, else the address point ($x, $y). Coarser
    /// than 0.4 m for a very large lot, as the roofs' percentiles hold at 0.8 m too.
    /// </summary>
    public async Task<string> FetchContext(double x, double y, IReadOnlyList<PointMm> lotMm, IProgress<string>? progress = null,
        CancellationToken ct = default, PointM? origin = null)
    {
        Hub.RequireKey();
        var zero = origin ?? new PointM(x, y);
        List<PointM> lot = [.. lotMm.Select(p => ProjectOrigin.FromMm(zero, p))];
        // The finest spacing whose box stays within the points Jega fetches; none = too large.
        var cell = HeightPlan.ContextCell(lot);
        if (cell == 0)
        {
            throw new FetchException(Strings.Fetch_ContextTooLarge);
        }
        var box = HeightPlan.Box(lot, Config.Current.Fetch.ContextMarginM, cell);
        progress?.Report(Strings.Fetch_StepContext);
        // All three or nothing: the context is made of them together.
        const SiteParts parts = SiteParts.Buildings | SiteParts.Terrain | SiteParts.Surface;
        var site = await Hub.Get(new SiteRequest(x, y, parts) { Lot = lot, Cell = cell, HeightBox = box, Required = parts }, ct);
        return Context.Write(site.Buildings!, site.Terrain!, site.Surface!, lot, box, x, y, origin);
    }

    /// <summary>
    /// "Test key" in Settings: one small call to each service and its problem (null: OK). $Via: why the address was found
    /// through the register, not Adressevælger ("400, unknown token"): still OK, but said.
    /// </summary>
    public async Task<List<(string Service, string? Problem, string? Via)>> Test()
    {
        async Task<string?> Try(Func<Task> call)
        {
            try
            {
                await call();
                return null;
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                // Swallowed here, the line in Settings saying it: so logged here.
                Log.Caught("Test key", e);
                return e.Message;
            }
        }
        // A spot in Copenhagen (Rådhuspladsen); 2 × 2 m, so the answers are tiny.
        var (x, y) = (724_630.0, 6_175_870.0);
        return
        [
            (Strings.Fetch_TestMapData, Hub.Key.Length == 0 ? Strings.Fetch_TestNoKey : await Try(() => Wfs.Get(Sources.Lots, (x - 1, y - 1, x + 1, y + 1))), null),
            (Strings.Fetch_TestTerrain, Hub.Key.Length == 0 ? Strings.Fetch_TestNoKey : await Try(() => Hub.Heights.Get((x - 0.8, y - 0.8, x + 0.8, y + 0.8))), null),
            (Strings.Fetch_TestAddresses, await Try(() => SearchAddress("Rådhuspladsen 1")), Addressing.FallbackWhy),
        ];
    }
}
