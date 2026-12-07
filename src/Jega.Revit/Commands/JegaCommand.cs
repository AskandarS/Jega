using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Jega.Revit.Resources;

namespace Jega.Revit;

// The project's language first (ARCHITECTURE invariant 19). A failure the command didn't foresee goes to the log and a
// plain message, never out into Revit's own dialog; either way Cancelled, so a transaction left open is rolled back
// as it is disposed.
public abstract class JegaCommand : IExternalCommand
{
    public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
    {
        // One log op for the whole run, the failure line too: the command's dialogs and their tasks run in the same flow,
        // so their lines carry its id.
        using var op = Core.Log.Op(GetType().Name);
        // Put back afterwards: a command opened from inside another (Settings from Keys.FetcherOrAsk) must leave the
        // outer one its title.
        var title = Ui.Title;
        // A Work Direction whose rotation was cancelled may still be waiting; stopped, so its Refresh can't run unasked later.
        WorkDirectionCommand.Disarm(data.Application);
        try
        {
            var doc = data.Application.ActiveUIDocument.Document;
            var state = ProjectStore.ReadState(doc);
            ProjectLanguage.Apply(doc, state);
            Ui.Title = Ui.OneLine(Button);
            // A read-only file (opened read-only): the command writes in memory, but a save would fail (Revit's own
            // freeze, the same for any edit). Said once per model, not blocked, before the first writing command.
            if (Writes && doc.IsReadOnlyFile && _warnedReadOnly.Add(doc, true))
            {
                Ui.Receipt(new ReceiptText(Strings.ReadOnly_Warning) { Warning = true });
            }
            // The anchor or the site plan moved or turned since the last Refresh (a moved Project Base Point, a new work
            // direction, a hand move): Refreshed first, so the command places by where the site belongs now, not the
            // frame before. Stopped by Revit: said, and Cancelled as below, not into Revit's own dialog.
            if (UsesFrame && SiteTarget.Stale(doc, state))
            {
                (var refreshed, state) = RefreshFirst(doc, state);
                if (!refreshed && !SiteTarget.RunsOnFrame(doc, state))
                {
                    return Result.Cancelled;
                }
            }
            return Run(data, doc, state);
        }
        catch (Autodesk.Revit.Exceptions.OperationCanceledException)
        {
            // Not logged: the user's Esc in a Revit pick.
            return Result.Cancelled;
        }
        catch (Exception e)
        {
            Core.Log.Escaped(GetType().Name, e);
            Ui.Failed(e);
            return Result.Cancelled;
        }
        finally
        {
            Ui.Title = title;
        }
    }

    // In the project's language: the title of its dialogs (Ui.Title).
    protected abstract string Button { get; }

    // All but Export, which only reads the model and writes its own files.
    protected virtual bool Writes => true;

    // A site moved or turned since the last Refresh is Refreshed first. Not Refresh, Load from Address or the north
    // buttons, which lay the site themselves.
    protected virtual bool UsesFrame => false;

    // Runs Refresh with its own Undo; its receipt only when it has a problem or put back a site plan moved by hand. False
    // when Revit stopped it or the user cancelled, so the command doesn't place by the old frame; with no terrain to
    // refresh the command goes on and says itself what it needs. $State: the model's state after it.
    private static (bool Refreshed, Core.ModelState State) RefreshFirst(Document doc, Core.ModelState state)
    {
        var (result, receipt, putBack, after) = RefreshCommand.Run(doc, state);
        if (receipt is null)
        {
            return (false, after);
        }
        if (result == Result.Failed || (result == Result.Succeeded && (receipt.Warning || putBack)))
        {
            var options = after.Options;
            var first = options.SiteAnchor == Core.ProjectOptions.AnchorShared ? Strings.Refresh_FirstShared : Fill(Strings.Refresh_First, AnchorPoint.PointName(options));
            Ui.Receipt(receipt with { Lines = [first, .. receipt.Lines] });
        }
        return (result != Result.Failed, after);
    }

    // The read-only files warned about this session (the value is never read); a reopened model is warned again.
    private static readonly Core.WhileOpen<Document, bool> _warnedReadOnly = PerDocument.Map<bool>();

    // $state: the model's Jega data as the command starts (after a Refresh first); a command that writes it goes on
    // with what its writes return.
    protected abstract Result Run(ExternalCommandData data, Document doc, Core.ModelState state);
}
