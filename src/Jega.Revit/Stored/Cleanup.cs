using Autodesk.Revit.DB;
using Jega.Core;
using Jega.Revit.Resources;
using static Jega.Revit.Ui;

namespace Jega.Revit;

// Settings' "Jega in the model": what Jega keeps and draws (found by the roles it marks them with, copies left out),
// and clearing the parts chosen in one transaction, so Undo brings them back.
internal static class Cleanup
{
    // $Present false greys it out: nothing to clear.
    public sealed record Line(string Part, string Name, string Size, string Content, string Loses, bool Present);

    // $Sum: the data's size alone, for the list's last line; $Total: with the file's, for its tooltip.
    public sealed record Overview(string Heading, IReadOnlyList<Line> Data, IReadOnlyList<Line> Elements, string Sum, string Total);

    public static Overview Look(Document doc, ModelState state)
    {
        var measured = StoredParts.Measure(ProjectStore.ReadStored(doc));
        var data = StoredParts.Data.Select(part => measured.FirstOrDefault(m => m.Part == part) is { } m
            ? new Line(part, Name(part), Shown.Bytes(m.Bytes),
                m.Problem is { } why ? Fill(Strings.Model_Unreadable, why) : DataContent(m), Text(part, "_Loses"), true)
            : new Line(part, Name(part), "", Strings.Model_NotKept, Text(part, "_Loses"), false)).ToList();
        var found = Found(doc);
        var elements = StoredParts.Elements.Select(part => new Line(part, Name(part), "",
            found[part].Count == 0 ? Strings.Model_NotKept : ElementContent(part, found[part]), Text(part, "_Loses"), found[part].Count > 0)).ToList();

        var site = state.Site;
        var heading = site is null ? Strings.Model_NoAddress
            : StoredParts.Fetched(measured) is { } fetched ? Fill(Strings.Model_Address, site.Address, fetched.ToLocalTime())
            : Fill(Strings.Model_AddressNoDate, site.Address);
        var total = Shown.Bytes(measured.Sum(m => m.Bytes));
        return new Overview(heading, data, elements, Fill(Strings.Model_Sum, total),
            FileSize(doc) is { } file ? Fill(Strings.Model_Total, total, Shown.Bytes(file)) : Fill(Strings.Model_TotalNoFile, total));
    }

    // In a shared model what another has borrowed, or what changed in central since Reload Latest, is left and said:
    // deleting it would make Revit refuse the whole transaction. Cleared: a transaction committed.
    public static (string Receipt, bool Cleared) Clear(Document doc, ModelState state, IReadOnlyCollection<string> parts)
    {
        var cleared = new List<string>();
        var said = new List<string>();
        try
        {
            if (!Transactions.InTransaction(doc, Strings.Undo_Cleanup, () =>
                {
                    var found = Found(doc);
                    foreach (var part in parts)
                    {
                        var ids = StoredParts.Data.Contains(part) ? [.. ProjectStore.Storages(doc, part)] : Ids(doc, part, found[part], said);
                        if (ids.Count == 0)
                        {
                            continue;
                        }
                        if (ids.Select(id => TerrainLines.Held(doc, id)).FirstOrDefault(h => h is not null) is { } holder)
                        {
                            said.Add(holder.Length > 0 ? Fill(Strings.Model_Borrowed, Name(part), holder) : Fill(Strings.Model_NotCurrent, Name(part)));
                            continue;
                        }
                        doc.Delete(ids);
                        cleared.Add(Name(part));
                    }
                    // The labels read the terrain: without one they go (TerrainLines.Update removes them).
                    if (cleared.Contains(Name(StoredBytes.TerrainName)) && TerrainLines.Update(doc, state) is { } labels)
                    {
                        said.Add(labels);
                    }
                    return cleared.Count > 0;
                }))
            {
                return (string.Join("\n", [Strings.Model_NothingCleared, .. said]), false);
            }
        }
        catch (Autodesk.Revit.Exceptions.ApplicationException e)
        {
            JegaLog.Caught("clear the model", e);
            return (Fill(Strings.Model_ClearFailed, e.Message), false);
        }
        return (string.Join("\n", [Fill(Strings.Model_Cleared, string.Join(", ", cleared)), .. said]), true);
    }

    // Jega's elements by kind, copies the user made left out (ProjectStore.Marked).
    private static Dictionary<string, List<Element>> Found(Document doc) => new()
    {
        [StoredParts.Siteplan] = ProjectStore.Marked(doc, SiteplanMark.Role, typeof(ImportInstance)),
        [StoredParts.Masses] = ProjectStore.Marked(doc, ContextMasses.Role, typeof(DirectShape)),
        [StoredParts.Ground] =
        [
            .. ProjectStore.Marked(doc, LotTerrainCommand.Role, typeof(Toposolid)),
            .. ProjectStore.Marked(doc, TerrainLevel.Role, typeof(Level)),
            .. ProjectStore.Marked(doc, LotEdgeCommand.Role, typeof(FilledRegion)),
        ],
    };

    // What clearing a kind deletes: the import's CAD type with it when no other import uses it (the drawing lives in
    // the type); the Toposolid only when nothing of the user's would go with it; the Terrain level only when nothing
    // but Jega's is on it and its plans hold nothing of the user's.
    private static List<ElementId> Ids(Document doc, string part, List<Element> elements, List<string> said)
    {
        var ids = elements.Select(e => e.Id).ToList();
        if (part == StoredParts.Siteplan)
        {
            var imports = new FilteredElementCollector(doc).OfClass(typeof(ImportInstance)).ToList();
            ids.AddRange(elements.Select(e => e.GetTypeId()).Distinct()
                .Where(type => type != ElementId.InvalidElementId && imports.All(i => i.GetTypeId() != type || ids.Contains(i.Id))));
        }
        // Before the level: a Toposolid left stands on it, so the level stays too.
        foreach (var topo in elements.OfType<Toposolid>())
        {
            if (Carries(doc, topo, ids))
            {
                ids.Remove(topo.Id);
                said.Add(Fill(Strings.Model_ToposolidKept, topo.Name));
            }
        }
        foreach (var level in elements.OfType<Level>())
        {
            // Revit won't delete the active view, and its refusal would stop every part chosen, not just the level.
            if (doc.ActiveView is ViewPlan active && active.GenLevel?.Id == level.Id)
            {
                ids.Remove(level.Id);
                said.Add(Fill(Strings.Model_LevelActive, level.Name));
            }
            else if (!Free(doc, level, ids))
            {
                ids.Remove(level.Id);
                said.Add(Fill(Strings.Model_LevelKept, level.Name));
            }
        }
        return ids;
    }

    // Revit deletes what is hosted on a Toposolid (plants, site components) and its subdivisions with it. Its own
    // sketch and sketch lines go with it too, and are no one's.
    private static bool Carries(Document doc, Toposolid topo, List<ElementId> going) =>
        topo.GetDependentElements(null).Where(id => id != topo.Id && !going.Contains(id)).Select(doc.GetElement)
            .Any(e => e is not null and not Sketch and not SketchPlane and not CurveElement and not ElementType && e.Category is not null && !Marked(e));

    // Nothing on the level but what goes with it, and its plans on no sheet and holding nothing but Jega's.
    private static bool Free(Document doc, Level level, List<ElementId> going)
    {
        var on = new FilteredElementCollector(doc).WherePasses(new ElementLevelFilter(level.Id)).WhereElementIsNotElementType()
            .Where(e => e is not View && !going.Contains(e.Id));
        if (on.Any())
        {
            return false;
        }
        var plans = new FilteredElementCollector(doc).OfClass(typeof(ViewPlan)).Cast<ViewPlan>().Where(v => v.GenLevel?.Id == level.Id);
        return plans.All(v => v.GetPlacementOnSheetStatus() == ViewPlacementOnSheetStatus.NotPlaced
            && !new FilteredElementCollector(doc).OwnedByView(v.Id).Any(e => !going.Contains(e.Id) && !Marked(e)));
    }

    // Any of Jega's marks (a terrain line label, the lot boundary): Jega makes or removes those; anything else in the
    // view is the user's.
    private static bool Marked(Element e) =>
        new[] { TerrainLines.LabelRole, LotEdgeCommand.Role }.Any(role => ProjectStore.Is(e, role));

    private static string DataContent(PartMeasure m) => m.Part switch
    {
        StoredBytes.ContextName when m.Content.Count > 1 && m.Content[1] == 0 => Fill(Strings.Model_context_ContentNoSurface, m.Content[0]),
        _ => Fill(Text(m.Part, "_Content"), [.. m.Content.Cast<object>()]),
    };

    // The Toposolid's points as Revit keeps them (its shape editor's vertices): fewer than Generate Terrain sent, as
    // Revit leaves out points its surface doesn't need.
    private static string ElementContent(string part, List<Element> elements) => part switch
    {
        StoredParts.Siteplan => Fill(Strings.Model_siteplan_Content, elements.Count, elements.Sum(e => e.Category?.SubCategories?.Size ?? 0)),
        StoredParts.Masses => Fill(Strings.Model_masses_Content, elements.Count,
            elements.Sum(e => e.get_Geometry(new Options())?.OfType<Mesh>().Sum(m => m.NumTriangles) ?? 0)),
        _ => Fill(Strings.Model_ground_Content, elements.OfType<Toposolid>().Count(),
            elements.OfType<Toposolid>().Sum(t => t.GetSlabShapeEditor()?.SlabShapeVertices.Size ?? 0), elements.OfType<Level>().Count(),
            elements.OfType<FilledRegion>().Count()),
    };

    private static string Name(string part) => Text(part, "");

    private static string Text(string part, string suffix) => Ui.Text($"Model_{part}{suffix}", part);

    // The .rvt as it was last saved; null when it isn't a file here (not saved yet, a cloud model).
    private static long? FileSize(Document doc)
    {
        try
        {
            return doc.PathName.Length > 0 && System.IO.File.Exists(doc.PathName) ? new System.IO.FileInfo(doc.PathName).Length : null;
        }
        catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            // Not logged: the file's size is only shown, and then isn't.
            return null;
        }
    }
}
