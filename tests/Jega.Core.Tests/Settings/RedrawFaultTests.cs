using Jega.Core;

namespace Jega.Core.Tests;

// What a failed redraw at Settings' OK is said as: the user is told what to check, never .NET's own text.
public class RedrawFaultTests
{
    [Fact]
    public void The_temp_folder_is_said_as_load_from_address_says_it()
    {
        Assert.Equal(RedrawFault.TempFolder, RedrawFaults.Of(new IOException("Cannot create 'C:\\Users\\x\\Temp\\Jega' because a file or directory with the same name already exists.")));
        Assert.Equal(RedrawFault.TempFolder, RedrawFaults.Of(new UnauthorizedAccessException()));
        Assert.Equal(RedrawFault.TempFolder, RedrawFaults.Of(new DirectoryNotFoundException()));
    }

    [Fact]
    public void What_the_model_keeps_unreadable_is_its_own()
    {
        Assert.Equal(RedrawFault.StoredData, RedrawFaults.Of(new StoredDataException("The surroundings can't be read.")));
        Assert.Equal(RedrawFault.StoredData, RedrawFaults.Of(new FormatException()));
    }

    // Revit's own exceptions aren't System's (Autodesk.Revit.Exceptions): whatever else stopped the import.
    [Fact]
    public void Anything_else_is_revit_s_import()
    {
        Assert.Equal(RedrawFault.Revit, RedrawFaults.Of(new InvalidOperationException()));
        Assert.Equal(RedrawFault.Revit, RedrawFaults.Of(new Exception()));
    }
}
