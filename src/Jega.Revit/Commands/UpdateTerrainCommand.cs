using System.IO;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Microsoft.Win32;
using Jega.Core;
using Jega.Revit.Resources;
using static Jega.Revit.Ui;

namespace Jega.Revit;

// "Load Terrain CSV File": nothing is stored if Core's check of the file fails. The Toposolid is made by Generate
// Terrain, not here.
[Transaction(TransactionMode.Manual)]
public class UpdateTerrainCommand : JegaCommand
{
    protected override string Button => Strings.Ribbon_LoadTerrain;

    // The terrain line labels are placed by the frame.
    protected override bool UsesFrame => true;

    // The folder last picked from, per user, so the picker starts there next time.
    private static readonly string LastFolderFile =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Jega", "last-folder.txt");

    protected override Result Run(ExternalCommandData data, Document doc, ModelState state)
    {
        if (PickFile() is not { } path)
        {
            return Result.Cancelled;
        }

        TerrainGrid grid;
        try
        {
            grid = TerrainGrid.Parse(File.ReadAllText(path));
        }
        catch (Exception e) when (e is TerrainGridException or IOException or UnauthorizedAccessException)
        {
            // The file's own problem (TerrainGrid's message is for the user): it says what's wrong with it.
            JegaLog.Caught("Load Terrain", e);
            Receipt(new ReceiptText(Strings.LoadTerrain_Unusable) { Lines = [e.Message], Warning = true });
            return Result.Cancelled;
        }

        var problems = new List<string>();
        TerrainMarks.Prepare(doc, state, problems);
        void Load()
        {
            ProjectStore.WriteTerrain(doc, grid, Path.GetFileName(path));
            TerrainMarks.Draw(doc, state, problems);
        }
        if (!Transactions.InTransaction(doc, Strings.Undo_LoadTerrainFile, Load))
        {
            Receipt(Receipts.RevitStopped(Strings.Ribbon_LoadTerrain));
            return Result.Failed;
        }
        RememberFolder(path);

        // A Toposolid already made still shows the terrain before: Refresh makes it from this one (a step, as it must be
        // done). What can be done next as lines, as Load from Address says them.
        var hasToposolid = LotTerrainCommand.Exists(doc);
        var steps = hasToposolid ? new List<string> { Strings.Receipt_RefreshToposolidStep } : [];
        var loaded = Fill(Strings.LoadTerrain_Loaded, Path.GetFileName(path));
        Receipt(new ReceiptText(problems.Count > 0 ? problems[0] : loaded)
        {
            Lines = [.. problems.Skip(1), problems.Count > 0 ? loaded : null],
            Steps = steps,
            Next = Receipts.Next(doc, state, hasToposolid),
            Details = [.. Receipts.Terrain(doc, state, grid), Receipts.Levels(doc, state)],
            Warning = problems.Count > 0,
        });
        return Result.Succeeded;
    }

    private static string? PickFile()
    {
        var dialog = new OpenFileDialog
        {
            Title = Strings.LoadTerrain_PickFile,
            Filter = Strings.LoadTerrain_Filter,
            CheckFileExists = true,
        };
        try
        {
            if (File.Exists(LastFolderFile) && File.ReadAllText(LastFolderFile).Trim() is { } folder && Directory.Exists(folder))
            {
                dialog.InitialDirectory = folder;
            }
        }
        catch (IOException)
        {
            // Not logged: no remembered folder, the picker starts where Windows decides.
        }
        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    private static void RememberFolder(string path)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(LastFolderFile)!);
            File.WriteAllText(LastFolderFile, Path.GetDirectoryName(path));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Not logged: only a convenience, the next pick starts elsewhere.
        }
    }
}
