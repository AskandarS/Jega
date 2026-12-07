using System.Windows.Input;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Jega.Core;
using Jega.Revit.Resources;
using static Jega.Revit.Ui;

namespace Jega.Revit;

// Switches the masses on and off from the context Load from Address kept, so it needs no network. It fetches only on
// Shift+click or when none was kept: on a large lot or a coarser grid the load's height model doesn't reach far enough.
[Transaction(TransactionMode.Manual)]
public class ContextCommand : JegaCommand
{
    protected override string Button => Strings.Ribbon_Context;

    // The masses are placed by the frame.
    protected override bool UsesFrame => true;

    protected override Result Run(ExternalCommandData data, Document doc, ModelState state)
    {
        var step = ContextToggle.Of(ContextMasses.Shown(doc), Keyboard.Modifiers.HasFlag(ModifierKeys.Shift));
        if (step == ContextStep.Off)
        {
            return Off(doc);
        }

        var (buildings, unreadable) = step == ContextStep.Fetch ? default : ContextMasses.Stored(doc, state);
        // A context that can't be read is reported, not fetched over without a word: only Shift+click fetches it again.
        if (unreadable is not null)
        {
            Receipt(new ReceiptText(Strings.Context_StoredUnreadable)
            {
                Steps = [Strings.Context_StoredUnreadableStep],
                Details = [unreadable],
                Warning = true,
            });
            return Result.Failed;
        }
        string? json = null;
        var fetched = buildings is null;
        if (buildings is null)
        {
            var fetch = Fetch(data, doc, state);
            if (fetch.Buildings is null)
            {
                return fetch.Stopped;
            }
            (buildings, json, state) = (fetch.Buildings, fetch.Json, fetch.State);
        }

        // Stopped by the user: nothing to say. Failed: as Refresh and Generate say it, since clicking again won't help.
        if (ContextMasses.Compute(buildings, state.Options.ContextIncludesLot, out var end) is not { } triangles)
        {
            if (end != WorkEnd.Failed)
            {
                return Result.Cancelled;
            }
            Receipt(new ReceiptText(Strings.Context_ComputeFailed) { Lines = [FetchAdvice.Jega], Warning = true });
            return Result.Failed;
        }

        // On: stored (if fetched) and built in one step, so Undo takes both back.
        var (dvr90, fromSurvey) = Dvr90.AtRevitZero(doc, state);
        int made = 0, refused = 0;
        void Build()
        {
            if (json is not null)
            {
                ProjectStore.WriteContext(doc, json);
            }
            (made, refused) = ContextMasses.Build(doc, triangles, Placement.Get(doc, state), dvr90);
        }
        if (!Transactions.InTransaction(doc, Strings.Undo_ContextOn, Build))
        {
            Receipt(Receipts.RevitStopped(Strings.Ribbon_Context));
            return Result.Failed;
        }
        if (ContextToggle.Says(fetched, refused))
        {
            Receipt(Made(doc, state, buildings, fetched, (made, refused), (dvr90, fromSurvey)));
        }
        return Result.Succeeded;
    }

    private static ReceiptText Made(Document doc, ModelState state, IReadOnlyList<ContextBuilding> buildings, bool fetched,
        (int Made, int Refused) built, (double Mm, bool FromSurvey) dvr90)
    {
        var own = buildings.Count(b => b.Own);
        var ownLine = ContextToggle.Own(own, state.Options.ContextIncludesLot) switch
        {
            OwnBuildings.Included => Fill(Strings.Context_LotIncluded, own),
            OwnBuildings.LeftOut => Fill(Strings.Context_LotLeftOut, own),
            _ => null,
        };
        return new ReceiptText(Fill(Strings.Context_Made, built.Made))
        {
            Lines =
            [
                built.Refused > 0 ? Fill(Strings.Context_Skipped, built.Refused) : null,
                Strings.Context_Toggle,
            ],
            Details = [Strings.Context_Heights, ownLine, Dvr90.Describe(doc, state, dvr90.Mm, dvr90.FromSurvey)],
            Footer = fetched ? Receipts.Credit : null,
        };
    }

    private static Result Off(Document doc)
    {
        if (!Transactions.InTransaction(doc, Strings.Undo_ContextOff, () => ContextMasses.Remove(doc)))
        {
            Receipt(Receipts.RevitStopped(Strings.Ribbon_Context));
            return Result.Failed;
        }
        return Result.Succeeded;
    }

    // Buildings null: nothing fetched, and Run returns Stopped (already said in a receipt or by the window); with
    // buildings, Stopped is never read. State: after the key was asked.
    private sealed record Fetched(IReadOnlyList<ContextBuilding>? Buildings, string? Json, ModelState State, Result Stopped);

    private static Fetched Fetch(ExternalCommandData data, Document doc, ModelState state)
    {
        if (state.Site is not { AddressE: { } x, AddressN: { } y, Lot.Count: >= 3 } site)
        {
            Receipt(new ReceiptText(Strings.Context_LoadFirst) { Warning = true });
            return new Fetched(null, null, state, Result.Cancelled);
        }
        if (Keys.FetcherOrAsk(data, doc, state) is not var (fetcher, now))
        {
            return new Fetched(null, null, state, Result.Cancelled);
        }
        var json = WorkWindow.Run(Strings.Context_WindowTitle, Strings.Context_Fetching,
            (_, ct) => fetcher.FetchContext(x, y, site.Lot, null, ct, ProjectOrigin.Of(x, y)), out var fetchEnd);
        // A failed fetch has no receipt: the window said why and that nothing changed.
        if (json is null)
        {
            return new Fetched(null, null, now, fetchEnd == WorkEnd.Failed ? Result.Failed : Result.Cancelled);
        }
        try
        {
            return new Fetched(Context.Parse(json), json, now, Result.Succeeded);
        }
        catch (ContextException e)
        {
            // The answer itself is wrong, so fetching again won't help.
            JegaLog.Caught(nameof(ContextCommand), e);
            Receipt(new ReceiptText(Strings.Context_AnswerUnreadable)
            {
                Steps = [FetchAdvice.Changed],
                Details = [e.Message],
                Warning = true,
            });
            return new Fetched(null, null, now, Result.Failed);
        }
    }
}
