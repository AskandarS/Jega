using Autodesk.Revit.DB;
using Jega.Core;

namespace Jega.Revit;

// Jega's "Terrain" level, which the Toposolid is made on and moves with.
internal static class TerrainLevel
{
    internal const string Role = "TerrainLevel";

    // Inside a transaction, at Z (feet): the one made before, moved, so views and the Toposolid stay on it; else a new
    // one, "Terrain" if that name is free, else "Jega Terrain".
    public static Level At(Document doc, double z)
    {
        // Dressed once, when made; after that it's the user's: a plan deleted or heads hidden stay so.
        var dress = false;
        if (ProjectStore.Marked(doc, Role, typeof(Level)).FirstOrDefault() is not Level level)
        {
            level = Level.Create(doc, z);
            var names = new FilteredElementCollector(doc).OfClass(typeof(Level)).Select(l => l.Name).ToHashSet();
            level.Name = names.Contains(Config.Current.Revit.TerrainLevel) ? Config.Current.Revit.TerrainLevelTaken : Config.Current.Revit.TerrainLevel;
            ProjectStore.Mark(level, Role, own: true);
            dress = true;
        }
        // Elevation is measured from the project's elevation base, which may not be Revit's 0: corrected by the
        // difference to ProjectElevation, which always is.
        level.Elevation += z - level.ProjectElevation;
        if (dress)
        {
            Dress(doc, level);
        }
        return level;
    }

    // A level from Level.Create has the default type, no plan and no heads in the views already there: it gets the type
    // most levels have, a plan (a "Site Plan" type if there is one) and heads as the other levels'. Revit refusing a
    // part leaves that part as it was.
    private static void Dress(Document doc, Level level)
    {
        var others = new FilteredElementCollector(doc).OfClass(typeof(Level)).Cast<Level>().Where(l => l.Id != level.Id).ToList();
        if (others.GroupBy(l => l.GetTypeId()).MaxBy(g => g.Count())?.Key is { } typeId && typeId != level.GetTypeId())
        {
            level.ChangeTypeId(typeId);
        }
        if (!HasPlan(doc, level))
        {
            var types = new FilteredElementCollector(doc).OfClass(typeof(ViewFamilyType)).Cast<ViewFamilyType>().ToList();
            // Site plans are floor plans to the API: the type called "Site Plan" if the template has one.
            var plans = types.Where(t => t.ViewFamily == ViewFamily.FloorPlan).ToList();
            if ((plans.FirstOrDefault(t => t.Name.Contains(Config.Current.Revit.TerrainPlanType, StringComparison.OrdinalIgnoreCase)) ?? plans.FirstOrDefault()) is { } type)
            {
                try
                {
                    var plan = ViewPlan.Create(doc, type.Id, level.Id);
                    plan.Name = level.Name;
                }
                catch (Autodesk.Revit.Exceptions.ArgumentException)
                {
                    // Not logged: the name taken by another plan, Revit's own name kept.
                }
            }
        }
        doc.Regenerate();
        foreach (var view in SectionsAndElevations(doc))
        {
            try
            {
                if (!level.CanBeVisibleInView(view))
                {
                    continue;
                }
                var like = others.FirstOrDefault(o => o.CanBeVisibleInView(view));
                foreach (var end in new[] { DatumEnds.End0, DatumEnds.End1 })
                {
                    if (like?.IsBubbleVisibleInView(end, view) ?? true)
                    {
                        level.ShowBubbleInView(end, view);
                    }
                    else
                    {
                        level.HideBubbleInView(end, view);
                    }
                }
            }
            catch (Exception e) when (e is Autodesk.Revit.Exceptions.ArgumentException or Autodesk.Revit.Exceptions.InvalidOperationException)
            {
                // Not logged: this view's heads left as Revit has them.
            }
        }
    }

    private static bool HasPlan(Document doc, Level level) =>
        new FilteredElementCollector(doc).OfClass(typeof(ViewPlan)).Cast<ViewPlan>().Any(v => !v.IsTemplate && v.GenLevel?.Id == level.Id);

    private static IEnumerable<View> SectionsAndElevations(Document doc) =>
        new FilteredElementCollector(doc).OfClass(typeof(View)).Cast<View>()
            .Where(v => !v.IsTemplate && v.ViewType is ViewType.Section or ViewType.Elevation);
}
