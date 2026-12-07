using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Jega.Core;
using Jega.Revit.Resources;
using static Jega.Revit.Ui;

namespace Jega.Revit;

// "Generate Terrain": a Toposolid over the lot from the points Core computes, on its own "Terrain" level and type.
// A new run keeps, moves or turns the one made before when it can (ExistingToposolid): deleting it takes what the
// user hung on it along. Other Toposolids are left alone.
[Transaction(TransactionMode.Manual)]
public class LotTerrainCommand : JegaCommand
{
    internal const string Role = "LotTerrain";

    protected override string Button => Strings.Ribbon_GenerateTerrain;

    // The Toposolid is placed by the frame.
    protected override bool UsesFrame => true;

    protected override Result Run(ExternalCommandData data, Document doc, ModelState state)
    {
        var (result, receipt) = Generate(doc, state, fromButton: true);
        Receipt(receipt);
        return result;
    }

    // The heights (DVR90 mm) Settings can put the Terrain level at, worked out as Generate Terrain does but without
    // thinning, which they don't need and which takes seconds on a large lot. Empty: no terrain or lot, or the lot off
    // it. Null only when cancelled or failed, so Settings doesn't open: Levels would read empty as "the chosen point is gone".
    public static Dictionary<string, double>? TerrainPoints(Document doc, ModelState state)
    {
        if (ModelSite.Read(doc, state, SiteParts.Terrain, swallows: false).Grid is not { } grid || LotOutline.Find(doc, state) is not { } corners)
        {
            return [];
        }
        var (_, settings, ring, holes, house, address) = Read(doc, state, corners, withHoles: true);
        // Off Revit's thread, from what was read above, as Generate does.
        return WorkWindow.Run(Strings.Settings_Title, Fill(Strings.Generate_ComputingLevels, 0), (steps, ct) =>
        {
            var points = new Dictionary<string, double>();
            try
            {
                var terrain = LotTerrain.Compute(grid, ring, settings.InteriorStepMm, settings.EdgeStepMm, holes,
                    WorkWindow.Percent(steps, Strings.Generate_ComputingLevels), ct, thin: false);
                Core.Log.Step("compute", step =>
                {
                    foreach (var at in ProjectOptions.TerrainLevels)
                    {
                        if (LotTerrain.LevelAt(at, terrain, grid, ring, house, holes, address) is { } mm)
                        {
                            points[at] = mm;
                        }
                    }
                    step.Add("levels", points.Count);
                }, ("what", "levels"));
            }
            catch (TerrainGridException)
            {
                // Not logged: LotTerrain.Compute's step already did. A lot off the terrain has no heights to offer.
            }
            return Task.FromResult(points);
        }, out _);
    }

    // Read on Revit's thread. Settings' heights and Generate compute from the same inputs, so the level lands where
    // Settings showed it.
    private sealed record Inputs(Placement Placement, ProjectOptions Settings, List<PointMm> Ring, List<IReadOnlyList<PointMm>> Holes,
        double? HouseMm, PointMm? AddressMm);

    private static Inputs Read(Document doc, ModelState state, List<XYZ> corners, bool withHoles)
    {
        var placement = Placement.Get(doc, state);
        var ring = Ring(state, corners, placement);
        return new(placement, state.Options, ring, withHoles ? LotOutline.HolesOffLot(doc, state, corners, placement) : [],
            state.Site?.HouseGroundMm, state.AddressMm);
    }

    // The stored lot itself, not Find's corners taken back from the model: turned there and back, a corner on a half
    // millimetre can round the other way in the fingerprint, and the Toposolid is remade, losing hand edits. Without a
    // stored lot, the import's outline.
    private static List<PointMm> Ring(ModelState state, List<XYZ> corners, Placement placement) =>
        state.Site is { Lot.Count: >= 3 } site ? site.Lot : corners.Select(placement.ToCsv).ToList();

    // What the work off Revit's thread gives back: the points and the Terrain level's height (null: not there), or why
    // the lot is off the terrain.
    private sealed record Computed(LotTerrainResult? Terrain, double? Level, string? OffTerrain);

    // Refresh only updates a Toposolid that exists; it never makes the first one.
    public static bool Exists(Document doc) => ProjectStore.Marked(doc, Role, typeof(Toposolid)).Count > 0;

    // The button, Refresh and Settings all come here. A Toposolid Revit refuses with the lot's holes is made again
    // without them ($withHoles false), and said so; $asked: the user already said to make it again, so not twice.
    internal static (Result Result, ReceiptText Receipt) Generate(Document doc, ModelState state, bool withHoles = true, bool fromButton = false,
        bool asked = false)
    {
        var site = ModelSite.Read(doc, state, SiteParts.Terrain, swallows: false);
        if (site.Grid is not { } grid)
        {
            return (Result.Cancelled, new ReceiptText(site.Missing[StoredBytes.TerrainName]) { Warning = true });
        }
        if (LotOutline.Find(doc, state) is not { } corners)
        {
            return (Result.Cancelled, NoLot());
        }
        if (ToposolidMaker.DefaultType(doc) is not { } type)
        {
            return (Result.Cancelled, NoType());
        }

        var read = Read(doc, state, corners, withHoles);
        var (placement, settings, ring, holes, _, _) = read;
        var (computed, end) = Compute(grid, read, fromButton);
        if (computed is null)
        {
            return NotComputed(end, Exists(doc), fromButton);
        }
        if (computed.Terrain is not { } terrain)
        {
            return (Result.Cancelled, OffTerrain(computed.OffTerrain));
        }

        // Terrain at DVR90 z sits at Revit Z = z - the DVR90 of Revit's 0.
        var (dvr90, fromSurvey) = Dvr90.AtRevitZero(doc, state);
        List<XYZ> Model(IEnumerable<PointMm3> pts) => pts.Select(p => placement.Point(p.X, p.Y, Units.FeetFromMm(p.Z - dvr90))).ToList();
        var edge = Model(terrain.Edge);
        var line = ToposolidVertices.Line(edge, terrain.Rings);
        // Only the edge points the edge needs: given all, Revit leaves some out on its own, and the edge sags there.
        var points = Model(terrain.Sent);
        var lowest = edge.Concat(points).Min(p => p.Z);
        // The Toposolid is made on the level at its lowest point, then the level moved to where Settings says with the
        // Toposolid left (LevelTo): made on a level above its lowest point it fails as "too thin". Settings' point not
        // there (no house, the address off the grid): the lowest, and said so.
        var chosen = computed.Level;
        var levelFellBack = chosen is null;
        var levelDvr90 = chosen ?? terrain.AllPoints.Min(p => p.Z);
        var levelZ = Units.FeetFromMm(levelDvr90 - dvr90);

        // The old Toposolid is reused when it can be: kept if nothing changed, moved and turned if only the site's place
        // did, shifted up or down if only the DVR90 of Revit's 0 did. Deleting it would take its spot elevations,
        // dimensions and tags with it.
        var siteInputs = ToposolidInputs.SiteInputs(ring, terrain, settings.ToposolidThicknessMm);
        var place = ToposolidInputs.Place(placement.Frame.Origin.X, placement.Frame.Origin.Y, placement.Frame.AngleToTrueNorth);
        var inputs = ToposolidInputs.Inputs(siteInputs, place);
        var earlierSiteInputs = ToposolidInputs.EarlierSiteInputs(ring, terrain, settings.ToposolidThicknessMm, grid);
        if (ExistingToposolid.Kept(doc, fromButton, (siteInputs, earlierSiteInputs), place, inputs, placement, Model(terrain.Corners), line, points,
                dvr90, levelZ, out var edited, out var decision) is { } keptBefore)
        {
            return (keptBefore.Result, OwnParcelOnly(doc, state, keptBefore.Receipt));
        }
        var earlier = decision?.Earlier == true;
        var replaced = Exists(doc);
        var lost = Lost(doc);
        var ask = ToposolidDecision.Ask(fromButton, edited, lost, earlier);
        if (!asked && ToposolidReceipt.AskBeforeRemaking(ask, edited, lost) is { } keptOld)
        {
            if (decision?.KeptEarlier(siteInputs, ask) is { } keptInputs)
            {
                ExistingToposolid.KeptFromNow(doc, keptInputs, decision);
            }
            return (Result.Succeeded, OwnParcelOnly(doc, state, keptOld));
        }

        var plan = new ToposolidPlan(type, settings, corners, holes, placement, points, ToposolidPoints.AtCreate(points.Count), edge, line, lowest,
            levelZ, levelDvr90, levelFellBack, inputs, dvr90, fromSurvey, terrain.SentEdge.Count, Model(terrain.LeftOut ?? []));
        var (failed, made) = Draw(doc, state, plan, fromButton);
        if (failed is { } refused)
        {
            return refused;
        }
        return (Result.Succeeded, OwnParcelOnly(doc, state,
            ToposolidReceipt.Made(doc, state, terrain, plan, made!, lost, edited, replaced, earlier, decision?.Coarse == true)));
    }

    // A lot of several parcels gets the address's own only: Load from Address fetches the terrain for that one, before
    // the facts know the others. Said without a count: which of them the building right counts is BuildingRight.Counted's.
    private static ReceiptText OwnParcelOnly(Document doc, ModelState state, ReceiptText made) =>
        ModelSite.Read(doc, state, SiteParts.Facts, swallows: true).Facts?.Property.Lot is { IsOk: true, Value.Parcels.Count: > 1 }
            ? made with { Lines = [.. made.Lines, Strings.Generate_OwnParcelOnly] }
            : made;

    private static ReceiptText NoLot() => new(Strings.Generate_NoLot)
    {
        Steps = [Fill(Strings.Generate_NoLotStep, LotOutline.Layer), Strings.Generate_AgainStep],
        Warning = true,
    };

    private static ReceiptText NoType() => new(Strings.Generate_NoType)
    {
        Steps = [Strings.Generate_NoTypeStep, Strings.Generate_AgainStep],
        Warning = true,
    };

    // The points and the Terrain level's height off Revit's thread, from what was read on it. Null when stopped or failed.
    private static (Computed? Computed, WorkEnd End) Compute(TerrainGrid grid, Inputs read, bool fromButton)
    {
        var (_, settings, ring, holes, house, address) = read;
        var computed = WorkWindow.Run(Strings.Generate_WindowTitle, Fill(Strings.Generate_Computing, 0), (steps, ct) =>
        {
            try
            {
                var points = LotTerrain.Compute(grid, ring, settings.InteriorStepMm, settings.EdgeStepMm, holes,
                    WorkWindow.Percent(steps, Strings.Generate_Computing), ct, budget: settings.MaxToposolidPoints);
                var level = LotTerrain.LevelAt(settings.TerrainLevelAt, points, grid, ring, house, holes, address);
                return Task.FromResult(new Computed(points, level, null));
            }
            catch (TerrainGridException e)
            {
                // Not logged: LotTerrain.Compute's step said it; the receipt says it to the user.
                return Task.FromResult(new Computed(null, null, e.Message));
            }
        }, out var end, fromButton ? null : Strings.Work_RefreshTerrainGoesOn);
        return (computed, end);
    }

    // A Toposolid from before stands as it was. A stop from Refresh or Settings says how to bring it up to date, as what
    // it is made from may have changed; a failure has no step, as running it again would likely fail again.
    private static (Result Result, ReceiptText Receipt) NotComputed(WorkEnd end, bool exists, bool fromButton) =>
        (end, exists) switch
        {
            (WorkEnd.Failed, false) => (Result.Failed, new ReceiptText(Strings.Generate_ComputeFailed) { Lines = [FetchAdvice.Jega], Warning = true }),
            (WorkEnd.Failed, true) => (Result.Failed, new ReceiptText(Strings.Generate_ComputeFailedKept) { Lines = [FetchAdvice.Jega], Warning = true }),
            (_, false) => (Result.Cancelled, new ReceiptText(Strings.Generate_Stopped) { Warning = true }),
            _ => (Result.Cancelled, new ReceiptText(Strings.Generate_StoppedKept)
            {
                Steps = fromButton ? [] : [Strings.Generate_StoppedKeptStep],
                Warning = true,
            }),
        };

    // The lot and the terrain are both placed by the site's anchor (LotOutline.Find), so where the import sits
    // doesn't matter: off the terrain is always a terrain too small for the lot.
    private static ReceiptText OffTerrain(string? why) => new(Strings.Generate_OffTerrain)
    {
        Lines = [Strings.Generate_OffTerrainWhy],
        Details = [why],
        Warning = true,
    };

    // What deleting the old one takes along: only those are worth a warning (most Toposolids have none). Spot
    // elevations and dimensions, tags, its subdivisions (Toposolids of their own) and families hosted on it; not
    // the old one itself.
    private static int Lost(Document doc)
    {
        var hung = new ElementMulticlassFilter([typeof(Dimension), typeof(IndependentTag), typeof(Toposolid), typeof(FamilyInstance)]);
        return ProjectStore.Marked(doc, Role, typeof(Toposolid))
            .Sum(old => old.GetDependentElements(hung).Count(id => id != old.Id));
    }

    // How long Revit takes over a Toposolid this size, beside the compute step, for a report on a slow one.
    private static ((Result Result, ReceiptText Receipt)? Failed, ToposolidMaker.Made? Made) Draw(Document doc, ModelState state,
        ToposolidPlan plan, bool fromButton) =>
        Core.Log.Step("draw", step =>
        {
            step.Add("edge", plan.Edge.Count);
            step.Add("points", plan.Points.Count);
            var notMade = ToposolidMaker.Rebuild(doc, state, plan, fromButton, out var built);
            // Create and AddPoints apart: their times decide MaxToposolidPoints, the budget.
            if (built?.PointsIn is { } sent)
            {
                step.Add("created", sent.Created);
                step.Add("create_ms", sent.CreateMs);
                step.Add("added", sent.Added);
                step.Add("add_ms", sent.AddMs);
                step.Add("add_refused", sent.AddRefused ? true : null);
                // The added points against Core on their own: off where Create's were not is AddPoints reading Z otherwise.
                step.Add("added_median_mm", sent.AddedOff is { } off ? Core.Log.Number(off.Median, "0.#") : null);
                step.Add("added_median_of", sent.AddedOff?.Count);
            }
            return (notMade, built);
        }, ("what", "toposolid"));
}
