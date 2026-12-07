namespace Jega.Core;

/// <summary>What an OK in Settings does with its change, decided on values; Revit asks the questions, writes and says
/// it.</summary>
public static class SettingsPlan
{
    /// <summary>The floor's DVR90 kept in Jega (FloorDvr90Mm), not in the Survey Point's elevation: once stored there,
    /// or under Manual georeference.</summary>
    public static bool FloorInJega(ProjectOptions options) =>
        options.FloorDvr90Mm is not null || options.SiteAnchor != ProjectOptions.AnchorShared;

    /// <summary>The options written at OK: the floor's DVR90 ($dvr90Mm) stored only when it changed, and then only when
    /// kept in Jega ($inJega); in the Survey Point none is stored.</summary>
    public static ProjectOptions ToWrite(ProjectOptions chosen, SettingsChange change, bool inJega, double dvr90Mm) =>
        !change.NewDvr90 ? chosen : chosen with { FloorDvr90Mm = inJega ? dvr90Mm : null };

    /// <summary>A new cross size: a parametric family just gets its Size, a fixed one (or none yet) is made again.</summary>
    public static CrossPlan Cross(SettingsChange change, bool parametric) =>
        !change.NewCross ? CrossPlan.None : parametric ? CrossPlan.SetSize : CrossPlan.Remake;

    /// <summary>What OK asks before anything is saved, from the options $before and $chosen on the model as the window
    /// opened ($state); the bools are Revit's facts about the site plan, the coordinates and the links.</summary>
    public static SettingsQuestions Questions(ProjectOptions before, ProjectOptions chosen, SettingsChange change, ModelState state,
        bool redrawPossible, bool hasCoordinates, bool onOwnCoordinates, bool hasLinks)
    {
        var wasShared = before.SiteAnchor == ProjectOptions.AnchorShared;
        var isShared = chosen.SiteAnchor == ProjectOptions.AnchorShared;
        // Other layers are what the change is for: drawn again unasked. A new language alone is asked about.
        var redraw = !redrawPossible ? RedrawPlan.No
            : change.Layers ? RedrawPlan.Yes
            : change.Language ? RedrawPlan.Ask
            : RedrawPlan.No;
        // Back to real coordinates over coordinates not this site's (another address's, a template's, a surveyor's).
        var askCoordinates = !wasShared && isShared && state.Frame is not null && state.Origin is not null
            && hasCoordinates && !onOwnCoordinates;
        var askPutBack = AsksPutBack(before, chosen, state.CoordinatesBefore is not null);
        // Raising the Survey Point moves links placed by the shared coordinates up or down.
        var floor = !isShared ? FloorPlan.InJega
            : change.NewDvr90 && hasLinks ? FloorPlan.Ask
            : FloorPlan.InSurvey;
        return new SettingsQuestions(redraw, askCoordinates, askPutBack, floor);
    }

    /// <summary>Leaving real coordinates, OK asks whether to put the project's own back: only coordinates Jega set over
    /// them ($hasCoordinatesBefore) can be.</summary>
    public static bool AsksPutBack(ProjectOptions before, ProjectOptions chosen, bool hasCoordinatesBefore) =>
        before.SiteAnchor == ProjectOptions.AnchorShared && chosen.SiteAnchor != ProjectOptions.AnchorShared && hasCoordinatesBefore;

    /// <summary>What a new DVR90 of Revit's 0 ($dvr90Mm) is said as: on the chosen level when it still exists
    /// ($onLevel), else absolute or relative.</summary>
    public static ZeroNote Zero(bool onLevel, double dvr90Mm) =>
        onLevel ? ZeroNote.OnLevel : ProjectOptions.IsAbsolute(dvr90Mm) ? ZeroNote.Absolute : ZeroNote.Relative;
}

/// <summary>How Revit's 0 is said after a new DVR90.</summary>
public enum ZeroNote
{
    OnLevel,
    Absolute,
    Relative,
}

/// <summary>What Settings' OK asks, in this order; Cancel at any of them saves nothing.</summary>
public sealed record SettingsQuestions(RedrawPlan Redraw, bool AskCoordinates, bool AskPutBack, FloorPlan Floor);

/// <summary>Whether the site plan is drawn again at OK.</summary>
public enum RedrawPlan
{
    No,
    Yes,

    /// <summary>Asked: only the language changed.</summary>
    Ask,
}

/// <summary>Where the floor's DVR90 goes with a new DVR90 at OK.</summary>
public enum FloorPlan
{
    /// <summary>Kept in Jega (FloorDvr90Mm): Manual georeference.</summary>
    InJega,

    /// <summary>In the Survey Point's elevation.</summary>
    InSurvey,

    /// <summary>Asked: real coordinates with links that would move up or down.</summary>
    Ask,
}

/// <summary>What a new cross size does to the cross family.</summary>
public enum CrossPlan
{
    /// <summary>The size didn't change.</summary>
    None,

    /// <summary>The parametric family's Size set.</summary>
    SetSize,

    /// <summary>The family made again outside the transaction (a family document can't be made inside one) and loaded
    /// inside it.</summary>
    Remake,
}
