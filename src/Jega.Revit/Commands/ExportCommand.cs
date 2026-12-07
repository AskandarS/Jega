using System.IO;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Jega.Core;
using Jega.Revit.Resources;
using static Jega.Revit.Ui;

namespace Jega.Revit;

// Export. The DXF is drawn again from what the model keeps with Settings' area and setback, so it is the plan as it is
// now, not as it was loaded; a terrain of one's own has no surroundings, so only the CSV.
[Transaction(TransactionMode.ReadOnly)]
public class ExportCommand : JegaCommand
{
    protected override string Button => Strings.Ribbon_Export;

    // Only reads the model; writes its two files. No read-only-file warning.
    protected override bool Writes => false;

    protected override Result Run(ExternalCommandData data, Document doc, ModelState state)
    {
        var (result, receipt) = Export(doc, state);
        if (receipt is not null)
        {
            Receipt(receipt);
        }
        return result;
    }

    // No receipt when cancelled: nothing to say.
    private static (Result Result, ReceiptText? Receipt) Export(Document doc, ModelState state)
    {
        var options = state.Options;
        // No terrain, or one that can't be read: nothing to export, and the receipt is StoredTerrain's advice.
        var terrain = ModelSite.Read(doc, state, SiteParts.Terrain, swallows: false);
        if (terrain.Grid is not { } grid)
        {
            return (Result.Cancelled, new ReceiptText(terrain.Missing[StoredBytes.TerrainName]) { Warning = true });
        }
        var site = state.Site;
        var dialog = new Microsoft.Win32.OpenFolderDialog
        {
            Title = Strings.Export_PickFolder,
            InitialDirectory = doc.PathName.Length > 0 ? Path.GetDirectoryName(doc.PathName) : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
        };
        if (dialog.ShowDialog() != true)
        {
            return (Result.Cancelled, null);
        }

        var name = doc.PathName.Length > 0 ? Path.GetFileNameWithoutExtension(doc.PathName) : Safe(site?.Address ?? doc.Title);
        var csvPath = Path.Combine(dialog.FolderName, $"{name}-terrain.csv");
        var dxfPath = Path.Combine(dialog.FolderName, $"{name}-siteplan.dxf");
        var drawable = ProjectStore.Has(doc, StoredBytes.SurroundingsName);
        // Files from an earlier Export are never replaced without asking. Keeping them or closing the dialog writes
        // nothing, and there is nothing to report.
        string[] files = drawable ? [dxfPath, csvPath] : [csvPath];
        var there = files.Where(File.Exists).Select(Path.GetFileName).ToList();
        if (there.Count > 0 && AskYesNo(Strings.Export_AskOverwrite, Fill(Strings.Export_AskOverwriteContent, string.Join(", ", there)),
                (Strings.Export_Overwrite, Strings.Export_OverwriteNote), (Strings.Export_KeepFiles, Strings.Export_KeepFilesNote)) != true)
        {
            return (Result.Cancelled, null);
        }
        var written = new List<string>();
        var notes = new List<string>();
        try
        {
            File.WriteAllText(csvPath, grid.ToCsv());
            written.Add(Path.GetFileName(csvPath));
            if (drawable)
            {
                var surroundings = SiteplanRedraw.ReadSite(doc, state);
                var margin = surroundings.Margin(options.SiteplanMarginM);
                if (margin < options.SiteplanMarginM)
                {
                    notes.Add(Fill(Strings.Export_MarginCut, margin));
                }
                // 0,0 at the project's origin as in the model, but always north up, whatever Settings turns the import:
                // the surveyor's and the authority's plans lie north up.
                File.WriteAllText(dxfPath, SiteplanDxf.Write(surroundings, new(surroundings.Terrain, surroundings.Window(margin),
                    SiteplanDxf.Look.Of(options, site?.Address ?? name, Core.Language.Current, state.Origin))).Dxf);
                written.Insert(0, Path.GetFileName(dxfPath));
            }
            else
            {
                notes.Add(Strings.Export_OnlyTerrain);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or FormatException)
        {
            JegaLog.Caught("Export", e);
            return (Result.Failed, new ReceiptText(Strings.Export_Stopped)
            {
                Lines = [written.Count > 0 ? Fill(Strings.Export_Written, string.Join(", ", written)) : null, Strings.Export_StoppedNext],
                Details = [e.Message],
                Warning = true,
            });
        }
        return (Result.Succeeded, new ReceiptText(Fill(Strings.Export_Done, dialog.FolderName))
        {
            Lines = [.. written, .. notes],
            Footer = Receipts.Credit,
        });
    }

    // An address as a file name: what Windows refuses replaced, e.g. "Skolegade 1, 7100 Vejle".
    private static string Safe(string text) =>
        string.Concat(text.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '-' : c)).Trim();
}
