using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Jega.Core;
using Jega.Revit.Resources;
using static Jega.Revit.Ui;

namespace Jega.Revit;

// Lines up what Jega has put in the model with the site. True north and the Survey Point are never set here, and
// only what's already there is made again: Refresh never adds what wasn't switched on. One Undo takes it all back.
[Transaction(TransactionMode.Manual)]
public class RefreshCommand : JegaCommand
{
    protected override string Button => Strings.Ribbon_Refresh;

    protected override Result Run(ExternalCommandData data, Document doc, ModelState state)
    {
        var (result, receipt, _, _) = Run(doc, state);
        if (receipt is not null)
        {
            Receipt(receipt);
        }
        return result;
    }

    // For the button and Settings' OK. No receipt when the user cancelled: nothing was done. PutBack: an import moved by
    // hand was put back, which a quiet Refresh first must still say. $State: the model's state after it, $state when
    // nothing was done or Revit rolled it back.
    internal static (Result Result, ReceiptText? Receipt, bool PutBack, ModelState State) Run(Document doc, ModelState state)
    {
        // Any view; named in jega.log with its north.
        var view = doc.ActiveView;
        if (!StoredTerrain.TryGet(doc, out var stored, out var grid, out var problem))
        {
            return (Result.Cancelled, new ReceiptText(problem) { Warning = true }, false, state);
        }

        var report = new RefreshReport();
        var problems = report.Problems;
        var options = state.Options;
        var before = LogState(doc, state);
        // Every import to jega.log, to tell none marked from two or a copy (in a shared model the mark can go missing
        // until a sync).
        if (options.ImportSiteplan && SiteplanMark.Find(doc) is null)
        {
            Core.Log.Info(ProjectStore.TraceImports(doc, SiteplanMark.Role));
        }
        // After an explode the geometry left behind stays the user's to tidy.
        var exploded = LotOutline.Exploded(doc);
        if (Redraw(doc, state, stored.FileName, exploded) is not { } redraw)
        {
            return (Result.Cancelled, null, false, state);
        }

        TerrainMarks.Prepare(doc, state, problems);
        var masses = Masses(doc, state);
        using var group = new TransactionGroup(doc, Strings.Undo_Refresh);
        group.Start();
        // The site laid by FollowAnchor: what the rest of Refresh and its receipt read.
        var laid = state;
        void Refresh()
        {
            // First, so all that follows (frame, terrain) lines up to it.
            string? levelNote = null;
            var redrawn = redraw && SiteplanRedraw.AtTarget(doc, state, out levelNote);
            // The put-back said only when it was moved by hand: a site plan that jumps back looks like a fault otherwise.
            (var followed, var movedBack, laid) = Laying.FollowAnchor(doc, state, problems);
            var straightened = SiteplanRedraw.Straighten(doc, laid);
            // No drawing to put back: the rest follows the anchor all the same.
            var noImport = SiteplanMark.Find(doc) is null;
            var reload = RefreshPlan.Reload(options, laid.Site, stored.FileName, !noImport, exploded);
            var placement = Placement.Get(doc, laid);
            TerrainMarks.Draw(doc, laid, problems);
            report = report with
            {
                Redrawn = redrawn, LevelNote = levelNote, Followed = followed, MovedBack = movedBack, Straightened = straightened, NoImport = noImport,
                Reload = reload,
            };
            DrawMasses(doc, laid, masses, placement, report);
        }
        if (!Transactions.InTransaction(doc, Strings.Undo_Refresh, Refresh))
        {
            return (Result.Failed, Receipts.RevitStopped(Strings.Ribbon_Refresh), false, state);
        }
        var afterPlace = LogState(doc, laid);
        // Said rather than the bare "no site plan"; AtTarget logged why.
        if (redraw && !report.Redrawn)
        {
            problems.Add(Strings.Refresh_RedrawFailed);
        }
        // For jega.log, in its own words: the receipt's are the user's language.
        var toposolidLog = "none";
        if (LotTerrainCommand.Exists(doc))
        {
            (toposolidLog, report) = GenerateToposolid(doc, laid, report);
        }
        group.Assimilate();
        var after = LogState(doc, laid);
        var movedBackLog = report.MovedBack is null ? "no" : "yes";
        var straightenedLog = report.Straightened is null ? "no" : "yes";
        Core.Log.Info($"Refresh in \"{view.Name}\" ({SiteplanRedraw.ViewNorth(view)}); " +
            $"anchor {options.SiteAnchor}\n" +
            $"  before: {before}\n  placed: {afterPlace}\n  after:  {after}\n" +
            $"  moved back: {movedBackLog}; straightened: {straightenedLog}; " +
            $"Toposolid: {toposolidLog}");
        return (Result.Succeeded, ReceiptOf(doc, laid, report, exploded, stored.FileName, grid), report.MovedBack is not null, laid);
    }

    // The import, frame, target and true north before and after, in jega.log: a Refresh that moves the site can then be
    // traced from one report.
    private static string LogState(Document doc, ModelState now)
    {
        var import = SiteplanMark.Find(doc);
        var target = SiteTarget.Of(doc, now).Frame;
        var targetLog = Core.Log.Text($"{target.Origin.X:0},{target.Origin.Y:0} mm, {Angles.Signed(target.AngleToTrueNorth):0.###}°");
        var trueNorth = Angles.Signed(Placement.FromProject(doc).Frame.AngleToTrueNorth);
        return Core.Log.Text($"import {ImportLog(import)}; frame {FrameLog(now.Frame)}; target {targetLog}; true north {trueNorth:0.###}°");
    }

    private static string ImportLog(ImportInstance? import)
    {
        if (import is null)
        {
            return "none";
        }
        var at = SiteplanMark.AddressPoint(import);
        var north = Angles.Signed(Angles.ToDegrees(SiteplanMark.North(import)));
        var drawn = Angles.Signed(ProjectStore.ReadDrawnTurn(import));
        return Core.Log.Text($"{Units.MmFromFeet(at.X):0},{Units.MmFromFeet(at.Y):0} mm, {north:0.###}° (drawn {drawn:0.###}°)");
    }

    private static string FrameLog((double X, double Y, double Angle)? frame) =>
        frame is { } f
            ? Core.Log.Text($"{Units.MmFromFeet(f.X):0},{Units.MmFromFeet(f.Y):0} mm, {Angles.Signed(Angles.ToDegrees(f.Angle)):0.###}°")
            : "none";

    // A deleted site plan is offered back, asked before the work starts. False when not offered; null for Cancel.
    private static bool? Redraw(Document doc, ModelState state, string from, bool exploded)
    {
        if (!RefreshPlan.OfferRedraw(state, from, SiteplanMark.Find(doc) is not null, exploded, _declinedRedraw.Has(doc),
            ProjectStore.Has(doc, StoredBytes.SurroundingsName)))
        {
            return false;
        }
        // A no is remembered for the session, so a deliberate delete (terrain only) isn't nagged at every Refresh.
        // Cancel stops Refresh before anything is done, and is asked again next time.
        if (AskRedraw(state.Site!.Address) is not { } answer)
        {
            return null;
        }
        if (!answer)
        {
            _declinedRedraw.Add(doc, true);
        }
        return answer;
    }

    // Triangles null: not shown, or Problem (and Why, its details) says why there are none.
    private sealed record PreparedMasses(IReadOnlyList<BuildingTriangles>? Triangles, string? Problem, string? Why);

    // The masses' triangles before the group, off Revit's thread; drawn in it. Stopped: left as they are, and said.
    private static PreparedMasses Masses(Document doc, ModelState state)
    {
        if (!ContextMasses.Shown(doc))
        {
            return new PreparedMasses(null, null, null);
        }
        var (buildings, unreadable) = ContextMasses.Stored(doc, state);
        var end = WorkEnd.Done;
        IReadOnlyList<BuildingTriangles>? masses = null;
        if (buildings is not null)
        {
            masses = ContextMasses.Compute(buildings, state.Options.ContextIncludesLot, out end, Strings.Work_RefreshGoesOn);
        }
        var why = RefreshPlan.Masses(buildings is not null, masses is not null, end, unreadable is not null);
        // A failure comes back at every Refresh: running it again won't help, so the advice is in the receipt.
        var problem = why switch
        {
            MassesProblem.Failed => $"{Strings.Refresh_ContextFailed} {FetchAdvice.Jega}",
            MassesProblem.Stopped => Strings.Refresh_ContextStopped,
            MassesProblem.Unreadable => Strings.Refresh_ContextUnreadable,
            _ => null,
        };
        return new PreparedMasses(masses, problem, why == MassesProblem.Unreadable ? unreadable : null);
    }

    // Inside Refresh's transaction.
    private static void DrawMasses(Document doc, ModelState laid, PreparedMasses masses, Placement placement, RefreshReport report)
    {
        if (masses.Triangles is not null)
        {
            var (made, refused) = ContextMasses.Build(doc, masses.Triangles, placement, Dvr90.AtRevitZero(doc, laid).Mm);
            report.Lines.Add(refused > 0 ? Fill(Strings.Refresh_ContextSkipped, made, refused) : Fill(Strings.Refresh_Context, made));
        }
        else if (masses.Problem is not null)
        {
            report.Problems.Add(masses.Problem);
            if (masses.Why is not null)
            {
                report.Lines.Add(masses.Why);
            }
        }
    }

    // Generate decides whether it is kept, moved or made again. The log's words, and the report with its receipt.
    private static (string Log, RefreshReport Report) GenerateToposolid(Document doc, ModelState laid, RefreshReport report)
    {
        var was = ProjectStore.Marked(doc, LotTerrainCommand.Role, typeof(Toposolid)).FirstOrDefault();
        var (wasId, wasBuilt) = (was?.Id, was is null ? null : ProjectStore.ReadBuilt(was));
        var (result, receipt) = LotTerrainCommand.Generate(doc, laid);
        var now = ProjectStore.Marked(doc, LotTerrainCommand.Role, typeof(Toposolid)).FirstOrDefault();
        // Moved (with the site, or up or down) records it again; kept as it is doesn't.
        var outcome = RefreshPlan.Toposolid(result == Result.Succeeded, now?.Id == wasId,
            now is not null && ProjectStore.ReadBuilt(now) != wasBuilt);
        var done = outcome switch
        {
            ToposolidOutcome.NotDone => result.ToString(),
            ToposolidOutcome.MadeAgain => "made again",
            ToposolidOutcome.Moved => "moved",
            _ => "kept",
        };
        var log = done + (receipt.Warning ? ", with a warning" : "");
        if (RefreshPlan.ToposolidProblem(outcome, receipt.Warning))
        {
            report.Problems.Add(receipt.Result);
            return (log, report with { ToposolidProblem = receipt });
        }
        report.Lines.AddRange(receipt.KeyDetails.OfType<string>());
        // Made again: its lines too (the cap's deviation, the address's parcel only), or they hide behind Refresh's
        // headline. Kept: not, or every Refresh repeats them.
        List<string> lines = outcome == ToposolidOutcome.MadeAgain
            ? [.. receipt.Lines.OfType<string>().Where(l => l != receipt.Result && !receipt.KeyDetails.Contains(l))]
            : [];
        return (log, report with { Toposolid = receipt.Result, ToposolidLines = lines });
    }

    // What one Refresh did. Problems the user must act on go first; Lines are for the details.
    private sealed record RefreshReport
    {
        public List<string> Problems { get; } = [];

        public List<string> Lines { get; } = [];

        public bool Redrawn { get; init; }

        public string? LevelNote { get; init; }

        // The site moved or turned with its anchor: the news of the Refresh, so a line, not a detail.
        public string? Followed { get; init; }

        public string? MovedBack { get; init; }

        public string? Straightened { get; init; }

        public bool NoImport { get; init; }

        public bool Reload { get; init; }

        public string? Toposolid { get; init; }

        public IReadOnlyList<string> ToposolidLines { get; init; } = [];

        public ReceiptText? ToposolidProblem { get; init; }

        public bool HasToposolid => Toposolid is not null || ToposolidProblem is not null;
    }

    // $from: the terrain's file or address.
    private static ReceiptText ReceiptOf(Document doc, ModelState state, RefreshReport done, bool exploded, string from, TerrainGrid grid)
    {
        var options = state.Options;
        var (problems, toposolidProblem) = (done.Problems, done.ToposolidProblem);
        // Refresh is often the step before a Toposolid. What can be done next as lines, as Load from Address says them;
        // numbered steps only for what must be done.
        List<string> steps = [.. toposolidProblem?.Steps ?? []];
        var next = Receipts.Next(doc, state, done.HasToposolid, floorSaid: toposolidProblem?.Next.Contains(Receipts.FloorLine(state)) ?? false);
        // A lot boundary that couldn't follow the site (FollowAnchor: edited by hand, or off the lot already).
        if (LotEdgeCommand.Stale(doc, state))
        {
            steps.Add(Strings.Refresh_LotEdgeStep);
        }
        var point = AnchorPoint.PointName(options);
        return new ReceiptText(RefreshPlan.Headline(problems.Count > 0, done.NoImport, exploded, options.SiteAnchor) switch
        {
            RefreshHeadline.Problem => problems[0],
            RefreshHeadline.Exploded => Fill(Strings.Refresh_Exploded, point),
            RefreshHeadline.NoImport => Fill(Strings.Refresh_NoImport, point),
            RefreshHeadline.DoneShared => Strings.Refresh_DoneShared,
            _ => Fill(Strings.Refresh_Done, point),
        })
        {
            Lines = [.. problems.Skip(1), problems.Count > 0 ? Strings.Refresh_Rest : null,
                done.Followed, done.Redrawn ? Strings.Refresh_Redrawn : null, done.LevelNote, done.Reload ? Strings.Refresh_ReloadSameAddress : null,
                done.MovedBack, done.Straightened, done.Toposolid, .. done.ToposolidLines, Receipts.Levels(doc, state), .. toposolidProblem?.Lines ?? []],
            Steps = steps,
            Next = [.. toposolidProblem?.Next ?? [], .. next],
            Details = [Fill(Strings.Refresh_From, from), .. Receipts.Terrain(doc, state, grid), .. done.Lines, .. toposolidProblem?.Details ?? []],
            Warning = problems.Count > 0,
        };
    }

    // Declined this session (the value is never read); a reopened model is a new Document, and is offered again.
    private static readonly Core.WhileOpen<Document, bool> _declinedRedraw = PerDocument.Map<bool>();

    // True draws it again; false refreshes the terrain alone; null for Cancel or Esc.
    private static bool? AskRedraw(string address) =>
        AskYesNo(Strings.Refresh_RedrawAsk, Fill(Strings.Refresh_RedrawAskContent, address),
            (Strings.Refresh_RedrawYes, Strings.Refresh_RedrawYesNote), (Strings.Refresh_RedrawNo, Strings.Refresh_RedrawNoNote));
}
