namespace Jega.Core;

/// <summary>What Refresh decides on values; Revit asks, builds and says it.</summary>
public static class RefreshPlan
{
    /// <summary>The terrain kept is the one Load from Address fetched for $site ($terrainFrom: the terrain's file or
    /// address). Not for a terrain of the user's own: a CSV is kept under its file's name.</summary>
    public static bool SameAddress(SiteData? site, string terrainFrom) =>
        site is { AddressE: not null } s && terrainFrom == s.Address;

    /// <summary>A deleted site plan is offered back before the work starts; not after an explode (it would draw over what
    /// is left), when declined this session, or without the surroundings and a frame to draw it by.</summary>
    public static bool OfferRedraw(ModelState state, string terrainFrom, bool hasSiteplan, bool exploded, bool declined, bool hasSurroundings) =>
        state.Options.ImportSiteplan && !hasSiteplan && !exploded && !declined && SameAddress(state.Site, terrainFrom)
        && hasSurroundings && state.Frame is not null;

    /// <summary>No site plan after Refresh: the receipt says the same address brings it back. Unlike OfferRedraw, the
    /// surroundings and a frame aren't asked for.</summary>
    public static bool Reload(ProjectOptions options, SiteData? site, string terrainFrom, bool hasSiteplan, bool exploded) =>
        !hasSiteplan && !exploded && options.ImportSiteplan && SameAddress(site, terrainFrom);

    /// <summary>The shown masses' problem: the buildings kept ($stored) but not computed ($end says why), or kept but
    /// unreadable. None kept: nothing to build, nothing said.</summary>
    public static MassesProblem Masses(bool stored, bool computed, WorkEnd end, bool unreadable) =>
        (stored, computed) switch
        {
            (true, true) => MassesProblem.None,
            (true, false) when end == WorkEnd.Failed => MassesProblem.Failed,
            (true, false) => MassesProblem.Stopped,
            _ when unreadable => MassesProblem.Unreadable,
            _ => MassesProblem.None,
        };

    /// <summary>What Generate did to the Toposolid, for the log: another element than before ($sameElement false) was
    /// made again; the same with what it was built from recorded anew ($builtChanged) was moved.</summary>
    public static ToposolidOutcome Toposolid(bool succeeded, bool sameElement, bool builtChanged) =>
        !succeeded ? ToposolidOutcome.NotDone
        : !sameElement ? ToposolidOutcome.MadeAgain
        : builtChanged ? ToposolidOutcome.Moved
        : ToposolidOutcome.Kept;

    /// <summary>Generate's warnings are Refresh's problems too.</summary>
    public static bool ToposolidProblem(ToposolidOutcome outcome, bool warning) => outcome == ToposolidOutcome.NotDone || warning;

    /// <summary>The receipt's headline: the first problem, else why there is no site plan, else done.</summary>
    public static RefreshHeadline Headline(bool problems, bool noImport, bool exploded, string siteAnchor) =>
        problems ? RefreshHeadline.Problem
        : noImport && exploded ? RefreshHeadline.Exploded
        : noImport ? RefreshHeadline.NoImport
        : siteAnchor == ProjectOptions.AnchorShared ? RefreshHeadline.DoneShared
        : RefreshHeadline.Done;
}

/// <summary>Why Refresh left the shown masses as they are.</summary>
public enum MassesProblem
{
    None,

    /// <summary>Computing them failed: it comes back at every Refresh, so the receipt has advice.</summary>
    Failed,

    /// <summary>Stopped by the user.</summary>
    Stopped,

    /// <summary>The context kept can't be read.</summary>
    Unreadable,
}

/// <summary>What Generate did to the Toposolid during Refresh.</summary>
public enum ToposolidOutcome
{
    /// <summary>Generate didn't succeed (cancelled or failed).</summary>
    NotDone,
    MadeAgain,
    Moved,
    Kept,
}

/// <summary>Refresh's receipt headline.</summary>
public enum RefreshHeadline
{
    Problem,

    /// <summary>No site plan: exploded.</summary>
    Exploded,

    /// <summary>No site plan: none imported.</summary>
    NoImport,

    /// <summary>Done, placed by real coordinates.</summary>
    DoneShared,

    /// <summary>Done, placed on the anchor's point.</summary>
    Done,
}
