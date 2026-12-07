namespace Jega.Core;

/// <summary>What Context Buildings does at a click, decided on values; Revit reads, fetches, builds and says it.</summary>
public static class ContextToggle
{
    /// <summary>Shown masses go at a click; Shift+click ($fetchAgain) fetches again, for when the load's height model
    /// didn't reach far enough. Otherwise from the context kept, read first.</summary>
    public static ContextStep Of(bool shown, bool fetchAgain) =>
        shown && !fetchAgain ? ContextStep.Off : fetchAgain ? ContextStep.Fetch : ContextStep.Stored;

    /// <summary>Switching on from the context kept is quiet; a fetch, or outlines Revit refused, get a receipt.</summary>
    public static bool Says(bool fetched, int refused) => fetched || refused > 0;

    /// <summary>The lot's own buildings among the $own, by the setting.</summary>
    public static OwnBuildings Own(int own, bool includesLot) =>
        own == 0 ? OwnBuildings.None : includesLot ? OwnBuildings.Included : OwnBuildings.LeftOut;
}

/// <summary>What a click on Context Buildings does.</summary>
public enum ContextStep
{
    /// <summary>The masses go; the context kept stays.</summary>
    Off,

    /// <summary>From the context kept: one that can't be read is reported, never fetched over; none kept is fetched.</summary>
    Stored,

    /// <summary>Fetched again.</summary>
    Fetch,
}

/// <summary>The lot's own buildings in the context: none, built with the rest, or left out.</summary>
public enum OwnBuildings
{
    None,
    Included,
    LeftOut,
}
