using System.Windows.Interop;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Jega.Core;
using Jega.Revit.Resources;
using static Jega.Revit.Ui;

namespace Jega.Revit;

// The project's settings live in the model, so a colleague gets the same; keys and tokens in a file on this PC, never
// in the project, as a .rvt gets sent on. OK saves and, when something of the project's changed, Refreshes: one Undo.
[Transaction(TransactionMode.Manual)]
public class SettingsCommand : JegaCommand
{
    protected override string Button => Strings.Ribbon_Settings;

    // LayersCommand (the ribbon's Layers) opens on the Layers tab.
    protected virtual bool OnLayers => false;

    // The window's terrain points (TerrainPoints) and the site plan's status are read from the frame.
    protected override bool UsesFrame => true;

    protected override Result Run(ExternalCommandData data, Document doc, ModelState state)
    {
        // Stopped: the window not opened, as Levels would take the chosen terrain point for gone and OK drop it.
        if (LotTerrainCommand.TerrainPoints(doc, state) is not { } terrainPoints)
        {
            Receipt(new ReceiptText(Strings.Work_NothingChanged) { Warning = true });
            return Result.Cancelled;
        }
        // Revit rolls back every transaction a command committed when it returns Cancelled or Failed, so once "Clear
        // selected" has committed, every way out is Succeeded: the settings themselves are still never saved by those.
        var cleared = false;
        Result NotSaved(Result result) => cleared ? Result.Succeeded : result;
        var inputs = Inputs(doc, state, terrainPoints, parts =>
        {
            var (receipt, any) = Cleanup.Clear(doc, state, parts);
            cleared |= any;
            return receipt;
        });
        var window = new SettingsWindow(inputs);
        new WindowInteropHelper(window) { Owner = data.Application.MainWindowHandle };
        if (window.ShowDialog() != true)
        {
            return NotSaved(Result.Cancelled);
        }
        var change = SettingsChange.Of(inputs.Options, window.Options, inputs.Dvr90Mm, window.Dvr90Mm, inputs.OffsetMm, window.OffsetMm);
        if (Ask(doc, state, window, change) is not { } answers)
        {
            return NotSaved(Result.Cancelled);
        }

        var notes = new List<string>();
        // What failed and needs the user: first in the receipt, with the warning icon.
        var problems = new List<string>();
        // So all OK writes (labels, receipts, the ribbon) is in the chosen language; back to the old one unless Keep.
        using var spoken = ProjectLanguage.Try(window.Options.Language);
        SaveMachine(window.Machine, inputs.Machine, problems);
        // The key alone needs no Refresh.
        if (!change.ProjectChanged)
        {
            ShowSaved(problems, notes, null);
            return Result.Succeeded;
        }
        // A fixed cross (or none yet) is made again now, outside the transaction, and loaded below.
        var cross = SettingsPlan.Cross(change, CrossSymbol.Parametric(doc));
        if (cross == CrossPlan.Remake && CrossSymbol.Prepare(doc, state, window.Options.LevelCrossMm) is { } crossNote)
        {
            problems.Add(crossNote);
        }
        // One Undo for the settings and the Refresh that applies them, so an Undo never leaves the settings saved and
        // what's built unchanged.
        using var group = new TransactionGroup(doc, Strings.Undo_Settings);
        group.Start();
        var saving = new Saving(doc, state, window, change, answers, cross, inputs.Levels, notes, problems);
        if (!Transactions.InTransaction(doc, Strings.Undo_Settings, saving.Save))
        {
            group.RollBack();
            spoken.Dispose();  // not saved: the language spoken before already, so this receipt is in it
            Receipt(saving.RedrawFailed is { } fault ? RedrawFailed(fault, problems) : new ReceiptText(Strings.Settings_NotSaved) { Warning = true });
            return NotSaved(Result.Failed);
        }
        // Logged again after commit: Revit can turn a redrawn import after the transaction.
        if (answers.Redraw && SiteplanMark.Find(doc) is { } redrawn)
        {
            Core.Log.Info($"Redraw committed: {SiteplanRedraw.Trace(redrawn)}");
        }
        spoken.Keep();
        var applied = Apply(doc, saving.State, change);
        group.Assimilate();
        ShowSaved(problems, notes, applied);
        return Result.Succeeded;
    }

    // What the window opens on; $clear is "Clear selected", which commits on its own.
    private SettingsInputs Inputs(Document doc, ModelState state, Dictionary<string, double> terrainPoints,
        Func<IReadOnlyCollection<string>, string> clear)
    {
        var stored = ProjectStore.Read(doc);
        var dvr90 = Dvr90.AtRevitZero(doc, state).Mm;
        var options = state.Options;
        // The floor's elevation goes in the Survey Point's, so Revit's elevations show DVR90 from it and the height
        // above the floor from the Project Base Point. Kept in Jega instead (FloorDvr90Mm) under Manual georeference,
        // or when asked at OK because links would move up or down.
        var floorInJega = SettingsPlan.FloorInJega(options);
        var machine = MachineOptions.Load(out var machineProblem);
        var warnings = Warnings(state, machine, machineProblem);
        var keyMissing = string.IsNullOrWhiteSpace(Secret.Unprotect(machine.DatafordelerKeyProtected));
        // Read from the family: Edit Type may have changed its Size.
        var crossMm = CrossSymbol.SizeMm(doc, state);
        // To the 2 decimals the field shows, else an odd size such as 3/32" would count as changed at every OK.
        var textMm = Math.Round(TerrainLines.TextSizeMm(doc, state), 2);
        // The layers in the form the window writes them, so an untouched OK isn't a change (and a redraw).
        var start = options.WithLayersAsSettingsWrites() with { LevelCrossMm = crossMm, LabelTextMm = textMm };
        var levels = Levels(doc);
        return new SettingsInputs
        {
            Options = start, Dvr90Mm = dvr90, FloorInJega = floorInJega, SurveyPointMm = Dvr90.SurveyPointMm(doc),
            OffsetMm = stored?.LastOffsetMm, TrueNorth = Placement.FromProject(doc).Frame.AngleToTrueNorth, Machine = machine,
            HouseGroundMm = state.Site?.HouseGroundMm, SiteStatus = SiteTarget.Status(doc, state), Warnings = warnings,
            KeyMissing = keyMissing, Georeference = Georeferencer.Preview(doc, state), AnchorNotes = AnchorNotes(doc, state), TerrainPoints = terrainPoints,
            Levels = levels, PlanLevels = Levels(doc, withTerrain: true), OnLayers = OnLayers,
            Look = () => Cleanup.Look(doc, state),
            Clear = clear,
        };
    }

    // The window shows the defaults, and OK saves them over what couldn't be read.
    private static List<string> Warnings(ModelState state, MachineOptions machine, string? machineProblem)
    {
        var warnings = new List<string>();
        if (state.OptionsUnreadable)
        {
            warnings.Add(Strings.Settings_WarnOptionsUnreadable);
        }
        if (machineProblem is not null)
        {
            warnings.Add(Fill(Strings.Settings_WarnMachineUnreadable, machineProblem));
        }
        else if (!Secret.TryUnprotect(machine.DatafordelerKeyProtected, out _))
        {
            warnings.Add(Strings.Settings_WarnKeyUnreadable);
        }
        return warnings;
    }

    // Jega's Terrain level moves with the terrain: no level to measure Revit's 0 from, but the site plan may lie on it
    // and move with it.
    private static List<LevelChoice> Levels(Document doc, bool withTerrain = false) =>
        new FilteredElementCollector(doc).OfClass(typeof(Level)).Cast<Level>()
            .Where(l => withTerrain || !ProjectStore.Is(l, TerrainLevel.Role))
            .OrderBy(l => l.ProjectElevation)
            .Select(l => new LevelChoice(l.UniqueId, l.Name, Units.MmFromFeet(l.ProjectElevation))).ToList();

    private sealed record Answers(bool Redraw, bool SetCoordinates, bool PutBack, bool FloorInJega);

    // Asked before anything is saved; null for Cancel at any of them, which saves nothing.
    private static Answers? Ask(Document doc, ModelState state, SettingsWindow window, SettingsChange change)
    {
        var hasLinks = SharedCoordinates.HasLinks(doc);
        var ask = SettingsPlan.Questions(state.Options, window.Options, change, state, SiteplanRedraw.Possible(doc),
            SharedCoordinates.HasCoordinates(doc), SharedCoordinates.OnOwn(doc, state), hasLinks);
        // Drawn from what the model keeps, nothing fetched.
        var redraw = ask.Redraw == RedrawPlan.Yes;
        if (ask.Redraw == RedrawPlan.Ask)
        {
            if (AskRedraw(window.Options) is not { } answer)
            {
                return null;
            }
            redraw = answer;
        }
        // Asked as Load from Address asks. Where they don't fit, only Jega's can be set: following them would be Manual
        // georeference again.
        var setCoordinates = false;
        if (ask.AskCoordinates)
        {
            var moves = SharedCoordinates.Moves(doc, state, state.Origin!.Value);
            if (CoordinateChoice.ExistingCoordinates(moves, hasLinks, Strings.Settings_CancelLosesAll, orManual: false) is not { } set)
            {
                return null;
            }
            setCoordinates = set;
        }
        // Real ones the project had already (a surveyor's) were never touched, so not asked about.
        var putBack = false;
        if (ask.AskPutBack)
        {
            if (AskPutBack(doc, state.CoordinatesBefore!.Value) is not { } back)
            {
                return null;
            }
            putBack = back;
        }
        // The user may keep the floor in Jega so links don't move up or down.
        var inJega = ask.Floor == FloorPlan.InJega;
        if (ask.Floor == FloorPlan.Ask)
        {
            if (AskFloorWithLinks(window.Dvr90Mm - Dvr90.SurveyPointMm(doc)) is not { } kept)
            {
                return null;
            }
            inJega = kept;
        }
        return new Answers(redraw, setCoordinates, putBack, inJega);
    }

    // Their own file, not the project: not undone with it.
    private static void SaveMachine(MachineOptions chosen, MachineOptions before, List<string> problems)
    {
        if (chosen == before)
        {
            return;
        }
        try
        {
            chosen.Save();
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException)
        {
            JegaLog.Caught("Settings: save settings.json", ex);
            problems.Add(Fill(Strings.Settings_MachineSaveFailed, MachineOptions.DefaultPath, ex.Message));
        }
    }

    // The settings' transaction; State is the model's state after it.
    private sealed class Saving(Document doc, ModelState state, SettingsWindow window, SettingsChange change, Answers answers,
        CrossPlan cross, IReadOnlyList<LevelChoice> levels, List<string> notes, List<string> problems)
    {
        private readonly ProjectOptions _before = state.Options;

        public ModelState State { get; private set; } = state;

        // A failed redraw rolls the whole OK back: layers saved over the plan drawn with the old ones would be out of
        // step until the next redraw.
        public RedrawFault? RedrawFailed { get; private set; }

        public bool Save()
        {
            State = ProjectStore.WriteOptions(doc, State, SettingsPlan.ToWrite(window.Options, change, answers.FloorInJega, window.Dvr90Mm));
            // Redrawn where the old one was first; then moved onto the anchor below.
            if (answers.Redraw)
            {
                try
                {
                    notes.AddRange(SiteplanRedraw.Run(doc, State, window.Options, change.Language, change.Layers));
                }
                catch (Exception ex) when (SiteplanRedraw.Failed(ex))
                {
                    JegaLog.Caught("Settings redraw", ex);
                    RedrawFailed = RedrawFaults.Of(ex);
                    return false;
                }
            }
            else if (change.Layers)
            {
                // No import to draw again (none, or exploded): said, as OK changes nothing to be seen.
                notes.Add(Strings.Layers_Later);
            }
            if (change.LevelLater && SiteplanMark.Find(doc) is not null)
            {
                notes.Add(Strings.Plan_LevelLater);
            }
            if (change.AnchorChanged && Laid(State) is { } laid)
            {
                State = MoveToNewAnchor(doc, State, laid, _before, window.Options, answers.PutBack, answers.SetCoordinates, notes);
            }
            if (cross == CrossPlan.SetSize)
            {
                CrossSymbol.SetSizeMm(doc, window.Options.LevelCrossMm);
            }
            else if (cross == CrossPlan.Remake && CrossSymbol.Load(doc, State, window.Options.LevelCrossMm) is { } crossLoad)
            {
                problems.Add(crossLoad);
            }
            if (change.NewText)
            {
                TerrainLines.SetTextSizeMm(doc, window.Options.LabelTextMm);
            }
            if (change.NewDvr90)
            {
                SetRevitZero(doc, window.Dvr90Mm, answers.FloorInJega, window.Options, levels, notes);
            }
            if (change.NewOffset && window.OffsetMm is { } offset)
            {
                ProjectStore.WriteOffset(doc, State, offset, labels: false);
            }
            // Once for all of OK. A fixed cross loaded again took its crosses with it; the texts' distances from the line
            // follow their size, their places the site plan's texts. A redraw alone says nothing of views left as they were.
            var said = change.NewCross || change.NewText || change.NewOffset;
            if ((said || answers.Redraw) && TerrainLines.Update(doc, State) is { } labelsProblem && said)
            {
                problems.Add(labelsProblem);
            }
            return true;
        }
    }

    // Refresh in the same Undo; null with no terrain yet or only the drawing changed.
    private static ReceiptText? Apply(Document doc, ModelState state, SettingsChange change)
    {
        if (change.DrawingOnly || !StoredTerrain.TryGet(doc, out _, out _, out _))
        {
            return null;
        }
        var (refreshed, receipt, _, _) = RefreshCommand.Run(doc, state);
        // Refresh cancelled (its question about a deleted site plan): the settings stay saved, said not applied.
        if (receipt is null)
        {
            return new ReceiptText(Fill(Strings.Settings_NotApplied, Strings.Refresh_Cancelled)) { Warning = true };
        }
        return refreshed == Result.Succeeded ? receipt : receipt with { Result = Fill(Strings.Settings_NotApplied, receipt.Result), Warning = true };
    }

    // Nothing of the project's saved; $problems from before it (this PC's settings.json, the cross's family) still stand.
    // The exception is in jega.log only. CS8524 only asks for numbers no member has.
#pragma warning disable CS8524
    private static ReceiptText RedrawFailed(RedrawFault fault, List<string> problems) => fault switch
    {
        RedrawFault.TempFolder => new ReceiptText(Strings.Settings_RedrawTempFolder) { Lines = [Strings.Settings_RedrawTempFolderNext, .. problems], Warning = true },
        RedrawFault.StoredData => new ReceiptText(Strings.Settings_RedrawStoredData) { Lines = [Strings.Settings_RedrawStoredDataNext, .. problems], Warning = true },
        RedrawFault.Revit => new ReceiptText(Strings.Settings_RedrawRevit) { Lines = [Strings.Settings_RedrawRevitNext, .. problems], Warning = true },
    };
#pragma warning restore CS8524

    // Null for Cancel: nothing saved.
    private static bool? AskRedraw(ProjectOptions chosen)
    {
        var name = SiteplanRedraw.LanguageName(chosen.Language);
        return AskYesNo(Fill(Strings.Redraw_AskLanguage, name), Strings.Redraw_AskLanguageContent,
            (Strings.Redraw_Yes, Fill(Strings.Redraw_YesNoteLanguage, name)), (Strings.Redraw_No, Strings.Redraw_NoNoteLanguage),
            Strings.Settings_CancelLosesAll);
    }

    // Raising the Survey Point moves links placed by the shared coordinates $deltaMm up (or down). True = keep it in
    // Jega instead, false = move them, null = Cancel (nothing saved). Moving them is the first link, hence the !.
    private static bool? AskFloorWithLinks(double deltaMm) =>
        !AskYesNo(Strings.Levels_LinksAsk,
            Fill(Strings.Levels_LinksAskContent, Shown.Level(Math.Abs(deltaMm)), deltaMm > 0 ? Strings.Levels_LinksDown : Strings.Levels_LinksUp),
            (Strings.Levels_LinksSurvey, Strings.Levels_LinksSurveyNote), (Strings.Levels_LinksJega, Strings.Levels_LinksJegaNote),
            Strings.Settings_CancelLosesAll);

    // True = put $before back, false = keep the address's, null = cancel. Said in numbers (at Revit's 0), as links
    // placed by the coordinates follow.
    private static bool? AskPutBack(Document doc, (double EastWest, double NorthSouth, double Angle) before)
    {
        var now = doc.ActiveProjectLocation.GetProjectPosition(XYZ.Zero);
        // What shows as 0 is left out, as in Ui.Movement.
        var (metres, degrees, moved, turned) = SiteMove.PutBack(
            new(Units.MmFromFeet(before.EastWest), Units.MmFromFeet(before.NorthSouth)), before.Angle,
            new(Units.MmFromFeet(now.EastWest), Units.MmFromFeet(now.NorthSouth)), now.Angle);
        var content = PutBackContent(metres, degrees, moved, turned);
        var go = SharedCoordinates.HasLinks(doc) ? Ui.Movement(metres, degrees) : null;
        var links = go is null ? "" : " " + Fill(Strings.Coordinates_BackLinks, go);
        return AskYesNo(Strings.Coordinates_Ask, content,
            (Strings.Coordinates_Back, Strings.Coordinates_BackNote + links), (Strings.Coordinates_Leave, Strings.Coordinates_LeaveNote),
            Strings.Settings_CancelLosesAll);
    }

    private static string PutBackContent(double metres, double degrees, bool moved, bool turned)
    {
        if (!moved && turned)
        {
            return Fill(Strings.Coordinates_AskContentTurned, degrees);
        }
        return Fill(turned ? Strings.Coordinates_AskContent : Strings.Coordinates_AskContentMoved, metres, degrees);
    }

    // The site as laid last (mm, radians); null with none loaded yet.
    private static (PointMm AtMm, double Angle)? Laid(ModelState state) =>
        state.Frame is var (x, y, a) ? (Units.MmOf(new XYZ(x, y, 0)), a) : null;

    // What OK will do with the site for each anchor, as MoveToNewAnchor does it (the hold forgotten first).
    private static Dictionary<string, string> AnchorNotes(Document doc, ModelState state)
    {
        var laid = Laid(state);
        var basePoint = Placement.OnBase(doc).Frame.Origin;
        string Note(string anchor)
        {
            var chosen = state.Options with { SiteAnchor = anchor };
            var landing = AnchorPoint.Of(doc, state with { Options = chosen }, raw: true).Frame.Origin;
            var point = AnchorPoint.PointName(chosen);
            var said = AnchorMove.Said(chosen, laid, landing, basePoint) switch
            {
                (AnchorNote.LandsOnPoint, _) => Fill(Strings.Location_WillLandOnPoint, AnchorPoint.Describe(chosen)),
                (AnchorNote.LandsOnBaseAway, _) => Fill(Strings.Location_WillLandOnBase, point),
                (AnchorNote.LandsOnBaseOut, _) => Fill(Strings.Location_WillLandOnBaseOut, point),
                (AnchorNote.LandsOnOrigin, _) => Fill(Strings.Location_WillLandOnOrigin, point),
                (AnchorNote.LandsOnOriginBothOut, _) => Fill(Strings.Location_WillLandOnOriginBothOut, point),
                (AnchorNote.PointAway, var km) => Fill(Strings.Location_WillStay, point, km),
                (AnchorNote.PointOutOfReach, var km) => Fill(Strings.Location_WillStayPointOut, point, km),
                (AnchorNote.SiteOutOfReach, var km) => Fill(Strings.Location_WillStaySiteOut, point, km, AnchorPoint.BackTo(doc, chosen)),
                _ => Fill(Strings.Location_WillMove, AnchorPoint.Describe(chosen)),
            };
            // Worked out on the coordinates as they are now; putting the project's own back after OK moves the points.
            return SettingsPlan.AsksPutBack(state.Options, chosen, state.CoordinatesBefore is not null)
                ? said + " " + Strings.Location_RecountedOnPutBack
                : said;
        }
        return new[] { ProjectOptions.AnchorBase, ProjectOptions.AnchorSurvey, ProjectOptions.AnchorOrigin, ProjectOptions.AnchorShared }
            .ToDictionary(a => a, Note);
    }

    // Inside the settings' transaction, after the chosen options are written ($state has them). $laid: the site now;
    // $options: before; $chosen: the window's; $setCoordinates: Jega's set over the project's own (asked).
    private static ModelState MoveToNewAnchor(Document doc, ModelState state, (PointMm AtMm, double Angle) laid, ProjectOptions options,
        ProjectOptions chosen, bool putBack, bool setCoordinates, List<string> notes)
    {
        // Fresh: on the Project Base Point, where the origin always is.
        if (AnchorMove.Georeferences(chosen))
        {
            (var real, state) = Georeferencer.Apply(doc, state, fresh: true, force: setCoordinates);
            if (real is not null)
            {
                notes.Add(real.Text);
            }
        }
        // On the state after Georeference, which may have recorded them.
        switch (AnchorMove.Coordinates(options, chosen, putBack, state.CoordinatesBefore is not null))
        {
            // First, so the site lands by them.
            case CoordinatesBeforeStep.PutBack:
                var own = state.CoordinatesBefore!.Value;
                var location = doc.ActiveProjectLocation;
                var now = location.GetProjectPosition(XYZ.Zero);
                location.SetProjectPosition(XYZ.Zero, new ProjectPosition(own.EastWest, own.NorthSouth, now.Elevation, own.Angle));
                state = ProjectStore.WriteCoordinatesBefore(doc, state, null);
                doc.Regenerate();
                notes.Add(Strings.Location_CoordinatesPutBack);
                break;
            case CoordinatesBeforeStep.Forget:
                state = ProjectStore.WriteCoordinatesBefore(doc, state, null);
                break;
        }
        var turn = AnchorMove.Turn(chosen, laid.Angle);
        // A neighbour's offset from the old anchor means nothing on the new one.
        state = AnchorPoint.ForgetHold(doc, state);
        var landing = Placement.Landing(doc, state, turn);
        // A point far off (once georeferenced, Revit's Survey Point is at the shared 0,0): the site stays, kept from it.
        var (at, angle, heldKm) = AnchorMove.Lands(chosen, laid, landing.Frame.Origin, Transforms.NorthAngle(landing.Rotation));
        (var note, state) = Laying.MoveSiteTo(doc, state, heldKm is null ? landing : Placement.At(Units.FeetOf(at), angle), AnchorPoint.Describe(chosen));
        var point = AnchorPoint.PointName(chosen);
        notes.Add(AnchorMove.Said(chosen, laid, landing.Frame.Origin, Placement.OnBase(doc).Frame.Origin) switch
        {
            (AnchorNote.PointAway, var km) => Fill(Strings.Placement_HeldFarAnchor, point, km),
            (AnchorNote.PointOutOfReach, var km) => Fill(Strings.Placement_HeldPointOutOfReach, point, km),
            (AnchorNote.SiteOutOfReach, var km) => Fill(Strings.Placement_HeldOutOfReach, point, km, AnchorPoint.BackTo(doc, chosen)),
            _ => note,
        });
        return state;
    }

    // Inside the settings' transaction. Kept in Jega: written with the options already; else the Survey Point's
    // elevation is Revit 0's DVR90 height.
    private static void SetRevitZero(Document doc, double dvr90Mm, bool floorInJega, ProjectOptions chosen, IReadOnlyList<LevelChoice> levels, List<string> notes)
    {
        if (!floorInJega)
        {
            var location = doc.ActiveProjectLocation;
            var p = location.GetProjectPosition(XYZ.Zero);
            location.SetProjectPosition(XYZ.Zero, new ProjectPosition(p.EastWest, p.NorthSouth, Units.FeetFromMm(dvr90Mm), p.Angle));
        }
        var on = levels.FirstOrDefault(l => l.Id == chosen.ZeroLevel);
        notes.Add(SettingsPlan.Zero(on is not null, dvr90Mm) switch
        {
            ZeroNote.OnLevel => Fill(Strings.Settings_NowOnLevel, TerrainPointTexts.Of(chosen.ZeroTerrainAt).Point, on!.Name, Shown.Level(dvr90Mm)),
            ZeroNote.Absolute => Strings.Settings_NowAbsolute,
            _ => Fill(Strings.Settings_NowRelative, Shown.Level(dvr90Mm)),
        });
    }

    // $refresh: null when Refresh didn't run. Problems first, the settings' own before Refresh's.
    private static void ShowSaved(List<string> problems, List<string> notes, ReceiptText? refresh)
    {
        // Once: the labels' problem comes twice when Refresh, after a new cross or text size, updates them again, as
        // Refresh's headline or among its lines.
        List<string> all = [.. problems.Concat(refresh is { Warning: true } ? [refresh.Result] : Array.Empty<string>()).Distinct()];
        if (all.Count == 0 && notes.Count == 0 && refresh is null)
        {
            return;
        }
        var done = refresh is null ? Strings.Settings_Saved : Strings.Settings_SavedAndRefreshed;
        // A site held out of reach is said by the new anchor's move and again by Refresh holding it: once, as Refresh's.
        var refreshLines = refresh?.Lines ?? [];
        Receipt(new ReceiptText(all.Count > 0 ? all[0] : done)
        {
            Lines = [all.Count > 0 ? Strings.Settings_Saved : null, .. all.Skip(1), .. notes.Where(n => !all.Contains(n) && !refreshLines.Contains(n)),
                .. refreshLines.Where(l => l is null || !all.Contains(l))],
            Steps = refresh?.Steps ?? [],
            Next = refresh?.Next ?? [],
            Details = refresh?.Details ?? [],
            Warning = all.Count > 0,
        });
    }
}
