using Autodesk.Revit.DB;
using Jega.Revit.Resources;
using static Jega.Revit.Ui;

namespace Jega.Revit;

// Inside the user's own edit of a line, so the labels follow the lines and Undo takes both back together. Optional,
// so a model opened without Jega gives no warning.
internal sealed class TerrainLineUpdater(AddInId addin) : IUpdater
{
    private readonly UpdaterId _id = new(addin, new Guid("92a64d07-eeba-4e3a-be9d-88cd2635cca9"));

    public static void Register(AddInId addin)
    {
        var updater = new TerrainLineUpdater(addin);
        UpdaterRegistry.RegisterUpdater(updater, true);
        var lines = new ElementCategoryFilter(BuiltInCategory.OST_Lines);
        UpdaterRegistry.AddTrigger(updater._id, lines, Element.GetChangeTypeElementAddition());
        UpdaterRegistry.AddTrigger(updater._id, lines, Element.GetChangeTypeAny());
        UpdaterRegistry.AddTrigger(updater._id, lines, Element.GetChangeTypeElementDeletion());
    }

    // At Revit's shutdown; Register may not have got as far as making it.
    public static void Unregister(AddInId addin)
    {
        var id = new TerrainLineUpdater(addin)._id;
        if (UpdaterRegistry.IsUpdaterRegistered(id))
        {
            UpdaterRegistry.UnregisterUpdater(id);
        }
    }

    // An updater can't show a dialog: what went wrong is kept per document, for the next Terrain Line or Refresh in
    // that model to show, not another one open beside it.
    private static readonly Core.WhileOpen<Document, string> Problems = PerDocument.Map<string>();

    // Cleared as it is taken, so it is said once.
    public static string? TakeProblem(Document doc) => Problems.Take(doc);

    public void Execute(UpdaterData data)
    {
        var doc = data.GetDocument();
        try
        {
            // A family has no terrain lines (and no language).
            if (doc.IsFamilyDocument)
            {
                return;
            }
            // Neither of Jega's line styles in the model: no terrain line and no seed, so nothing to do. Asked first, as
            // this runs on every line drawn in every project, Jega's or not.
            var styles = LineStyles.TerrainLineStyles(doc);
            if (styles.Count == 0)
            {
                return;
            }
            // The labels in this document's language (usually the active project's), then back to the one spoken.
            var spoken = Core.Language.Current.Name;
            // Revit calls this outside any command, so it reads the model's state itself.
            var state = ProjectStore.ReadState(doc);
            ProjectLanguage.Use(state.Options.Language, ribbon: false);
            try
            {
                // The first real line drawn after Terrain Line: the seed has done its job (its style is in the tool).
                if (data.GetAddedElementIds().Any(id => doc.GetElement(id) is CurveElement c && !ProjectStore.Is(c, TerrainLines.SeedRole)))
                {
                    TerrainLines.RemoveSeeds(doc);
                }
                // Only where a terrain line changed.
                var views = Views(doc, data, styles);
                if (views.Count == 0)
                {
                    return;  // no terrain line among the lines changed: nothing of Jega's to do
                }
                if (TerrainLines.Update(doc, state, views) is { } problem)
                {
                    Problems.Set(doc, problem);
                }
            }
            finally
            {
                ProjectLanguage.Use(spoken, ribbon: false);
            }
        }
        catch (Exception e)
        {
            // Never break the user's edit over a label: the next change, or the Terrain Line button, tries again.
            // Kept for the next Terrain Line or Refresh to show, and written down, so it can be traced.
            Problems.Set(doc, Fill(Strings.TerrainLine_UpdateFailed, e.Message.TrimEnd().TrimEnd('.')));
            Core.Log.Escaped("Terrain Line updater", e);
        }
    }

    // A deleted line can't be asked its view, nor a restyled one its style before: so also every view with a label
    // whose lines (ProjectStore.LinesOf) are gone or restyled; all views' labels when a line was deleted, else only
    // those in the changed lines' views. Empty when only other lines changed (an ordinary line in a section).
    private static HashSet<ElementId> Views(Document doc, UpdaterData data, Dictionary<ElementId, bool> styles)
    {
        bool Terrain(CurveElement c) => c.LineStyle is { } s && styles.ContainsKey(s.Id);
        var views = new HashSet<ElementId>();
        // Where a label may have lost its line: a line deleted can be anywhere (null: every view); one of another style
        // changed (perhaps it was a terrain line until this edit) only in its own view.
        HashSet<ElementId>? maybe = data.GetDeletedElementIds().Count > 0 ? null : [];
        foreach (var id in data.GetAddedElementIds())
        {
            if (doc.GetElement(id) is CurveElement { ViewSpecific: true } c && Terrain(c))
            {
                views.Add(c.OwnerViewId);
            }
        }
        foreach (var id in data.GetModifiedElementIds())
        {
            if (doc.GetElement(id) is CurveElement { ViewSpecific: true } c)
            {
                if (Terrain(c))
                {
                    views.Add(c.OwnerViewId);
                }
                else
                {
                    maybe?.Add(c.OwnerViewId);
                }
            }
        }
        if (maybe is null || maybe.Count > 0)
        {
            // A line no longer there, or no longer a terrain line; asked once for all the labels of its chain.
            var terrain = new Dictionary<string, bool>();
            bool Gone(string line)
            {
                if (!terrain.TryGetValue(line, out var still))
                {
                    terrain[line] = still = doc.GetElement(line) is CurveElement l && Terrain(l);
                }
                return !still;
            }
            var labels = maybe is null ? ProjectStore.LabelsWithLines(doc)
                : maybe.Where(v => !views.Contains(v)).SelectMany(v => ProjectStore.LabelsWithLines(doc, v));
            foreach (var label in labels)
            {
                if (!views.Contains(label.OwnerViewId) && ProjectStore.LinesOf(label).Any(Gone))
                {
                    views.Add(label.OwnerViewId);
                }
            }
        }
        return views;
    }

    public UpdaterId GetUpdaterId() => _id;

    public ChangePriority GetChangePriority() => ChangePriority.Annotations;

    public string GetUpdaterName() => Strings.TerrainLine_UpdaterName;

    public string GetAdditionalInformation() => Strings.TerrainLine_UpdaterInfo;
}
