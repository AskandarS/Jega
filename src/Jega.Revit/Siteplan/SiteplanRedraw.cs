using System.IO;
using Autodesk.Revit.DB;
using Jega.Core;
using Jega.Revit.Resources;
using static Jega.Revit.Ui;

namespace Jega.Revit;

// The site plan drawn again from what the model keeps (surroundings and terrain; nothing fetched) and imported in place
// of the old one, at its 0,0 and north. TurnFor gives the drawing the turn of the view it stands in, so its frame and
// texts lie straight there.
internal static class SiteplanRedraw
{
    public static bool Possible(Document doc) => SiteplanMark.Find(doc) is not null && ProjectStore.Has(doc, StoredBytes.SurroundingsName);

    public static string LanguageName(string culture) =>
        Config.Current.Languages.FirstOrDefault(l => Core.Language.Same(l.Culture, Core.Language.Of(culture)))?.Name ?? culture;

    // Degrees; a True North view shows a drawing imported turned straight.
    public static double TurnFor(ProjectOptions options, Placement target, View view) =>
        SiteplanTurn.For(options.SiteplanPaperStraight, IsTrueNorth(view), target.Frame.AngleToTrueNorth);

    public static bool IsTrueNorth(View view) =>
        view.get_Parameter(BuiltInParameter.PLAN_VIEW_NORTH)?.AsInteger() == ViewNorthCommand.TrueNorth;

    // $site's plan (its terrain for the spot elevations, if it has one), as Settings asks, at most as far as was
    // fetched. With the paper straight the frame fits the lot both north up and turned to true north, so it keeps its
    // frame and scale when its view switches between True and Project North.
    public static string Draw(ModelState state, ProjectOptions options, SiteContext site, string address, double turnDeg, Placement target) =>
        SiteplanDxf.Write(site, Request(state, options, site, address, turnDeg, target)).Dxf;

    private static SiteplanDxf.Request Request(ModelState state, ProjectOptions options, SiteContext site, string address, double turnDeg, Placement target) =>
        new(site.Terrain, site.Window(site.Margin(options.SiteplanMarginM)),
            SiteplanDxf.Look.Of(options, address, Core.Language.Current, state.Origin, turnDeg,
                options.SiteplanPaperStraight ? target.Frame.AngleToTrueNorth : 0));

    // What drawing, writing or importing the plan can meet; anything else is a fault in Jega, for the command's net.
    public static bool Failed(Exception e) => e is FormatException or InvalidOperationException or IOException or UnauthorizedAccessException
        or Autodesk.Revit.Exceptions.ApplicationException;

    // $import's texts as a redraw at its own turn would place them (DXF mm). Null when there is nothing kept to draw
    // from, or it can't be drawn (logged once): they are only a help to keep clear of.
    public static IReadOnlyList<SiteplanDxf.PlanText>? Texts(Document doc, ModelState state, ImportInstance import)
    {
        if (!ProjectStore.Has(doc, StoredBytes.SurroundingsName))
        {
            return null;
        }
        try
        {
            var site = ReadSite(doc, state);
            return SiteplanDxf.Texts(site, Request(state, state.Options, site, Address(doc, state), ProjectStore.ReadDrawnTurn(import), Target(import)));
        }
        catch (Exception e) when (Failed(e))
        {
            if (Core.Log.Once("site plan texts"))
            {
                JegaLog.Caught("Site plan texts for the terrain line labels", e);
            }
            return null;
        }
    }

    // Where the import stands: the redraw keeps it there.
    private static Placement Target(ImportInstance import) => Placement.At(SiteplanMark.AddressPoint(import), SiteplanMark.North(import));

    // What the model keeps of the plan, for the redraw and Export alike, so a new part of it can't reach only one.
    // Surroundings that can't be read throw StoredDataException, with why.
    public static SiteContext ReadSite(Document doc, ModelState state)
    {
        var site = ModelSite.Read(doc, state, SiteParts.Plan, swallows: false);
        return site.Lots is null ? throw ModelSite.Unreadable(site, StoredBytes.SurroundingsName) : site;
    }

    // The model's site plan drawn again in $view, at $target turned $turnDeg, in place of the old one.
    private static ImportInstance Redraw(Document doc, ModelState state, ProjectOptions options, ViewPlan view, Placement target, double turnDeg)
    {
        var site = ReadSite(doc, state);
        return SiteplanImport.FromText(doc, state, view, Draw(state, options, site, Address(doc, state), turnDeg, target), target, turnDeg);
    }

    private static string Address(Document doc, ModelState state) => state.Site?.Address ?? doc.Title;

    // Inside a transaction. Rotate Project North or Work Direction takes the import along, so its texts lie turned; the
    // site's place and north are kept, so the frame and terrain stay. Null when nothing to do or it failed (logged).
    public static string? Straighten(Document doc, ModelState state)
    {
        var options = state.Options;
        if (SiteplanMark.Find(doc) is not { } old || Unfitting(doc, options, old) is not var (view, target, wanted, moved, levelNote)
            || !ProjectStore.Has(doc, StoredBytes.SurroundingsName))
        {
            return null;
        }
        var drawn = ProjectStore.ReadDrawnTurn(old);
        try
        {
            var was = Trace(old);
            var from = View(doc, old)?.Name ?? "none";
            var made = Redraw(doc, state, options, view, target, wanted);
            Core.Log.Info($"Straightened in \"{view.Name}\" ({ViewNorth(view)}): drawn {Angles.Signed(drawn):0.###}° → {Angles.Signed(wanted):0.###}°; old {was}; new {Trace(made)}; moved {(moved ? $"from \"{from}\"" : "no")}");
            var said = moved ? Fill(Strings.Plan_LevelMoved, view.Name, view.GenLevel.Name) : Strings.Refresh_Straightened;
            return levelNote is null ? said : $"{said} {levelNote}";
        }
        catch (Exception e) when (Failed(e))
        {
            JegaLog.Caught("Straighten", e);
            return null;
        }
    }

    // Null when the drawing stands in the chosen level's plan with a turn that fits it, or it couldn't be drawn again
    // anyway. SiteTarget.Stale counts it, so the next command that places by the frame Refreshes (and Straightens) first.
    internal static (ViewPlan View, Placement Target, double Turn, bool Moved, string? LevelNote)? Unfitting(Document doc, ProjectOptions options, ImportInstance old)
    {
        if (!options.ImportSiteplan || !ProjectStore.Has(doc, StoredBytes.SurroundingsName))
        {
            return null;
        }
        var own = View(doc, old);
        if (OnLevel(doc, options, own) is not ({ } view, var levelNote))
        {
            return null;
        }
        var target = Target(old);
        var wanted = TurnFor(options, target, view);
        var moved = SiteplanView.Moves(own?.UniqueId, view.UniqueId);
        return !moved && SiteplanTurn.Fits(wanted, ProjectStore.ReadDrawnTurn(old)) ? null : (view, target, wanted, moved, levelNote);
    }

    // Inside a transaction, after the new options are written ($state has them) and their language spoken
    // (ProjectLanguage). $language, $layers: what changed, a summary line for each.
    public static IReadOnlyList<string> Run(Document doc, ModelState state, ProjectOptions options, bool language, bool layers)
    {
        if (SiteplanMark.Find(doc) is not { } old || !ProjectStore.Has(doc, StoredBytes.SurroundingsName))
        {
            return [Strings.Redraw_Nothing];
        }
        var own = options.ImportViewOnly && !old.ViewSpecific ? ViewOnly(doc, Level(old)) : View(doc, old);
        if (OnLevel(doc, options, own) is not ({ } view, var levelNote))
        {
            return [Strings.Redraw_NoView];
        }
        var target = Target(old);
        var turn = TurnFor(options, target, view);
        var was = Trace(old);
        var made = Redraw(doc, state, options, view, target, turn);
        // Logged to find a redraw that comes out turned (in a True North view, from true north to project north).
        Core.Log.Info($"Redraw in \"{view.Name}\" ({ViewNorth(view)}): old {was}; target {Angles.Signed(target.Frame.AngleToTrueNorth):0.###}°, drawn {Angles.Signed(turn):0.###}°; new {Trace(made)}; true north {Angles.Signed(Placement.FromProject(doc).Frame.AngleToTrueNorth):0.###}°");
        var said = new List<string>();
        if (language)
        {
            said.Add(Fill(Strings.Redraw_DoneLanguage, LanguageName(options.Language)));
        }
        if (!language || layers)
        {
            said.Add(Strings.Redraw_DoneLayers);
        }
        if (levelNote is not null)
        {
            said.Add(levelNote);
        }
        return said;
    }

    // Inside a transaction (Refresh): a deleted site plan drawn again where the site belongs (SiteTarget.Of), which
    // Refresh then lays the rest on. False when it can't be (logged): Refresh carries on with the terrain and says so.
    // $levelNote: the chosen level had no plan (OnLevel).
    public static bool AtTarget(Document doc, ModelState state, out string? levelNote)
    {
        levelNote = null;
        if (!ProjectStore.Has(doc, StoredBytes.SurroundingsName) || state.Frame is null
            || OnLevel(doc, state.Options, state.Options.ImportViewOnly ? ViewOnly(doc, (doc.ActiveView as ViewPlan)?.GenLevel?.Id) : AnyPlan(doc)) is not ({ } view, var note))
        {
            return false;
        }
        try
        {
            var target = SiteTarget.Of(doc, state);
            Redraw(doc, state, state.Options, view, target, TurnFor(state.Options, target, view));
            levelNote = note;
            return true;
        }
        catch (Exception e) when (Failed(e))
        {
            // Revit's own exceptions are ApplicationException, not System's. A failed redraw must not topple the whole
            // Refresh: the terrain and the rest still update.
            JegaLog.Caught("Redraw at target", e);
            return false;
        }
    }

    // For jega.log. The basic transform's turn beside the total one, to find a redraw in True North that shows turned
    // while the total reads right.
    internal static string Trace(ImportInstance import)
    {
        var at = SiteplanMark.AddressPoint(import);
        return Core.Log.Text(
            $"{Units.MmFromFeet(at.X):0},{Units.MmFromFeet(at.Y):0} mm, {Angles.Signed(Angles.ToDegrees(Transforms.NorthAngle(import.GetTotalTransform()))):0.###}° " +
            $"(basic {Angles.Signed(Angles.ToDegrees(Transforms.NorthAngle(import.GetTransform()))):0.###}°, view-specific {import.ViewSpecific})");
    }

    // For jega.log.
    internal static string ViewNorth(View view) => view.get_Parameter(BuiltInParameter.PLAN_VIEW_NORTH)?.AsInteger() is { } north
        ? north == ViewNorthCommand.TrueNorth ? "True North" : "Project North" : "no plan";

    // For a deleted site plan: no old import to go by.
    private static ViewPlan? AnyPlan(Document doc)
    {
        if (doc.ActiveView is ViewPlan { GenLevel: not null } active)
        {
            return active;
        }
        return FloorPlans(doc).FirstOrDefault();
    }

    private static bool Preferred(Document doc, ViewPlan v) => v.GetPrimaryViewId() == ElementId.InvalidElementId && ShowsImports(doc, v);

    // A template's own setting hides imports in the view, whatever the view says.
    public static bool ShowsImports(Document doc, View v) =>
        !v.AreImportCategoriesHidden && doc.GetElement(v.ViewTemplateId) is not View { AreImportCategoriesHidden: true };

    private static IEnumerable<ViewPlan> FloorPlans(Document doc) =>
        new FilteredElementCollector(doc).OfClass(typeof(ViewPlan)).Cast<ViewPlan>()
            .Where(v => !v.IsTemplate && v.ViewType == ViewType.FloorPlan && v.GenLevel is not null);

    // Read before the old import is deleted. Its own view if it shows in one only, not wherever Settings was opened
    // from. Also the view its turn is for (TurnFor).
    internal static ViewPlan? View(Document doc, ImportInstance old)
    {
        if (old.ViewSpecific && doc.GetElement(old.OwnerViewId) is ViewPlan { GenLevel: not null } owner)
        {
            return owner;
        }
        var level = Level(old);
        var active = doc.ActiveView is ViewPlan { GenLevel: not null } a ? a : null;
        if (active?.GenLevel.Id == level)
        {
            return active;
        }
        var plans = FloorPlans(doc).ToList();
        return plans.FirstOrDefault(v => v.GenLevel.Id == level) ?? active ?? plans.FirstOrDefault();
    }

    // Where a redraw made view-specific ("Only in that plan") goes without a view of its own: one that hides imports or
    // is dependent would lose it from sight (SiteplanView.ViewOnly). $level null: none to go by.
    private static ViewPlan? ViewOnly(Document doc, ElementId? level)
    {
        var plans = FloorPlans(doc).ToList();
        PlanView Plan(ViewPlan v) => new(v.UniqueId, v.GenLevel.UniqueId, Preferred(doc, v));
        var active = doc.ActiveView is ViewPlan { GenLevel: not null } a ? Plan(a) : null;
        var id = SiteplanView.ViewOnly(level is null ? null : doc.GetElement(level)?.UniqueId, active, [.. plans.Select(Plan)]);
        return plans.FirstOrDefault(v => v.UniqueId == id);
    }

    // The level SiteplanImport set (Properties' Work Plane), the one the import moves with; Element.LevelId only
    // without it.
    private static ElementId Level(ImportInstance import) =>
        import.get_Parameter(BuiltInParameter.IMPORT_BASE_LEVEL)?.AsElementId() is { } set && set != ElementId.InvalidElementId
            ? set
            : import.LevelId;

    // A plan of the level Settings chose (SiteplanView.For), else $fallback; Note: the receipt's line for the fallback.
    internal static (ViewPlan? View, string? Note) OnLevel(Document doc, ProjectOptions options, ViewPlan? fallback)
    {
        var plans = FloorPlans(doc).Select(v => new PlanView(v.UniqueId, v.GenLevel.UniqueId, Preferred(doc, v))).ToList();
        PlanView? current = fallback is { GenLevel: not null } f ? new(f.UniqueId, f.GenLevel.UniqueId) : null;
        var (id, noPlan) = SiteplanView.For(options.SiteplanLevel, current, plans);
        var view = id is null ? null : doc.GetElement(id) as ViewPlan;
        return (view, noPlan && view is not null ? Fill(Strings.Plan_LevelNoPlan, view.Name, view.GenLevel.Name) : null);
    }
}
