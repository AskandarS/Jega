namespace Jega.Core;

/// <summary>Why the site plan couldn't be drawn again at Settings' OK, as the receipt says it.</summary>
public enum RedrawFault
{
    /// <summary>The DXF couldn't be written to the temp folder (as Load from Address says it).</summary>
    TempFolder,

    /// <summary>What the model keeps of the site can't be read (StoredDataException, whose message says why).</summary>
    StoredData,

    /// <summary>Anything else: Revit's import refused it.</summary>
    Revit,
}

/// <summary>The redraw's failure at Settings' OK, by the exception the redraw threw (logged, never shown).</summary>
public static class RedrawFaults
{
    public static RedrawFault Of(Exception e) => e switch
    {
        IOException or UnauthorizedAccessException => RedrawFault.TempFolder,
        FormatException => RedrawFault.StoredData,
        _ => RedrawFault.Revit,
    };
}
