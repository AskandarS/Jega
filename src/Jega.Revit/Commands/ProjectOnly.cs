using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

namespace Jega.Revit;

// Greyed out with no document and in the family editor: no site, Toposolid or level there. For the buttons that
// only read (Export, SiteFacts); the writing ones use WritableProject, the plan-view ones PlanViewOnly.
public class ProjectOnly : IExternalCommandAvailability
{
    public bool IsCommandAvailable(UIApplication app, CategorySet selected) =>
        app.ActiveUIDocument?.Document is { IsFamilyDocument: false };
}

// Not greyed out by Document.IsReadOnly: in Revit 2025 it greys the buttons out in an ordinary project too. A model
// that really can't be written is caught by JegaCommand.
public class WritableProject : IExternalCommandAvailability
{
    public bool IsCommandAvailable(UIApplication app, CategorySet selected) =>
        app.ActiveUIDocument?.Document is { IsFamilyDocument: false };
}

// Plan views are the only ones with an Orientation (Project North / True North).
public class PlanViewOnly : IExternalCommandAvailability
{
    public bool IsCommandAvailable(UIApplication app, CategorySet selected) =>
        app.ActiveUIDocument?.Document is { IsFamilyDocument: false } && app.ActiveUIDocument.ActiveView is ViewPlan;
}

// For About: without an availability class Revit greys every button out when no document is open.
public class Always : IExternalCommandAvailability
{
    public bool IsCommandAvailable(UIApplication app, CategorySet selected) => true;
}
