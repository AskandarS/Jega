using System.Windows.Interop;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Jega.Core;
using Jega.Revit.Resources;
using static Jega.Revit.Ui;

namespace Jega.Revit;

// Reads only the facts Load from Address kept in the model: no key, no call. Fetch Again shows fresh facts in the
// window only: it is not a dialog, and off Revit's thread nothing can be written to the model.
[Transaction(TransactionMode.ReadOnly)]
public class SiteFactsCommand : JegaCommand
{
    protected override string Button => Strings.Ribbon_SiteFacts;

    // Only reads the model. No read-only-file warning.
    protected override bool Writes => false;

    protected override Result Run(ExternalCommandData data, Document doc, ModelState state)
    {
        if (state.Site is not { AddressE: { } x, AddressN: { } y } site || !ProjectStore.Has(doc, StoredBytes.FactsName))
        {
            Receipt(new ReceiptText(Strings.SiteFacts_LoadFirst) { Warning = true });
            return Result.Cancelled;
        }
        // Read here, on Revit's thread. Without the surroundings or the terrain the sheet leaves those sections out.
        var kept = ModelSite.Read(doc, state, SiteParts.Facts | SiteParts.Layers | SiteParts.Terrain, swallows: true);
        if (kept.Facts is not { } fetched)
        {
            Receipt(new ReceiptText(Strings.SiteFacts_Unreadable) { Warning = true });
            return Result.Cancelled;
        }
        var address = new SiteAddress(site.Address, x, y, OwnSiteData.MunicipalityCode(kept));
        // The project's language now: Fetch Again builds its sheet later, on a worker thread, when another project's
        // command may have set another.
        var language = Language.Current;
        SiteSheet Sheet(FetchedFacts facts) => SiteSheetBuilder.Build(SiteFactsFetch.Facts(facts, address, kept), BbrCodes.Text, language);

        // Without a key on this PC there is no Fetch Again button.
        Func<IProgress<string>, CancellationToken, Task<(SiteSheet Sheet, DateTime FetchedUtc)>>? again = null;
        if (Keys.Fetcher(out _) is { } fetcher)
        {
            again = async (_, ct) =>
            {
                var facts = await fetcher.FetchFacts(address, note => Core.Log.Info(note), ct);
                return (Sheet(facts), facts.FetchedUtc);
            };
        }
        var window = new SiteFactsWindow(site.Address, Sheet(fetched), fetched.FetchedUtc, language, again);
        new WindowInteropHelper(window) { Owner = data.Application.MainWindowHandle };
        // Not a dialog: the sheet stays open beside Revit while one works on; it holds nothing of the model.
        window.Show();
        return Result.Succeeded;
    }
}
