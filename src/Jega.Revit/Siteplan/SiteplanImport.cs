using System.IO;
using Autodesk.Revit.DB;
using Jega.Core;
using Jega.Revit.Resources;

namespace Jega.Revit;

// The site plan DXF into the model, in place of the one before: Load from Address and every redraw (SiteplanRedraw).
// Revit imports only from a file, so the DXF goes to a folder of its own in the temp folder first.
internal static class SiteplanImport
{
    // A fixed file name gives a fixed CAD type name, by which the import before is found and replaced.
    public const string Name = "Jega siteplan.dxf";

    // A new folder for one import in the temp folder (not made yet), and the DXF's path in it.
    public static (string Dir, string Path) TempFile()
    {
        var dir = Path.Combine(Path.GetTempPath(), "Jega", Guid.NewGuid().ToString("N"));
        return (dir, Path.Combine(dir, Name));
    }

    // The temp folder of one import; one left behind (Revit still reading it) is harmless.
    public static void TryDelete(string dir)
    {
        try
        {
            Directory.Delete(dir, recursive: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Not logged: only a temp folder left behind.
        }
    }

    // Inside a transaction: $dxf written to a temp file, imported (Import), the file deleted. $turnDeg: what the drawing
    // was turned.
    public static ImportInstance FromText(Document doc, ModelState state, ViewPlan view, string dxf, Placement target, double turnDeg)
    {
        var (dir, path) = TempFile();
        Directory.CreateDirectory(dir);
        File.WriteAllText(path, dxf);
        try
        {
            return Import(doc, state, view, path, target, turnDeg);
        }
        finally
        {
            TryDelete(dir);
        }
    }

    // Inside a transaction. The old import and its CAD type (never a linked DXF) go in one sub-transaction with the new
    // import, so a failed import puts the old one back. The turn already drawn into the DXF ($drawnTurnDeg) is taken off
    // the import's turn and stored on it.
    public static ImportInstance Import(Document doc, ModelState state, ViewPlan view, string dxfPath, Placement target, double drawnTurnDeg = 0)
    {
        using var step = new SubTransaction(doc);
        step.Start();
        try
        {
            var import = Replace(doc, state, view, dxfPath, target, drawnTurnDeg);
            if (step.Commit() != TransactionStatus.Committed)
            {
                throw new InvalidOperationException(Strings.Address_DxfNotImported);
            }
            return import;
        }
        catch
        {
            if (!step.HasEnded())
            {
                step.RollBack();
            }
            throw;
        }
    }

    private static ImportInstance Replace(Document doc, ModelState state, ViewPlan view, string dxfPath, Placement target, double drawnTurnDeg)
    {
        // The new one in the workset and phases of the one before.
        var inherited = Inherited.From(ProjectStore.Marked(doc, SiteplanMark.Role, typeof(ImportInstance)).FirstOrDefault());
        var old = ProjectStore.Marked(doc, SiteplanMark.Role, typeof(ImportInstance)).Cast<ImportInstance>()
            .Concat(new FilteredElementCollector(doc).OfClass(typeof(ImportInstance)).Cast<ImportInstance>()
                .Where(i => string.Equals(doc.GetElement(i.GetTypeId())?.Name, Name, StringComparison.OrdinalIgnoreCase)))
            .Where(i => !i.IsLinked).Select(i => i.GetTypeId()).Distinct().ToList();
        doc.Delete(old);
        var viewOnly = state.Options.ImportViewOnly;
        // Not oriented to the view: in a True North view Revit would first turn it by the project's angle, on top of
        // the turn below. Nor its lines straightened: by default Revit snaps lines within ~0.1° of an axis, boundaries
        // included.
        var options = new DWGImportOptions
        {
            Placement = ImportPlacement.Origin, Unit = ImportUnit.Millimeter, ThisViewOnly = viewOnly, OrientToView = false,
            AutoCorrectAlmostVHLines = false,
        };
        // In a True North view Revit turns a new import by true north on top of the turn below, and its transform
        // doesn't show it. So the view is set to Project North while importing, and put back after.
        var north = view.get_Parameter(BuiltInParameter.PLAN_VIEW_NORTH);
        var inTrueNorth = north is { IsReadOnly: false } && north.AsInteger() == ViewNorthCommand.TrueNorth;
        if (inTrueNorth)
        {
            north!.Set(ViewNorthCommand.ProjectNorth);
            doc.Regenerate();
        }
        ElementId id;
        try
        {
            if (!doc.Import(dxfPath, options, view, out id))
            {
                throw new InvalidOperationException(Strings.Address_DxfNotImported);
            }
        }
        finally
        {
            if (inTrueNorth)
            {
                north!.Set(ViewNorthCommand.TrueNorth);
            }
        }
        if (doc.GetElement(id) is not ImportInstance import)
        {
            throw new InvalidOperationException(Strings.Address_DxfNotImported);
        }
        // Turned and moved from where it actually landed, not as if it lay unturned at the origin: in a True North view
        // Revit can still turn a new import about the internal origin, OrientToView off or not. Logged when it does.
        doc.Regenerate();
        var landed = import.GetTotalTransform();
        var landedAt = landed.OfPoint(XYZ.Zero);
        var landedTurn = Angles.TurnDegrees(Transforms.NorthAngle(landed), 0);
        if (SiteMove.LandedOff(landedTurn, Units.MmOf(landedAt)))
        {
            Core.Log.Info($"Site plan import landed turned {Angles.Signed(landedTurn):0.###}° and {Units.MmFromFeet(Units.Flat(landedAt, XYZ.Zero)) / 1000:0.###} m off the origin in \"{view.Name}\"; put right.");
        }
        var turn = SiteMove.ImportTurn(target.Frame.AngleToTrueNorth, drawnTurnDeg, Transforms.NorthAngle(landed));
        // The DXF's 0,0 onto the site's, and onto its level. Revit may pin an origin-to-origin import; TurnAndMove unpins
        // it for both, as the level moves it too, and pins it again.
        var at = target.Point(0, 0, 0);
        ElementMove.TurnAndMove(doc, import, landedAt, Angles.ToRadians(turn), () => new XYZ(at.X - landedAt.X, at.Y - landedAt.Y, 0),
            viewOnly ? null : () => OnLevel(import, view));
        ProjectStore.Mark(import, SiteplanMark.Role, own: true);
        ProjectStore.WriteDrawnTurn(import, drawnTurnDeg);
        inherited?.To(import);
        // The setback line dashed with Revit's own pattern: its import shows the DXF's DASHED line type solid. The
        // layer is a subcategory of the import's own, so Visibility/Graphics can still change it.
        if (import.Category?.SubCategories is { } layers && layers.Contains(SiteplanLayers.Setback) && LineStyles.DashPattern(doc) is { } dash)
        {
            layers.get_Item(SiteplanLayers.Setback).SetLinePatternId(dash, GraphicsStyleType.Projection);
        }
        // The callers read its transform next: stale until regenerated.
        doc.Regenerate();
        return import;
    }

    // On the level of the plan it is imported in ($view, the one SiteplanRedraw.OnLevel chose), at no offset, so it moves
    // with that level, Terrain's too: imported origin to origin it would stay at Revit's 0. Only the height changes.
    // Revit not having it set is no reason to fail the import: logged, and it stays where it landed.
    private static void OnLevel(ImportInstance import, ViewPlan view)
    {
        var (level, offset) = (import.get_Parameter(BuiltInParameter.IMPORT_BASE_LEVEL), import.get_Parameter(BuiltInParameter.IMPORT_BASE_LEVEL_OFFSET));
        static string State(Parameter? p) => p is null ? "missing" : p.IsReadOnly ? "read-only" : "ok";
        var (baseLevel, atOffset) = (State(level), State(offset));
        if (view.GenLevel is { } on && level is { IsReadOnly: false } && offset is { IsReadOnly: false })
        {
            try
            {
                // Set says false, not throws, for a value Revit won't take.
                (baseLevel, atOffset) = (level.Set(on.Id) ? "set" : "refused", offset.Set(0) ? "set" : "refused");
                if (baseLevel == "set" && atOffset == "set")
                {
                    return;
                }
            }
            catch (Exception e) when (e is Autodesk.Revit.Exceptions.ArgumentException or Autodesk.Revit.Exceptions.InvalidOperationException)
            {
                JegaLog.Caught(nameof(SiteplanImport), e);
                return;
            }
        }
        Core.Log.Warn("Site plan import: Base Level not set", ("view", view.Name), ("level", view.GenLevel?.Name ?? "none"),
            ("base_level", baseLevel), ("offset", atOffset));
    }
}
