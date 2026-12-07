using System.Globalization;
using System.Runtime.CompilerServices;

namespace Jega.Core;

/// <summary>A log message written $"…{x}…" (Log.Info, Warn, Error, Text): its numbers as the log writes its fields,
/// invariant and never "-0", not the user's "20,215°".</summary>
[InterpolatedStringHandler]
public ref struct LogText
{
    private DefaultInterpolatedStringHandler _text;

    public LogText(int literalLength, int formattedCount) =>
        _text = new DefaultInterpolatedStringHandler(literalLength, formattedCount, CultureInfo.InvariantCulture);

    public void AppendLiteral(string value) => _text.AppendLiteral(value);

    public void AppendFormatted<T>(T value) => AppendFormatted(value, 0, null);

    public void AppendFormatted<T>(T value, string? format) => AppendFormatted(value, 0, format);

    public void AppendFormatted<T>(T value, int alignment) => AppendFormatted(value, alignment, null);

    // Every number one way, with or without a width: no float or {x,6} gets "-0" past it.
    public void AppendFormatted<T>(T value, int alignment, string? format)
    {
        var number = value switch
        {
            double d => d.ToString(format, CultureInfo.InvariantCulture),
            float f => f.ToString(format, CultureInfo.InvariantCulture),
            decimal m => m.ToString(format, CultureInfo.InvariantCulture),
            _ => null,
        };
        if (number is null)
        {
            _text.AppendFormatted(value, alignment, format);
        }
        else
        {
            _text.AppendFormatted(Log.Unsigned(number), alignment);
        }
    }

    public void AppendFormatted(string? value) => _text.AppendFormatted(value);

    /// <summary>The message, once: the handler is empty after.</summary>
    public string Text() => _text.ToStringAndClear();
}
