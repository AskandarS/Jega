using Autodesk.Revit.DB;

namespace Jega.Revit;

// The workset and phases an element Jega makes again takes over from the one it replaces, so the user's sorting
// survives Generate Terrain, Refresh and Load from Address. Read before the old one is deleted.
internal sealed record Inherited(int? Workset, ElementId? Created, ElementId? Demolished)
{
    // What stands already (the terrain, the neighbouring buildings) is created in the model's first phase, always, not
    // the view's; the workset and the demolished phase from $old, if any.
    public static Inherited Standing(Document doc, Element? old = null) =>
        (From(old) ?? new(null, null, null)) with { Created = doc.Phases.Size > 0 ? doc.Phases.get_Item(0).Id : null };

    public static Inherited? From(Element? old) => old is null ? null : new(
        old.Document.IsWorkshared ? old.get_Parameter(BuiltInParameter.ELEM_PARTITION_PARAM)?.AsInteger() : null,
        old.get_Parameter(BuiltInParameter.PHASE_CREATED)?.AsElementId(),
        old.get_Parameter(BuiltInParameter.PHASE_DEMOLISHED)?.AsElementId());

    // Inside a transaction, where Revit lets it be set (an element owned by a view keeps the view's workset). Created
    // before demolished, as Revit wants them in that order.
    public void To(Element made)
    {
        if (Workset is { } workset)
        {
            Set(made, BuiltInParameter.ELEM_PARTITION_PARAM, p => p.Set(workset));
        }
        if (Created is { } created && created != ElementId.InvalidElementId)
        {
            Set(made, BuiltInParameter.PHASE_CREATED, p => p.Set(created));
        }
        if (Demolished is { } demolished && demolished != ElementId.InvalidElementId)
        {
            Set(made, BuiltInParameter.PHASE_DEMOLISHED, p => p.Set(demolished));
        }
    }

    private static void Set(Element e, BuiltInParameter which, Func<Parameter, bool> set)
    {
        if (e.get_Parameter(which) is { IsReadOnly: false } p)
        {
            try
            {
                set(p);
            }
            catch (Autodesk.Revit.Exceptions.ApplicationException)
            {
                // Not logged: Revit refuses it (a workset gone, a phase order it won't take), left where Revit put it.
            }
        }
    }
}
