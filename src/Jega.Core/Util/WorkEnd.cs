namespace Jega.Core;

/// <summary>How work run off Revit's thread ended: a failure is said apart from a cancel, as running it again won't
/// help.</summary>
public enum WorkEnd
{
    Done,
    Cancelled,
    Failed,
}

public static class WorkEnds
{
    /// <summary>$thrown: what the work threw, null for nothing; $cancelled: the user cancelled it. A cancel the user
    /// didn't ask for (a timeout) is a failure.</summary>
    public static WorkEnd Of(Exception? thrown, bool cancelled) =>
        cancelled ? WorkEnd.Cancelled : thrown is null ? WorkEnd.Done : WorkEnd.Failed;
}
