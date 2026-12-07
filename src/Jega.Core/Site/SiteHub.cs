using System.Collections.Concurrent;
using System.Runtime.ExceptionServices;
using Jega.Core.Resources;
using static Jega.Core.Texts;
using Box = (double X1, double Y1, double X2, double Y2);

namespace Jega.Core;

// The one place a site is fetched (Get), with the clients made once on one network, with the key and the token, and
// shared by every part and every lookup. A part the site can do without is swallowed here and nowhere else (Optional).
internal sealed class SiteHub
{
    public SiteHub(string key, string token, ServiceHttp http)
    {
        Key = key.Trim();
        Http = http;
        Wfs = new WfsClient(Key, http);
        Heights = new DhmClient(http, Key);
        Registers = new Datafordeler(Key, http);
        Register = new DarAddresses(Registers);
        Addresses = new AddressLookup(http, token, Register);
        Cadastre = new CadastreLookup(Registers, Wfs, http);
    }

    public string Key { get; }

    public ServiceHttp Http { get; }

    public WfsClient Wfs { get; }

    public DhmClient Heights { get; }

    public Datafordeler Registers { get; }

    public DarAddresses Register { get; }

    // Holds the address field's fallback (AddressFallback), so it lasts as long as the hub.
    public AddressLookup Addresses { get; }

    public CadastreLookup Cadastre { get; }

    // How long the building numbers are waited for. A test sets its own, so as not to wait.
    internal TimeSpan BuildingNumbersTimeout { get; set; } = TimeSpan.FromSeconds(Sources.BuildingNumbersTimeoutSeconds);

    // Before anything is asked: without the key every call would fail anyway, one by one.
    public void RequireKey()
    {
        if (Key.Length == 0)
        {
            throw new FetchException(Strings.Fetch_NoKey);
        }
    }

    // The parts asked for, side by side, and the lot first when a part needs it and it isn't given. A part not in
    // $request.Required that fails is left out with its reason (Optional); the lot or a required part that fails stops
    // the others and is what Get throws; the user's $ct stops all with OperationCanceledException.
    public Task<SiteContext> Get(SiteRequest request, CancellationToken ct = default) =>
        // One step over all the calls (each has its own http line): the sum, and how many parts were left out.
        Log.StepAsync("fetch", async step =>
        {
            using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
            try
            {
                var site = await Get(request, stop);
                step.Add("missing", site.Missing.Count);
                return site;
            }
            finally
            {
                // Nothing outlives Get: the facts are left running when Get throws before it waits for them.
                stop.Cancel();
            }
        }, ("what", "site"), ("parts", int.PopCount((int)request.Parts)));

    private async Task<SiteContext> Get(SiteRequest request, CancellationTokenSource stop)
    {
        var ct = stop.Token;
        var run = new Fetching(request, stop);
        var (x, y, parts) = (request.X, request.Y, request.Parts);
        var facts = Facts(request, run, ct);
        var needsLot = (parts & ~SiteParts.Facts) != SiteParts.None;
        if (needsLot)
        {
            RequireKey();
        }
        var lot = request.Lot ?? (needsLot ? await run.Required(Wfs.Lot(x, y, ct)) : null);
        var missing = run.Missing;

        var reach = request.Reach ?? HeightPlan.Reach(Config.Current.Siteplan.MarginM);
        var window = lot is null ? default : SiteContext.Window(lot, x, y, reach);
        var heightBox = request.HeightBox ?? (lot is null ? default : HeightBox(lot, request.Cell));
        Task<List<Feature>?> Layer(WfsLayer layer) => run.Part(SiteParts.Layers, layer.Name, () => Wfs.Get(layer, window, ct));

        var lots = Layer(Sources.Lots);
        var buildings = parts.HasFlag(SiteParts.Layers) ? Layer(Sources.Buildings)
            : run.Part(SiteParts.Buildings, Sources.Buildings.Name, () => Wfs.Get(Sources.Buildings, heightBox, ct));
        var numbered = Numbered(request, buildings, lots, lot, missing, ct);
        var roads = Layer(Sources.Roads);
        var water = Layer(Sources.Water);
        var manholes = Layer(Sources.Manholes);
        var gullies = Layer(Sources.Gullies);
        var addresses = run.Part(SiteParts.Addresses, PartNames.Addresses, () => Register.Fetch(window, ct));
        var trees = Layer(Sources.Trees);
        var treeGroups = Layer(Sources.TreeGroups);
        var hedges = Layer(Sources.Hedges);
        var dtm = run.Part(SiteParts.Terrain, PartNames.Terrain, () => Heights.Get(heightBox, ct, cell: request.Cell));
        var dsm = run.Part(SiteParts.Surface, PartNames.Surface, () => Heights.Get(heightBox, ct, Sources.DhmSurface, request.Cell));
        try
        {
            await Task.WhenAll(lots, buildings, numbered, roads, water, manholes, gullies, addresses, trees, treeGroups, hedges, dtm, dsm);
        }
        catch when (run.Stopped is { } first)
        {
            first.Throw();
        }

        var surface = Surface(request, dsm.Result, dtm.Result, missing);
        var roofs = Roofs(numbered.Result, dtm.Result, surface, () => SiteContext.RingsOf(lots.Result, lot, x, y));
        var fetched = await facts;
        return new SiteContext(x, y, lot, DateTime.UtcNow)
        {
            Reach = reach, Cell = request.Cell, HeightBox = heightBox, Lots = lots.Result, Buildings = numbered.Result,
            Roads = roads.Result, Water = water.Result, Manholes = manholes.Result, Gullies = gullies.Result,
            Addresses = addresses.Result, Trees = trees.Result, TreeGroups = treeGroups.Result, Hedges = hedges.Result,
            Terrain = dtm.Result, Surface = surface, Roofs = roofs, Facts = fetched, Missing = new Dictionary<string, string>(missing),
        };
    }

    // One Get's parts: the first failure, which stops the others, and the parts left out.
    private sealed class Fetching(SiteRequest request, CancellationTokenSource stop)
    {
        private ExceptionDispatchInfo? _stopped;

        public ExceptionDispatchInfo? Stopped => _stopped;

        public ConcurrentDictionary<string, string> Missing { get; } = new();

        // The first failure is kept, as the siblings it cancels fail too, with OperationCanceledException.
        public async Task<T?> Required<T>(Task<T> part) where T : class
        {
            try
            {
                return await part;
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                Interlocked.CompareExchange(ref _stopped, ExceptionDispatchInfo.Capture(e), null);
                stop.Cancel();
                throw;
            }
        }

        // Null when not asked for; optional unless $request.Required has it.
        public Task<T?> Part<T>(SiteParts part, string name, Func<Task<T>> fetch) where T : class
        {
            if (!request.Parts.HasFlag(part))
            {
                return Task.FromResult<T?>(null);
            }
            return request.Required.HasFlag(part) ? Required(fetch()) : Optional(name, fetch(), Missing);
        }
    }

    private Task<FetchedFacts?> Facts(SiteRequest request, Fetching run, CancellationToken ct)
    {
        if (!request.Parts.HasFlag(SiteParts.Facts) || request.Address is not { } address)
        {
            return Task.FromResult<FetchedFacts?>(null);
        }
        return run.Required(SiteFactsFetch.Fetch((url, c) => Http.Get(url, Plandata.What(url), c), Registers.Query, address, request.FactsLog, ct,
            CadastreSearch.IsLot(address.Text) ? Wfs.ParcelAt : null));
    }

    // The numbers need only the buildings and the lots (which buildings are on the lot): they start once those are
    // in, while the rest (above all the height model, the slowest) is still coming.
    private async Task<List<Feature>?> Numbered(SiteRequest request, Task<List<Feature>?> buildings, Task<List<Feature>?> lots, List<PointM>? lot,
        ConcurrentDictionary<string, string> missing, CancellationToken ct)
    {
        var (found, round) = (await buildings, await lots);
        if (found is null || !request.Parts.HasFlag(SiteParts.BuildingNumbers))
        {
            return found;
        }
        return await BuildingNumbers(found, SiteContext.RingsOf(round, lot, request.X, request.Y), missing, ct);
    }

    // The surface is laid on the terrain cell by cell: a grid that doesn't match is no surface.
    private static Dtm? Surface(SiteRequest request, Dtm? surface, Dtm? terrain, ConcurrentDictionary<string, string> missing)
    {
        if (surface is null || terrain is null || (surface.W == terrain.W && surface.H == terrain.H))
        {
            return surface;
        }
        var why = FetchException.Advised(Fill(Strings.Fetch_PartSize, Strings.Fetch_Terrain, surface.W, surface.H, terrain.W, terrain.H),
            what: Strings.Fetch_Terrain);
        if (request.Required.HasFlag(SiteParts.Surface))
        {
            throw why;
        }
        Left(missing, PartNames.Surface, why);
        return null;
    }

    private static List<RoofLevels>? Roofs(List<Feature>? buildings, Dtm? terrain, Dtm? surface, Func<List<List<PointM>>> lotRings)
    {
        if (buildings is null || terrain is null || surface is null)
        {
            return null;
        }
        return BuildingHeights.Roofs(buildings, lotRings(), terrain, surface);
    }

    // The height model's box for Fetch: the lot plus HeightMargin, snapped outwards to whole cells, so at 0.4 m the
    // values are the model's, not resampled.
    private static Box HeightBox(List<PointM> lot, double cell) => HeightPlan.Box(lot, HeightPlan.HeightMargin(lot, cell), cell);

    // The buildings with BBR's numbers on those on the lot; a help: BBR down, unread or slower than
    // BuildingNumbersTimeout, they are as they were. Cancelling still cancels.
    private async Task<List<Feature>> BuildingNumbers(List<Feature> buildings, List<List<PointM>> lotRings, ConcurrentDictionary<string, string> missing,
        CancellationToken ct)
    {
        using var numbersCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        numbersCts.CancelAfter(BuildingNumbersTimeout);
        try
        {
            return await BbrBuildingNumbers.Fetch(Registers.Query, buildings, lotRings, numbersCts.Token);
        }
        catch (FetchException e)
        {
            Left(missing, PartNames.BuildingNumbers, e);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            var what = Datafordeler.What("BBR_Bygning");
            Left(missing, PartNames.BuildingNumbers, FetchException.Advised(Fill(Strings.Fetch_NoAnswer, what), noAnswer: true, what: what,
                detail: string.Create(System.Globalization.CultureInfo.InvariantCulture, $"not within {BuildingNumbersTimeout.TotalSeconds} s")));
        }
        return buildings;
    }

    // A part the site can do without, or null with its reason in $missing if it can't be had.
    private static async Task<T?> Optional<T>(string name, Task<T> part, ConcurrentDictionary<string, string> missing) where T : class
    {
        try
        {
            return await part;
        }
        catch (FetchException e)
        {
            Left(missing, name, e);
            return null;
        }
    }

    // A part left out: its reason kept for the site and said once in the log, here where it is swallowed.
    private static void Left(ConcurrentDictionary<string, string> missing, string part, FetchException e)
    {
        missing[part] = e.Message;
        Log.PartMissing(part, e);
    }
}
