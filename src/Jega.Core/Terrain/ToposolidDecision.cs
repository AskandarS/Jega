namespace Jega.Core;

/// <summary>Whether the Toposolid made before is kept, moved along with the site ($FollowFrom), or made again ($Why, to
/// the log), from what is recorded on it ($Built "site@place", $Dvr90Mm, $Shape). Revit moves it.</summary>
/// <param name="Earlier">Made again only because an earlier Jega made it with all points (ToposolidInputs.EarlierSiteInputs).</param>
/// <param name="Coarse">Made again because Revit refused the points added after Create (ToposolidInputs.Coarse).</param>
public sealed record ToposolidDecision(string? Built, double Dvr90Mm, string? Shape, string? Why, string? FollowFrom, string Place, bool Remade = false,
    bool Earlier = false, bool Coarse = false)
{
    /// <summary>The decision from the record on it ($recorded: inputs with its shape, and Revit 0's DVR90 then, mm),
    /// against what it would be made from now ($siteInputs at $place; $earlierSiteInputs: ToposolidInputs.EarlierSiteInputs).</summary>
    public static ToposolidDecision Read((string Inputs, double Dvr90Mm)? recorded, string siteInputs, string place, string? earlierSiteInputs = null)
    {
        // Recorded (ToposolidInputs.Record): the same inputs, or made again; its shape after a "#". None: made again.
        if (recorded is not { } r)
        {
            return new(null, 0, null, "no inputs recorded", null, place);
        }
        var (built, shape) = ToposolidInputs.ParseRecord(r.Inputs);
        // Neither kept nor followed: kept, it would stay coarse, and Keep and LevelTo would measure at points it lacks.
        if (ToposolidInputs.IsCoarse(built))
        {
            return new(built, r.Dvr90Mm, shape, "made coarse: Revit refused the points added after Create", null, place, Coarse: true);
        }
        string? why = null, from = null;
        var earlier = false;
        // The same terrain at another place: along with the site, unless Revit took it there already.
        if (ToposolidInputs.SitePlace(built) is var (wasSite, wasPlace))
        {
            if (wasSite != siteInputs && wasSite == earlierSiteInputs)
            {
                (why, earlier) = ("made by an earlier Jega with all points, now thinned", true);
            }
            else if (wasSite != siteInputs)
            {
                why = "what it is made from changed (lot, terrain, spacing or thickness)";
            }
            else if (!ToposolidInputs.SamePlace(wasPlace, place))
            {
                from = wasPlace;
            }
            else
            {
                // Nothing to follow: taken as made here, so kept as it is.
                built = ToposolidInputs.Inputs(wasSite, place);
            }
        }
        return new(built, r.Dvr90Mm, shape, why, from, place, Earlier: earlier);
    }

    /// <summary>Its shape changed by hand since Jega made or moved it ($shapeNow: ToposolidInputs.Shape of it now, read
    /// only when a shape is recorded: reading it is costly, and Revit can refuse).</summary>
    public bool Edited(Func<string> shapeNow) => Shape is not null && ToposolidInputs.ShapeChanged(shapeNow(), Shape);

    /// <summary>What the user is asked before it is made again: only when that loses hand edits ($edited) or what is
    /// placed on it ($lost); $earlier: ToposolidDecision.Earlier.</summary>
    public static RemakeQuestion Ask(bool fromButton, bool edited, int lost, bool earlier) =>
        !edited && lost == 0 ? RemakeQuestion.None
        : fromButton && edited ? RemakeQuestion.Edited
        : earlier ? RemakeQuestion.Earlier
        : RemakeQuestion.Changed;

    /// <summary>Kept when $asked so (RemakeQuestion.Earlier): the inputs to record so it isn't asked about again, those of
    /// now at its own place (a move since is still followed); null for any other.</summary>
    public string? KeptEarlier(string siteInputs, RemakeQuestion asked) =>
        asked == RemakeQuestion.Earlier && Earlier && Built is { } built && ToposolidInputs.SitePlace(built) is var (_, place) ? ToposolidInputs.Inputs(siteInputs, place) : null;

    /// <summary>It followed the site, to $inputs.</summary>
    public ToposolidDecision Followed(string inputs) => this with { Built = inputs };

    /// <summary>Revit wouldn't move it along with the site ($problem): made again.</summary>
    public ToposolidDecision Refused(string problem) => this with { Why = $"couldn't follow the site from {FollowFrom} to {Place}: {problem}" };

    /// <summary>The button pressed on a shape changed by hand: made again from the terrain (asked first), the only way
    /// back from those changes (Revit's Reset Shape makes it flat). Refresh keeps it.</summary>
    public ToposolidDecision After(bool fromButton, bool edited) => fromButton && edited
        // Kept with it: a move Revit refused, which is said nowhere else.
        ? this with { Remade = true, Why = Why is null ? "Generate Terrain on a shape changed by hand" : $"Generate Terrain on a shape changed by hand; {Why}" }
        : this;

    /// <summary>The DVR90 it was made at, to keep it at (or move it up or down from) when made from $inputs; null:
    /// made again.</summary>
    public double? KeepAt(string inputs) => !Remade && Built == inputs ? Dvr90Mm : null;

    /// <summary>Moved up or down, it wasn't the terrain any more (ToposolidCheck.StillTheTerrain): made again, with the
    /// moves (+ = up) and how far off it was after, mm, for the log; $levelMovedMm null: the level was made.</summary>
    public ToposolidDecision NotTheTerrain(double toMoveMm, double? levelMovedMm, double movedBackMm, double medianMm, int measured,
        int edgePoints, double vertexWorstMm) =>
        this with
        {
            Why = $"couldn't be moved up or down: it was to go {Way(toMoveMm)} (Revit 0's DVR90) and its level "
                  + $"{(levelMovedMm is { } level ? Way(level) : "made")}; it was moved back {Way(movedBackMm)} (the median); "
                  + $"after it {measured} of {edgePoints} edge points measured, median {Signed(medianMm)} mm, "
                  + $"worst vertex on the edge {Signed(vertexWorstMm)} mm (+ = above the terrain)",
        };

    // In words or with a sign either way: the log is read without the code, and "-" alone could be the direction or not.
    private static string Way(double mm) => Mm(Math.Abs(mm)) is var n && n == "0" ? "0 mm" : $"{(mm > 0 ? "up" : "down")} {n} mm";

    private static string Signed(double mm) => Mm(Math.Abs(mm)) is var n && n == "0" ? n : (mm > 0 ? "+" : "-") + n;

    private static string Mm(double mm) => Log.Number(mm, "0.#");

    /// <summary>Why it is made again, for the log, once it isn't kept.</summary>
    public string MadeAgain(string inputs) => Why ?? (Built != inputs ? "its inputs recorded in another form" : "couldn't be moved up or down");
}

/// <summary>The question before a Toposolid is made again (ToposolidDecision.Ask): none, the inputs changed, its shape
/// changed by hand (the button), or made by an earlier Jega with the same lot and terrain.</summary>
public enum RemakeQuestion
{
    None,
    Changed,
    Edited,
    Earlier,
}
