using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Jega.Core;

/// <summary>What happened, one logfmt line per event: time, level, msg, then the fields
/// (time=… level=warn msg="part missing" part=roads why="…"), to Log.To. Never the key, the token or the address field's text.</summary>
public static partial class Log
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>Where the lines go: Revit points it at jega.log at startup; null, nowhere. Must not throw.</summary>
    public static Action<string>? To { get; set; }

    // A test hears its own lines, not those of the tests running beside it.
    private static readonly AsyncLocal<Action<string>?> Heard = new();

    // The op this flow runs in: flows into its tasks, awaits and Parallel loops, never out to its caller.
    private static readonly AsyncLocal<string?> CurrentOp = new();

    // What Once has said in this op; outside any op, in this session.
    private static readonly AsyncLocal<HashSet<string>?> SaidInOp = new();
    private static readonly HashSet<string> SaidOutside = [];

    /// <summary>Until disposed, every line from this flow and its tasks carries op=&lt;6 hex&gt;/$name, so one run of a
    /// command can be told from the next. Inside another op: the outer one's id stays.</summary>
    public static IDisposable Op(string name)
    {
        if (CurrentOp.Value is not null)
        {
            return new Restore(() => { });
        }
        CurrentOp.Value = $"{Random.Shared.Next(0x1000000):x6}/{name}";
        SaidInOp.Value = [];
        return new Restore(() =>
        {
            CurrentOp.Value = null;
            SaidInOp.Value = null;
        });
    }

    /// <summary>True the first time $key is asked in this op (outside any op: in this session), so what every read
    /// finds again (a part the model can't read) is said once.</summary>
    public static bool Once(string key)
    {
        var said = SaidInOp.Value ?? SaidOutside;
        lock (said)
        {
            return said.Add(key);
        }
    }

    /// <summary>Runs $work as the step $name and logs one line as it ends: step=… ms=… and its sizes ($fields, then
    /// LogStep.Add); thrown through, failed=true with the reason (cancelled=true for a cancel), and thrown on unchanged.</summary>
    public static T Step<T>(string name, Func<LogStep, T> work, params (string Key, object? Value)[] fields)
    {
        var step = new LogStep(fields);
        T result;
        try
        {
            result = work(step);
        }
        catch (Exception e)
        {
            step.End(name, e);
            throw;
        }
        step.End(name, null);
        return result;
    }

    /// <summary>Step for work without a result.</summary>
    public static void Step(string name, Action<LogStep> work, params (string Key, object? Value)[] fields) =>
        Step(name, step =>
        {
            work(step);
            return true;
        }, fields);

    /// <summary>Step for async work, timed until its task ends. Its own name: a lambda that only throws would otherwise
    /// be taken as async, its exception lost in a task no one awaits.</summary>
    public static async Task<T> StepAsync<T>(string name, Func<LogStep, Task<T>> work, params (string Key, object? Value)[] fields)
    {
        var step = new LogStep(fields);
        T result;
        try
        {
            result = await work(step);
        }
        catch (Exception e)
        {
            step.End(name, e);
            throw;
        }
        step.End(name, null);
        return result;
    }

    /// <summary>StepAsync for async work without a result.</summary>
    public static Task StepAsync(string name, Func<LogStep, Task> work, params (string Key, object? Value)[] fields) =>
        StepAsync(name, async step =>
        {
            await work(step);
            return true;
        }, fields);

    /// <summary>What went as it should, as a trace (each call to a service).</summary>
    public static void Info(string message, params (string Key, object? Value)[] fields) => Write("info", message, fields);

    /// <summary>Info written $"…{x}…": its numbers invariant and never "-0", as the fields', whatever the machine's
    /// language (LogText).</summary>
    public static void Info(LogText message, params (string Key, object? Value)[] fields) => Write("info", message.Text(), fields);

    /// <summary>A piece of a LogText message, written as it writes it.</summary>
    public static string Text(LogText text) => text.Text();

    /// <summary>What Jega went on without (a part of the site it couldn't fetch).</summary>
    public static void Warn(string message, params (string Key, object? Value)[] fields) => Write("warn", message, fields);

    /// <summary>Warn written $"…{x}…", its numbers as Info's.</summary>
    public static void Warn(LogText message, params (string Key, object? Value)[] fields) => Write("warn", message.Text(), fields);

    /// <summary>What stopped what the user asked for.</summary>
    public static void Error(string message, params (string Key, object? Value)[] fields) => Write("error", message, fields);

    /// <summary>Error written $"…{x}…", its numbers as Info's.</summary>
    public static void Error(LogText message, params (string Key, object? Value)[] fields) => Write("error", message.Text(), fields);

    /// <summary>A failure Jega didn't foresee, caught at $where and not thrown on: its type, message and stack trace,
    /// all on one line.</summary>
    public static void Fault(string where, Exception e) => Guarded(() =>
        Error("fault", ("where", where), ("type", e.GetType().FullName), ("why", e.Message), ("stack", Stack(e.StackTrace)),
            ("inner", Stack(e.InnerException?.ToString()))));

    // Exception.Data's entry for the key SaidOnceAs gives a failure.
    private const string OnceKey = "Jega.Log.Once";

    /// <summary>$e, said by Caught only if $key is new in this op (Once): a failure that every read finds again, and
    /// that a reader going on without it says under the same key.</summary>
    public static T SaidOnceAs<T>(T e, string key) where T : Exception
    {
        e.Data[OnceKey] = key;
        return e;
    }

    /// <summary>Caught at $where and gone on from: a service's, a terrain file's or a stored part's failure one line,
    /// anything else a Fault. SaidOnceAs: only the first time.</summary>
    public static void Caught(string where, Exception e) => Guarded(() =>
    {
        if (e.Data[OnceKey] is string key && !Once(key))
        {
            return;
        }
        switch (e)
        {
            case FetchException f:
                Error("failed", [("where", where), .. Fields(f)]);
                break;
            case TerrainGridException or ContextException or StoredDataException:
                Error("failed", ("where", where), ("why", e.Message));
                break;
            default:
                Fault(where, e);
                break;
        }
    });

    /// <summary>Caught at an outermost net (a command's, an event's): what no catch below took is a Fault, known or not, as
    /// only its stack says where. SaidOnceAs and said already: one line, so the log still shows what stopped.</summary>
    public static void Escaped(string where, Exception e) => Guarded(() =>
    {
        if (e.Data[OnceKey] is string key && !Once(key))
        {
            Error("failed", ("where", where), ("type", e.GetType().FullName), ("why", e.Message), ("once", key));
            return;
        }
        Fault(where, e);
    });

    // A part Jega went on without because its service failed: said once, where it is swallowed.
    internal static void PartMissing(string part, FetchException e) => Warn("part missing", [("part", part), .. Fields(e)]);

    // A service's failure on a line: why ($why, else its message), and what the service said.
    internal static (string Key, object? Value)[] Fields(FetchException e, string? why = null) =>
        [("why", why ?? e.Message), ("what", e.What), ("status", e.Status), ("noAnswer", e.NoAnswer), ("detail", e.Detail)];

    private static string? Stack(string? trace) => trace?.Replace("\r\n", "\n").TrimEnd();

    // An exception's own Message or StackTrace can throw too; the log must never be why something fails.
    private static void Guarded(Action write)
    {
        try
        {
            write();
        }
        catch (Exception)
        {
        }
    }

    // Until disposed, this flow's lines (and its tasks') go to $to instead of Log.To.
    internal static IDisposable Capture(Action<string> to)
    {
        var before = Heard.Value;
        Heard.Value = to;
        return new Restore(() => Heard.Value = before);
    }

    private sealed class Restore(Action undo) : IDisposable
    {
        public void Dispose() => undo();
    }

    private static void Write(string level, string message, (string Key, object? Value)[] fields)
    {
        if ((Heard.Value ?? To) is not { } to)
        {
            return;
        }
        try
        {
            to(Line(DateTime.UtcNow, level, message, fields.Prepend(("op", (object?)CurrentOp.Value))));
        }
        catch (Exception)
        {
            // The log must never be why something fails: a value whose text can't be had loses the line.
        }
    }

    /// <summary>A line as the log writes it, stamped now: for a writer that heads its own file with one (jega.log's
    /// session line).</summary>
    public static string Line(string level, string message, params (string Key, object? Value)[] fields) =>
        Line(DateTime.UtcNow, level, message, fields);

    internal static string Line(DateTime utc, string level, string message, IEnumerable<(string Key, object? Value)> fields)
    {
        var line = new StringBuilder();
        line.Append("time=").Append(utc.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", Inv));
        line.Append(" level=").Append(level);
        line.Append(" msg=").Append(Quoted(message));
        // A field without a value (no status: no answer) is left out, so a line says only what is known.
        foreach (var (key, value) in fields.Where(f => f.Value is not null))
        {
            line.Append(' ').Append(key).Append('=').Append(SecretField().IsMatch(key) ? "***" : Quoted(FieldText(value!)));
        }
        return Blank(line.ToString());
    }

    private static string FieldText(object value) => value switch
    {
        bool b => b ? "true" : "false",
        double d => Number(d),
        float f => Number(f),
        IFormattable f => f.ToString(null, Inv),
        _ => value.ToString() ?? "",
    };

    /// <summary>$value as the log writes a number (invariant, $format), never "-0": what rounds to 0 is 0, as a hair
    /// west of 0 reads as a sign that means something.</summary>
    public static string Number(double value, string? format = null) => Unsigned(value.ToString(format, Inv));

    // A number written invariant, "-0" made 0.
    internal static string Unsigned(string s) => s.Length > 1 && s[0] == '-' && s.Skip(1).All(c => c is '0' or '.') ? s[1..] : s;

    // Bare while it reads back as one value; else in quotes, with \ and " escaped and a line break as \n.
    private static string Quoted(string value) =>
        value.Length > 0 && value.All(c => c > ' ' && c != '"' && c != '=' && c != '\\')
            ? value
            : "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n").Replace("\r", "\\r").Replace("\t", "\\t") + "\"";

    // Datafordeleren's apiKey and Adressevælger's token ride in the URLs, and so does what is typed in the address
    // field (tekst: half words, searches never chosen; the chosen address stays in the calls that fetch it). Not past
    // a \: in a quoted value it escapes the closing quote.
    private static string Blank(string line) => SecretParam().Replace(line, "***");

    /// <summary>A step being timed (Log.Step), with the sizes it has so far.</summary>
    public sealed class LogStep
    {
        private readonly List<(string Key, object? Value)> _fields;
        private readonly Stopwatch _clock = Stopwatch.StartNew();

        internal LogStep((string Key, object? Value)[] fields) => _fields = [.. fields];

        /// <summary>A size known as the step runs (points, triangles, buildings), written on its line; from any thread.</summary>
        public void Add(string key, object? value)
        {
            lock (_fields)
            {
                _fields.Add((key, value));
            }
        }

        internal void End(string name, Exception? e) => Guarded(() =>
        {
            List<(string Key, object? Value)> fields = [("step", name), ("ms", _clock.ElapsedMilliseconds)];
            lock (_fields)
            {
                fields.AddRange(_fields);
            }
            switch (e)
            {
                case null:
                    Info("step", [.. fields]);
                    break;
                case OperationCanceledException:
                    Info("step", [.. fields, ("cancelled", true)]);
                    break;
                default:
                    Warn("step", [.. fields, ("failed", true), ("type", e.GetType().Name), ("why", e.Message)]);
                    break;
            }
        });
    }

    [GeneratedRegex(@"(?<=[?&](apikey|token|key|tekst)=)[^&\s""\\]*", RegexOptions.IgnoreCase)]
    private static partial Regex SecretParam();

    [GeneratedRegex(@"^(apikey|token|key|tekst)$", RegexOptions.IgnoreCase)]
    private static partial Regex SecretField();
}
