using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Jega.Core;
using Jega.Revit.Resources;
using static Jega.Revit.Ui;

namespace Jega.Revit;

// What Generate Terrain read and computed. Model points in feet, holes in CSV mm, LevelDvr90 and Dvr90 (Revit 0's)
// in mm. LevelFellBack: Settings' point wasn't there; EdgeSent: how many of Points are edge points. The first AtCreate
// go to Toposolid.Create, the rest to AddPoints. LeftOut: inside nodes not sent, to measure the Toposolid at.
internal sealed record ToposolidPlan(ToposolidType Type, ProjectOptions Settings, List<XYZ> Corners, List<IReadOnlyList<PointMm>> Holes,
    Placement Placement, List<XYZ> Points, int AtCreate, List<XYZ> Edge, EdgeLine Line, double Lowest, double LevelZ, double LevelDvr90,
    bool LevelFellBack, string Inputs, double Dvr90, bool FromSurvey, int EdgeSent, List<XYZ> LeftOut)
{
    public List<XYZ> Created => Points.GetRange(0, AtCreate);

    public List<XYZ> Added => Points.GetRange(AtCreate, Points.Count - AtCreate);
}

// The Toposolid made in Revit from the points Core computed, on its own type.
internal static class ToposolidMaker
{
    // What Rebuild made, for the receipt: the Terrain level, the Toposolid's type, the shift Revit's heights needed (mm),
    // the edge measured (mm), and Revit's warnings; for the log, the edge as Revit made it and the median the shift was
    // decided by (ToposolidCheck.Shift).
    internal sealed record Made(Level Level, ToposolidType Type, double Shift, EdgeCheck Check, WarningCollector Warnings,
        EdgeCheck AsMade, (double Median, int Count) Measured, PointsIn PointsIn);

    // The points handed to Toposolid.Create and to AddPoints after it, and how long each took (ms), for the log.
    // AddRefused: Revit refused AddPoints, and the Toposolid is Create's alone. AddedOff: ToposolidCheck.Shift at the
    // points added, apart from Create's, which the shift was taken from.
    internal sealed record PointsIn(int Created, long CreateMs, int Added, long AddMs, bool AddRefused, (double Median, int Count)? AddedOff);

    // Makes the Toposolid again, deleting the one before, as one Undo. Null when that worked ($made says how); when
    // Revit refused it, the result to hand back: the retry over the whole lot without holes, or the failure.
    public static (Result Result, ReceiptText Receipt)? Rebuild(Document doc, ModelState state, ToposolidPlan plan, bool fromButton, out Made? made)
    {
        made = null;
        var warnings = new WarningCollector();
        Made? built = null;
        // Revit refusing the Toposolid: kept to say why, once the transactions are rolled back. One gone (deleted as the
        // first transaction committed) isn't refused, whichever Revit type it derives from: it goes on to the catch below.
        Exception? refused = null;
        bool Revit(Action body)
        {
            try
            {
                body();
                return true;
            }
            catch (Exception e) when (e is Autodesk.Revit.Exceptions.ArgumentException or Autodesk.Revit.Exceptions.InvalidOperationException
                                          && e is not Autodesk.Revit.Exceptions.InvalidObjectException)
            {
                JegaLog.Caught(nameof(ToposolidMaker), e);
                refused = e;
                return false;
            }
        }
        // Three transactions: AddPoints in one between, so Revit refusing the points added, thrown or as an error posted
        // at the commit, gives up those alone; in one with Create it would take the Toposolid along.
        using var group = new TransactionGroup(doc, Strings.Undo_GenerateTerrain);
        group.Start();
        Drawn? drawn = null;
        var committed = Transactions.InTransaction(doc, Strings.Undo_GenerateTerrain, () =>
        {
            var inherited = DeleteBefore(doc);
            return Revit(() => drawn = Draw(doc, plan, inherited));
        }, warnings);
        if (committed && drawn is { } first)
        {
            try
            {
                var sent = Add(first, plan, warnings);
                committed = Transactions.InTransaction(doc, Strings.Undo_GenerateTerrain, () => Revit(() => built = Finish(doc, plan, first, sent, warnings)), warnings);
            }
            catch (Autodesk.Revit.Exceptions.InvalidObjectException e)
            {
                // Gone as the first transaction committed ("Delete Element(s)" in Revit's dialog): Revit stopped it,
                // not refused it, so not tried again without holes.
                JegaLog.Caught(nameof(ToposolidMaker), e);
                committed = false;
            }
        }
        if (refused is { } revit)
        {
            group.RollBack();
            return Refused(doc, state, plan.Holes.Count, fromButton, revit);
        }
        if (!committed)
        {
            group.RollBack();
            return (Result.Failed, Receipts.RevitStopped(Strings.Ribbon_GenerateTerrain));
        }
        group.Assimilate();
        made = built;
        if (built is not null)
        {
            ToposolidVertices.Log("as Revit made it", plan.Edge.Count, built.AsMade, shift: built.Measured, edgeSent: plan.EdgeSent);
            ToposolidVertices.Log("made", plan.Edge.Count, built.Check);
            // Only measured and logged: a fault in Revit's geometry here mustn't cost the receipt of a Toposolid made.
            if (plan.LeftOut.Count > 0 && drawn?.Solid is { IsValidObject: true } solid)
            {
                try
                {
                    ToposolidVertices.LogBetween(solid, plan.LeftOut);
                }
                catch (Autodesk.Revit.Exceptions.ApplicationException e)
                {
                    JegaLog.Caught(nameof(ToposolidVertices), e);
                }
            }
        }
        return null;
    }

    // The one before goes; its workset and demolished phase go to the new one, in the model's first phase.
    private static Inherited DeleteBefore(Document doc)
    {
        var before = ProjectStore.Marked(doc, LotTerrainCommand.Role, typeof(Toposolid));
        var inherited = Inherited.Standing(doc, before.FirstOrDefault());
        doc.Delete(before.Select(e => e.Id).ToList());
        // Copies the user made of it stay (ProjectStore.Copies): said, so one that went missing can be traced.
        Core.Log.Info($"Toposolid: {before.Count} of Jega's deleted, {ProjectStore.Copies(doc, LotTerrainCommand.Role, typeof(Toposolid))} copies left alone");
        return inherited;
    }

    // The Toposolid as Create made it, on its level and type, and what the rest needs of it: the shift its heights
    // needed (mm), the median that was decided by, what it inherits of the one before, and how long Create took (ms).
    private sealed record Drawn(Toposolid Solid, Level On, ToposolidType Type, double Shift, (double Median, int Count) Measured,
        Inherited Inherited, long CreateMs);

    private static List<XYZ> Lifted(List<XYZ> points, double dz) => points.Select(p => new XYZ(p.X, p.Y, p.Z + dz)).ToList();

    // In Rebuild's first transaction: Toposolid.Create with the plan's Created; Revit's refusal is thrown.
    private static Drawn Draw(Document doc, ToposolidPlan plan, Inherited inherited)
    {
        var (settings, corners, holes, placement, lowest) = (plan.Settings, plan.Corners, plan.Holes, plan.Placement, plan.Lowest);
        // The outline and the points, as Revit's own "Create from import". On its own level at the lowest point: a
        // Toposolid's bottom is flat, one type thickness below where it starts, and a point below that fails as "too thin".
        var on = TerrainLevel.At(doc, lowest);
        var type = TerrainType(doc, plan.Type, settings.ToposolidThicknessMm);
        doc.Regenerate();
        var loop = LotOutline.Loop(doc, corners, on.ProjectElevation);
        // The holes as more loops of the same profile, so Revit leaves them out (no point lies inside them).
        var holeLoops = holes.Select(h => LotOutline.Loop(doc, h.Select(p => placement.Point(p.X, p.Y, 0)).ToList(), on.ProjectElevation)).ToList();
        var created = plan.Created;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        Toposolid Build(double dz)
        {
            var solid = Toposolid.Create(doc, [loop, .. holeLoops], Lifted(created, dz), type.Id, on.Id);
            doc.Regenerate();
            return solid;
        }
        // Checked against Core at Create's points on a vertex of their own, before any are added: Create's reading of
        // the Z is what this corrects. All off by the same amount, Revit read it from somewhere else than Revit's 0.
        double shift = 0;
        var solid = Build(0);
        var measured = ToposolidVertices.Shift(solid, created);
        if (ToposolidCheck.Shifted(measured.Median))
        {
            shift = -measured.Median;
            doc.Delete(solid.Id);
            solid = Build(Units.FeetFromMm(shift));
        }
        return new Drawn(solid, on, type, shift, measured, inherited, clock.ElapsedMilliseconds);
    }

    // The plan's Added, in a transaction of its own between Create's and Finish's: refused, thrown or as an error
    // posted at the commit, only they are rolled back, and the Toposolid from Create stands as it was made. Lifted by
    // Create's shift; whether they needed it is measured at them alone (AddedOff).
    private static PointsIn Add(Drawn drawn, ToposolidPlan plan, WarningCollector warnings)
    {
        var (solid, added) = (drawn.Solid, plan.Added);
        if (added.Count == 0)
        {
            return new PointsIn(plan.AtCreate, drawn.CreateMs, 0, 0, false, null);
        }
        var clock = System.Diagnostics.Stopwatch.StartNew();
        (double Median, int Count)? off = null;
        bool Body()
        {
            solid.GetSlabShapeEditor().AddPoints(Lifted(added, Units.FeetFromMm(drawn.Shift)));
            solid.Document.Regenerate();
            off = ToposolidVertices.Shift(solid, added);
            return true;
        }
        // Its warnings are said only when the points stay.
        var own = new WarningCollector();
        var errors = new RollBackOnErrors(own);
        try
        {
            if (Transactions.InTransaction(solid.Document, Strings.Undo_GenerateTerrain, Body, errors, quiet: true))
            {
                warnings.Messages.UnionWith(own.Messages);
                return new PointsIn(plan.AtCreate, drawn.CreateMs, added.Count, clock.ElapsedMilliseconds, false, off);
            }
            Core.Log.Info($"Toposolid: Revit gave up the {added.Count} points added after Create as they were committed: {errors.Error ?? "no error said"}");
        }
        // Any of Revit's: AddPoints throws Argument or InvalidOperation, its regeneration others, and their transaction
        // alone rolls back. The Toposolid gone is Rebuild's to say.
        catch (Autodesk.Revit.Exceptions.ApplicationException e) when (e is not Autodesk.Revit.Exceptions.InvalidObjectException)
        {
            JegaLog.Caught(nameof(ToposolidMaker), e);
        }
        return new PointsIn(plan.AtCreate, drawn.CreateMs, added.Count, clock.ElapsedMilliseconds, true, null);
    }

    // In Rebuild's last transaction; Revit's refusal is thrown. LevelTo measures at the points the Toposolid has: Create's
    // alone when AddPoints was refused, so the median isn't taken where it has no vertex.
    private static Made Finish(Document doc, ToposolidPlan plan, Drawn drawn, PointsIn sent, WarningCollector warnings)
    {
        var solid = drawn.Solid;
        var asMade = ToposolidVertices.Check(solid, plan.Line);
        if (!ToposolidCheck.Unmoved(Units.MmFromFeet(plan.LevelZ - plan.Lowest)))
        {
            ExistingToposolid.LevelTo(doc, solid, plan.LevelZ, sent.AddRefused ? plan.Created : plan.Points);
        }
        var check = ToposolidVertices.Check(solid, plan.Line);
        ProjectStore.Mark(solid, LotTerrainCommand.Role, own: true);
        drawn.Inherited.To(solid);
        ToposolidRecord.Record(solid, sent.AddRefused ? ToposolidInputs.Coarse(plan.Inputs) : plan.Inputs, plan.Dvr90);
        return new Made(drawn.On, drawn.Type, drawn.Shift, check, warnings, asMade, drawn.Measured, sent);
    }

    // Revit refused it ($revit says why). With $holes: tried again over the whole lot.
    private static (Result Result, ReceiptText Receipt) Refused(Document doc, ModelState state, int holes, bool fromButton, Exception revit)
    {
        if (holes == 0)
        {
            return (Result.Failed, new ReceiptText(Strings.Generate_Failed)
            {
                Lines = [Strings.Generate_FailedWhy],
                Details = [Fill(Strings.Receipt_Revit, revit.Message)],
                Warning = true,
            });
        }
        // Tried again over the whole lot, and that is the headline, as it isn't the lot's real shape. The
        // rollback left the old Toposolid standing, so the user's first answer is passed on (asked: true)
        // rather than asked again. Revit's reason, always English, is left to the log: the headline says it.
        var (again, receipt) = LotTerrainCommand.Generate(doc, state, withHoles: false, fromButton, asked: true);
        if (again != Result.Succeeded)
        {
            return (again, receipt);
        }
        return (again, receipt with
        {
            Result = holes == 1 ? Strings.Generate_WholeLotOne : Fill(Strings.Generate_WholeLot, holes),
            Lines = [receipt.Result, .. receipt.Lines],
            Steps = [Strings.Generate_CutByHand, .. receipt.Steps],
            Warning = true,
        });
    }

    // Jega's own type, a copy of the default cut to one layer as thick as Settings say, so the earth under the terrain
    // is that, not down to some level. The thickness follows Settings every run; the material is the user's once made.
    private static ToposolidType TerrainType(Document doc, ToposolidType source, int thicknessMm)
    {
        var name = Config.Current.Revit.ToposolidType;
        var type = new FilteredElementCollector(doc).OfClass(typeof(ToposolidType)).Cast<ToposolidType>().FirstOrDefault(t => t.Name == name)
                   ?? (ToposolidType)source.Duplicate(name);
        // The type's own structure, cut down to its thickest layer at the thickness: a new structure from scratch
        // has settings (end caps) a Toposolid refuses.
        if (type.GetCompoundStructure() is { } structure && structure.GetLayers().MaxBy(l => l.Width) is { } layer
            && (structure.GetLayers().Count != 1 || Math.Abs(Units.MmFromFeet(layer.Width) - thicknessMm) > Core.Tolerances.LayerThicknessMm))
        {
            layer.Width = Units.FeetFromMm(thicknessMm);
            structure.SetLayers([layer]);
            type.SetCompoundStructure(structure);
        }
        return type;
    }

    // Revit's warnings (overlaps, lines slightly off axis) taken out of its dialog and listed in the summary,
    // each kind once. Errors are left to Revit.
    internal sealed class WarningCollector : IFailuresPreprocessor
    {
        public HashSet<string> Messages { get; } = [];

        public FailureProcessingResult PreprocessFailures(FailuresAccessor failures)
        {
            foreach (var f in failures.GetFailureMessages().Where(f => f.GetSeverity() == FailureSeverity.Warning))
            {
                Messages.Add(f.GetDescriptionText());
                failures.DeleteWarning(f);
            }
            return FailureProcessingResult.Continue;
        }
    }

    // The project's default Toposolid type, or else the first one by name.
    public static ToposolidType? DefaultType(Document doc) =>
        doc.GetElement(doc.GetDefaultFamilyTypeId(new ElementId(BuiltInCategory.OST_Toposolid))) as ToposolidType
        ?? new FilteredElementCollector(doc).OfClass(typeof(ToposolidType)).Cast<ToposolidType>().OrderBy(t => t.Name).FirstOrDefault();
}
