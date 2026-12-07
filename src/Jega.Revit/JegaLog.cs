using System.IO;
using System.Text;

namespace Jega.Revit;

// %APPDATA%\Jega\jega.log, where Core.Log's lines go, each file headed by a session line with the Jega and Revit that
// wrote it. Over 1 MB it becomes jega.old.log and a new one starts. Never fails itself.
internal static class JegaLog
{
    public static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Jega");

    public static readonly string LogFile = Path.Combine(Folder, "jega.log");

    // Revit's version and build, set by App at startup.
    public static string Revit { get; set; } = "";

    private const long MaxBytes = 1024 * 1024;

    // One writer at a time: Grunden's facts are fetched on worker threads, side by side, and two appends at once (or an
    // append during the move to jega.old.log) lose a line.
    private static readonly object Gate = new();

    private static bool _started;

    // A catch that logs a failure as one does it here (an outermost net: Core.Log.Escaped). Revit refusing what was asked
    // is one line. Not a deleted element, a change outside a transaction or an updater's forbidden call: those only
    // Jega's own code causes, so Core.Log.Caught gives them the stack, as anything it doesn't know.
    public static void Caught(string where, Exception e)
    {
        if (e is Autodesk.Revit.Exceptions.InvalidOperationException
                and not (Autodesk.Revit.Exceptions.InvalidObjectException or Autodesk.Revit.Exceptions.ModificationOutsideTransactionException
                    or Autodesk.Revit.Exceptions.ForbiddenForDynamicUpdateException)
            or Autodesk.Revit.Exceptions.IOException or Autodesk.Revit.Exceptions.OperationCanceledException)
        {
            Core.Log.Error("failed", ("where", where), ("type", e.GetType().Name), ("why", e.Message));
        }
        else
        {
            Core.Log.Caught(where, e);
        }
    }

    // Core.Log.To: one line, logfmt and blanked already.
    public static void Append(string line)
    {
        lock (Gate)
        {
            try
            {
                var log = LogFile;
                Directory.CreateDirectory(Folder);
                if (new FileInfo(log) is { Exists: true, Length: > MaxBytes })
                {
                    File.Move(log, Path.Combine(Folder, "jega.old.log"), overwrite: true);
                    _started = false;
                }
                // Shared, so a second Revit appending at the same moment doesn't lose its line.
                using var file = new FileStream(log, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
                using var writer = new StreamWriter(file, new UTF8Encoding(false));
                // A new file says it again, so neither file is without the Jega and Revit that wrote it.
                if (!_started)
                {
                    writer.Write(Core.Log.Line("info", "session", ("jega", Core.Build.Version), ("revit", Revit)) + "\n");
                    _started = true;
                }
                writer.Write(line + "\n");
            }
            catch (Exception)
            {
                // The log must never be why something fails: the line is lost.
            }
        }
    }
}
