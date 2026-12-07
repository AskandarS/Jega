namespace Jega.Core;

/// <summary>How giving the project real coordinates came out.</summary>
public enum GeoreferenceOutcome
{
    /// <summary>The shared coordinates are the site's now.</summary>
    Georeferenced,

    /// <summary>No sign of Revit's angle put the project's north right: nothing changed.</summary>
    Failed,

    /// <summary>Coordinates of another system (System 34, a surveyor's), left alone.</summary>
    OtherSystem,
}

/// <summary>A georeferencing's outcome beside the user's line for it, so the outcome is never read back from the text
/// (which is in whichever language was spoken then).</summary>
public sealed record Georeferencing(GeoreferenceOutcome Outcome, string Text)
{
    /// <summary>Failed or another system: the user must act, so a problem in the receipt rather than a note.</summary>
    public bool IsProblem => Outcome != GeoreferenceOutcome.Georeferenced;
}
