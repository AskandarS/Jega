using Autodesk.Revit.DB;
using Jega.Revit.Resources;

namespace Jega.Revit;

// Applied first by every command, when a view of a project is activated (App), by the updater for the document it
// runs in, and by Settings' OK; so after an Undo or a Synchronize the next command speaks the project's again.
internal static class ProjectLanguage
{
    // A family has no language of its own, so in the family editor the last project's language stays.
    public static void Apply(Document doc, Core.ModelState state)
    {
        if (!doc.IsFamilyDocument)
        {
            Use(state.Options.Language);
        }
    }

    // Switches for a change that may not be saved (Settings' OK): call Keep once it is. Disposed without Keep (Revit
    // refused, or something threw), the language before comes back.
    public static Trial Try(string culture)
    {
        var before = Core.Language.Current.Name;
        Use(culture);
        return new Trial(before);
    }

    public sealed class Trial(string before) : IDisposable
    {
        private bool _kept;

        public void Keep() => _kept = true;

        public void Dispose()
        {
            if (!_kept)
            {
                Use(before);
            }
        }
    }

    // The ribbon is relabelled only when the language actually changed, and never with $ribbon false (the updater).
    public static void Use(string? culture, bool ribbon = true)
    {
        if (!Core.Language.Use(culture))
        {
            return;
        }
        Strings.Culture = Core.Language.Current;
        if (ribbon)
        {
            App.Relabel();
        }
    }
}
