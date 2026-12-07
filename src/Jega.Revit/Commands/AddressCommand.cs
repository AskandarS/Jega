using System.IO;
using System.Windows.Interop;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Jega.Core;
using Jega.Revit.Resources;
using static Jega.Revit.Ui;

namespace Jega.Revit;

// Load from Address. Nothing beside the project: the site is kept in the model and Export writes the files. ±0.00 is
// never set here: it is the floor, the user's to enter. One Undo.
[Transaction(TransactionMode.Manual)]
public class AddressCommand : JegaCommand
{
    protected override string Button => Strings.Ribbon_LoadFromAddress;

    protected override Result Run(ExternalCommandData data, Document doc, ModelState state)
    {
        if (doc.ActiveView is not ViewPlan view || view.GenLevel is null)
        {
            Receipt(new ReceiptText(Strings.Address_OpenPlan) { Warning = true });
            return Result.Cancelled;
        }
        if (Keys.FetcherOrAsk(data, doc, state) is not var (fetcher, now))
        {
            return Result.Cancelled;
        }
        state = now;
        // Settings another Jega saved are written over only when the user says so; left alone, the next Refresh would
        // place the site by them, not by the anchor this load used.
        var options = state.Options;
        if (state.OptionsUnreadable && !OverwriteUnreadable())
        {
            return Result.Cancelled;
        }
        var hasSite = state.Frame is not null;
        var georeference = AddressLoad.GeoreferenceTicked(options.SiteAnchor, hasSite, SharedCoordinates.HasCoordinates(doc));
        // The search and the fetch happen in the window, off Revit's thread; Revit's part starts when it has closed.
        var window = new AddressWindow(fetcher, options, georeference, hasSite);
        new WindowInteropHelper(window) { Owner = data.Application.MainWindowHandle };
        if (window.ShowDialog() != true || window.Result is not { } fetched)
        {
            return Result.Cancelled;
        }
        var (address, x, y, site, grid, facts) = fetched;
        var (anchor, manualOn) = AddressLoad.Anchor(options.SiteAnchor, hasSite, window.Georeference);
        options = options with { SiteAnchor = anchor };

        var old = state.Site;
        if (CoordinateChoice.Ask(doc, state, options, old, address, x, y) is not { } choice)
        {
            return Result.Cancelled;
        }
        var (newAddress, restart, lines, info) = (choice.NewAddress, choice.Restart, choice.Lines, choice.Info);
        if (manualOn)
        {
            info.Add(Strings.Placement_ManualOn);
        }
        options = choice.Options;
        var problems = new List<string>();
        // The active view is the fallback, so a view comes back.
        var (importView, levelNote) = SiteplanRedraw.OnLevel(doc, options, view);

        // Nothing beside the project (it needn't be saved): the DXF only for Revit's import, from a file of its own in
        // the temp folder, deleted once imported (kept if the import fails, to import by hand). The terrain, the lot and
        // the surroundings are kept in the model; Export writes the DXF and CSV from there.
        var (tempDir, dxfPath) = SiteplanImport.TempFile();
        if (!WriteTempDxf(tempDir, dxfPath, site.Dxf))
        {
            return Result.Cancelled;
        }

        TerrainMarks.Prepare(doc, state, problems);
        string? importFailed = null;
        StoreResult? stored;
        using (var group = new TransactionGroup(doc, Strings.Undo_LoadFromAddress))
        {
            group.Start();
            // Leaving the group without Assimilate (a step failed and said so) undoes the whole load.
            stored = StoreSite(doc, state, address, site, facts, choice, old, problems);
            if (stored is null)
            {
                return Result.Failed;
            }
            var import = ImportSiteplan(doc, stored.State, importView ?? view, options, tempDir, dxfPath, stored.Target, site, grid, address, lines,
                out importFailed);
            if (import is not null && levelNote is not null)
            {
                info.Add(levelNote);
            }
            if (StoreTerrain(doc, stored.State, address, site, grid, stored.Target, import, restart, problems) is not { } laid)
            {
                return Result.Failed;
            }
            state = laid;
            group.Assimilate();
        }
        Receipt(LoadedReceipt(doc, state, address, site, grid, options, old, newAddress, dxfPath, importFailed, stored.ContextCleared,
            stored.Georeferenced, problems, lines, info, fetcher.AddressFallbackNote));
        return Result.Succeeded;
    }

    // The receipt of a load that went (the import may have failed: $importFailed says why, $dxfPath is left to import by
    // hand). $problems first, the first of them as the headline; $info shown, $lines in the details.
    private static ReceiptText LoadedReceipt(Document doc, ModelState state, string address, LoadedSite site, TerrainGrid grid, ProjectOptions options,
        SiteData? old, bool newAddress, string dxfPath, string? importFailed, bool contextCleared, bool georeferenced,
        List<string> problems, List<string> lines, List<string> info, string? fallbackNote)
    {
        // Numbered steps only for what must be done (the import by hand, a Toposolid of the old terrain); what can be
        // done next is said as lines.
        var steps = new List<string>();
        if (importFailed is not null)
        {
            problems.Insert(0, Fill(Strings.Address_NotImported, address));
            steps.Add(Fill(Strings.Address_ImportByHand, dxfPath));
        }
        var hasToposolid = LotTerrainCommand.Exists(doc);
        if (hasToposolid)
        {
            steps.Add(Strings.Receipt_RefreshToposolidStep);
        }
        // Relative levels and another address: ±0.00 is the old house's floor, kept as it was; said, as this one's may differ.
        var floorKept = newAddress ? Fill(Strings.Address_FloorKept, Shown.Level(Dvr90.AtRevitZero(doc, state).Mm), old!.Address) : null;
        List<string?> next = [WorkDirectionLine(doc, options, newAddress), .. Receipts.Next(doc, state, hasToposolid, floorKept)];
        var onCoordinates = OnCoordinatesLine(doc, state, options);
        var loaded = Fill(georeferenced ? Strings.Address_LoadedGeoreferenced : Strings.Address_Loaded, address);
        var missing = site.Context.MissingLayers().Select(m => Receipts.Missing(MissingLine(doc, m.Layer, contextCleared), m.Why));
        return new ReceiptText(problems.Count > 0 ? problems[0] : loaded)
        {
            Lines = [.. problems.Skip(1), problems.Count > 0 && importFailed is null ? loaded : null, onCoordinates, .. info,
                ContextLine(site, contextCleared), .. missing, fallbackNote, SkippedLine(site)],
            Steps = steps,
            Next = next,
            Details = [.. Receipts.Terrain(doc, state, grid), Receipts.Levels(doc, state), .. lines,
                importFailed is null ? null : Fill(Strings.Address_RevitImport, importFailed)],
            Warning = problems.Count > 0,
            Footer = Receipts.Credit,
        };
    }

    // A new address in a project turned with Work Direction keeps the old house's turn (the project's angle to true
    // north stays, whether its origin moved or not): said, with the way to change it, instead of the plain line.
    private static string? WorkDirectionLine(Document doc, ProjectOptions options, bool newAddress)
    {
        if (newAddress && SiteMove.KeptTurn(Placement.FromProject(doc).Frame.AngleToTrueNorth) is { } keptTurn)
        {
            return Fill(Strings.Address_WorkDirectionKept, keptTurn);
        }
        return options.ImportSiteplan ? Strings.Address_WorkDirectionLine : null;
    }

    // Real coordinates: where the site is in them, the origin on the Project Base Point; or how far from it, when the
    // project had its coordinates before (another address, a surveyor's).
    private static string? OnCoordinatesLine(Document doc, ModelState state, ProjectOptions options)
    {
        if (options.SiteAnchor != ProjectOptions.AnchorShared || SharedCoordinates.Place(doc, state) is null)
        {
            return null;
        }
        var basePoint = SharedCoordinates.BaseCoordinates(doc);
        if (state.Origin is not { } origin)
        {
            return null;
        }
        return SharedCoordinates.OnOwn(doc, state)
            ? Fill(Strings.Address_OnCoordinates, basePoint.X, basePoint.Y)
            : Fill(Strings.Address_OnCoordinatesApart, origin.X, origin.Y, RealCoordinates.Apart(origin, basePoint));
    }

    private static string? ContextLine(LoadedSite site, bool contextCleared)
    {
        if (!contextCleared)
        {
            return null;
        }
        return site.ContextJson is null ? Strings.Address_ContextCleared : Strings.Address_ContextReplaced;
    }

    // Without the surface: no roofs; the neighbours too, unless those of a load before still stand (same address).
    private static string MissingLine(Document doc, MissingLayer layer, bool contextCleared) =>
        layer == MissingLayer.Surface && !contextCleared && ProjectStore.Has(doc, StoredBytes.ContextName)
            ? Strings.Address_NoSurfaceRoofs
            : Receipts.MissingLine(layer);

    // A layer whose drawing failed: named as Settings > Layers names it.
    private static string? SkippedLine(LoadedSite site)
    {
        if (site.SkippedLayers is not { Count: > 0 } skippedLayers)
        {
            return null;
        }
        return Fill(Strings.Address_LayersSkipped, string.Join(", ", skippedLayers.Select(l => Text("Layer_" + l, l))));
    }

    // The project's settings can't be read: true = write over them with the defaults and the window's choice.
    private static bool OverwriteUnreadable() => new TaskDialog(Ui.Title)
    {
        MainContent = Strings.Address_OptionsUnreadable,
        CommonButtons = TaskDialogCommonButtons.Yes | TaskDialogCommonButtons.No,
        DefaultButton = TaskDialogResult.No,
    }.Show() == TaskDialogResult.Yes;

    // The DXF for Revit's import, in a folder of its own in the temp folder; false, and said, when it can't be written.
    private static bool WriteTempDxf(string tempDir, string dxfPath, string dxf)
    {
        try
        {
            Directory.CreateDirectory(tempDir);
            File.WriteAllText(dxfPath, dxf);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            JegaLog.Caught("Load from Address: temp DXF", e);
            Receipt(new ReceiptText(Strings.Address_TempFailed)
            {
                Lines = [Strings.Address_TempFailedNext],
                Details = [e.Message],
                Warning = true,
            });
            return false;
        }
    }

    // What the site's transaction wrote. ContextCleared: the old address's context removed. Georeferenced: the project
    // got its coordinates now, which the headline says. State: $state with what was written.
    private sealed record StoreResult(Placement Target, ModelState State, bool ContextCleared, bool Georeferenced);

    // 1. The site first: the "shared" anchor places by its address point. Null when Revit stopped it (said).
    // $choice's anchor is written if it changed (Manual georeference on).
    private static StoreResult? StoreSite(Document doc, ModelState state, string address, LoadedSite site, string? facts,
        CoordinateChoice.Choice choice, SiteData? old, List<string> problems)
    {
        var (options, newAddress, restart, lines, info) = (choice.Options, choice.NewAddress, choice.Restart, choice.Lines, choice.Info);
        // A damaged part is replaced without being used, so it would leave no trace: said in the log first.
        foreach (var part in StoredParts.Measure(ProjectStore.ReadStored(doc)).Where(p => p.Problem is not null))
        {
            Core.Log.Warn("stored part unreadable, to be replaced", ("part", part.Part), ("why", part.Problem));
        }
        using var t = new Transaction(doc, Strings.Undo_Site);
        t.Start();
        state = ProjectStore.WriteSite(doc, state, address, site.Context.X, site.Context.Y, site.LotMm, site.HouseGroundMm);
        WriteFacts(doc, facts, newAddress, problems, info);
        // Unreadable settings (another Jega's): the user said to write over them with the defaults and this anchor
        // (OverwriteUnreadable), which $options then are.
        if (AddressLoad.OptionsToWrite(state.Options, state.OptionsUnreadable, options) is { } toWrite)
        {
            state = ProjectStore.WriteOptions(doc, state, toWrite);
        }
        var contextCleared = WriteContext(doc, site, newAddress);
        var realCoordinates = options.SiteAnchor == ProjectOptions.AnchorShared;
        var steps = AddressLoad.Steps(restart, newAddress, realCoordinates);
        // The site's place now, as Refresh would lay it (on its anchor, the import put back).
        if (steps.FollowAnchor)
        {
            (var followed, var putBack, state) = Laying.FollowAnchor(doc, state, problems);
            if (followed is not null)
            {
                lines.Add(followed);
            }
            if (putBack is not null)
            {
                info.Add(putBack);
            }
        }
        // Real coordinates, a new address that moves the project's origin here: the Project Base Point given its
        // coordinates, so the new site lands on it as the first did (Landing below).
        if (steps.MoveOrigin && Georeferencer.MoveOrigin(doc, state, old) is { } moved)
        {
            info.Add(moved);
        }
        var georeferenced = false;
        if (steps.Georeference)
        {
            (georeferenced, state) = Georeference(doc, state, choice, problems);
        }
        // Kept where it was, a new address nearby lands its true offset from the old one (turned as the old site
        // plan), so the two lots lie as on the map. One far off (another town) lands on the old place, its turn
        // kept: that far out Revit can't place anything (nothing loaded, not a word).
        var (kept, keptOn) = state.Frame is null ? Landing(doc, state) : (Placement.Get(doc, state), LandsOn.Point);
        if (steps.ForgetHold)
        {
            state = AnchorPoint.ForgetHold(doc, state);
        }
        var (target, on) = Target(doc, state, site, choice, old, (kept, keptOn));
        if (on != LandsOn.Point)
        {
            info.Add(Fill(on switch
            {
                LandsOn.BaseAway => Strings.Placement_LandedOnBase,
                LandsOn.BaseOut => Strings.Placement_LandedOnBaseOut,
                LandsOn.OriginBothOut => Strings.Placement_LandedOnOriginBothOut,
                _ => Strings.Placement_LandedOnOrigin,
            }, AnchorPoint.PointName(state.Options)));
        }
        // "Keep the site plan in place".
        if (steps.HoldHere)
        {
            state = AnchorPoint.HoldHere(doc, state, target);
        }
        if (t.Commit() != TransactionStatus.Committed)
        {
            Receipt(RevitStopped);
            return null;
        }
        return new StoreResult(target, state, contextCleared, georeferenced);
    }

    // Grunden's facts for this address. None: their guard fell over (logged).
    private static void WriteFacts(Document doc, string? facts, bool newAddress, List<string> problems, List<string> info)
    {
        var (factsStep, factsNote) = AddressLoad.Facts(facts is not null, newAddress, ProjectStore.Has(doc, StoredBytes.FactsName));
        if (factsStep == FactsStep.Write)
        {
            ProjectStore.WriteSiteFacts(doc, facts!);
        }
        else if (factsStep == FactsStep.Clear)
        {
            ProjectStore.ClearSiteFacts(doc);
        }
        if (factsNote == FactsNote.Missing)
        {
            problems.Add(Strings.Address_FactsMissing);
        }
        else if (factsNote == FactsNote.Kept)
        {
            info.Add(Strings.Address_FactsKept);
        }
    }

    // True when the old address's context was cleared.
    private static bool WriteContext(Document doc, LoadedSite site, bool newAddress)
    {
        var cleared = false;
        // The old address's neighbours, shown or kept, would be built round the new lot by Refresh and Context.
        if (newAddress && ProjectStore.Has(doc, StoredBytes.ContextName))
        {
            ContextMasses.Remove(doc);
            ProjectStore.ClearContext(doc);
            cleared = true;
        }
        // The context buildings came with the same calls: kept, so Context Buildings only shows them.
        if (site.ContextJson is { } context)
        {
            ProjectStore.WriteContext(doc, context);
        }
        return cleared;
    }

    // Real coordinates in a project without them: given from the site (a new address: on the Project Base
    // Point). A project that has them already places a new address at its real place, beside the old one.
    // Failed, or another system: a problem, as the user must act.
    private static (bool Georeferenced, ModelState State) Georeference(Document doc, ModelState state, CoordinateChoice.Choice choice,
        List<string> problems)
    {
        var fresh = AddressLoad.Fresh(choice.Restart, state.Frame is not null);
        (var real, state) = Georeferencer.Apply(doc, state, fresh: fresh, force: choice.SetCoordinates);
        if (real is { IsProblem: true })
        {
            problems.Add(real.Text);
            return (false, state);
        }
        // Said in the headline and the coordinates line, with the origin's E/N: not again in the details.
        return (real is not null, state);
    }

    // Where the site lands, and on what; $kept: its place before the hold was forgotten.
    private static (Placement Site, LandsOn On) Target(Document doc, ModelState state, LoadedSite site, CoordinateChoice.Choice choice, SiteData? old,
        (Placement Site, LandsOn On) kept)
    {
        var realCoordinates = choice.Options.SiteAnchor == ProjectOptions.AnchorShared;
        // Real coordinates: always at its real place by them (a new address beside the old one, the same one again),
        // never by the frame kept before, which may be stale (an import deleted; an Undo after Work Direction leaves
        // it turned).
        var byCoordinates = realCoordinates ? SharedCoordinates.Place(doc, state) : null;
        PointM? oldPoint = old is { AddressE: { } e0, AddressN: { } n0 } ? new PointM(e0, n0) : null;
        var (where, offset) = AddressMove.Target(byCoordinates is not null, choice.Restart, choice.NewAddress, realCoordinates,
            oldPoint, site.Context.X, site.Context.Y);
        return where switch
        {
            AddressTarget.ByCoordinates => (byCoordinates!, LandsOn.Point),
            AddressTarget.Landing => Landing(doc, state),
            AddressTarget.Offset => (Placement.At(kept.Site.Point(offset.X, offset.Y, 0), Angles.ToRadians(kept.Site.Frame.AngleToTrueNorth)), LandsOn.Point),
            _ => kept,
        };
    }

    // Where a site with nothing kept to go by lands (AddressMove.Landing), turned as the anchor.
    private static (Placement Site, LandsOn On) Landing(Document doc, ModelState state)
    {
        var landing = Placement.Landing(doc, state);
        var (at, on) = AddressMove.Landing(state.Options, landing.Frame.Origin, Placement.OnBase(doc).Frame.Origin);
        return (on == LandsOn.Point ? landing : Placement.At(Units.FeetOf(at), Transforms.NorthAngle(landing.Rotation)), on);
    }

    // 2. The site plan, in its own transaction: a failed import leaves the rest ($importFailed says why). With the paper
    // straight in a turned project, the DXF is drawn again for $view's north from what was fetched (nothing fetched
    // again); without, the north-up one is turned as a whole at the import.
    private static ImportInstance? ImportSiteplan(Document doc, ModelState state, ViewPlan view, ProjectOptions options, string tempDir, string dxfPath,
        Placement target, LoadedSite site, TerrainGrid grid, string address, List<string> lines, out string? importFailed)
    {
        importFailed = null;
        ImportInstance? import = null;
        if (options.ImportSiteplan)
        {
            try
            {
                var turn = SiteplanRedraw.TurnFor(options, target, view);
                if (SiteplanTurn.DrawnAgain(options.SiteplanPaperStraight, target.Frame.AngleToTrueNorth))
                {
                    File.WriteAllText(dxfPath, SiteplanRedraw.Draw(state, options,
                        SurroundingsJson.Read(site.SurroundingsJson).WithTerrain(grid, state.Origin), address, turn, target));
                }
                if (Transactions.InTransaction(doc, Strings.Undo_ImportSitePlan, () => import = SiteplanImport.Import(doc, state, view, dxfPath, target, turn)))
                {
                    lines.Add(Fill(Strings.Address_Imported, view.Name));
                    SiteplanImport.TryDelete(tempDir);
                }
                else
                {
                    // Rolled back by Revit: the element assigned inside is gone.
                    Core.Log.Error("failed", ("where", "site plan import"), ("why", "Revit didn't accept the transaction"));
                    import = null;
                    importFailed = Strings.Address_ImportNotAccepted;
                }
            }
            catch (Exception ex) when (SiteplanRedraw.Failed(ex))
            {
                JegaLog.Caught("site plan import", ex);
                import = null;
                importFailed = ex.Message;
            }
        }
        else
        {
            SiteplanImport.TryDelete(tempDir);
        }
        return import;
    }

    // 3. The anchor's place, the Survey Point and the terrain: $state with the site laid. Null when it failed (said):
    // the caller then undoes the whole load (the group).
    private static ModelState? StoreTerrain(Document doc, ModelState state, string address, LoadedSite site, TerrainGrid grid, Placement target,
        ImportInstance? import, bool restart, List<string> problems)
    {
        var laid = state;
        void Store()
        {
            if (import is null && restart)
            {
                // The old address's site plan, still there: Refresh mustn't follow it back.
                foreach (var stale in ProjectStore.Marked(doc, SiteplanMark.Role, typeof(ImportInstance)))
                {
                    ProjectStore.Unmark(stale);
                }
            }
            laid = Laying.Lay(doc, state, target);
            ProjectStore.WriteTerrain(doc, grid, address);
            ProjectStore.WriteSurroundings(doc, site.SurroundingsJson);
            TerrainMarks.Draw(doc, laid, problems);
        }
        try
        {
            if (!Transactions.InTransaction(doc, Strings.Undo_LoadTerrain, Store))
            {
                Receipt(RevitStopped);
                return null;
            }
        }
        catch (Autodesk.Revit.Exceptions.ApplicationException e)
        {
            JegaLog.Caught("Load from Address: store terrain", e);
            Receipt(new ReceiptText(Strings.Address_StoreFailed)
            {
                Lines = [Strings.Address_StoreFailedNext],
                Details = [Fill(Strings.Receipt_Revit, e.Message)],
                Warning = true,
            });
            return null;
        }
        return laid;
    }

    // The model is left as it was (the group is rolled back).
    private static ReceiptText RevitStopped => Receipts.RevitStopped(Strings.Ribbon_LoadFromAddress);
}
