using System.Globalization;

namespace Jega.Core;

/// <summary>A text with its {0}, {1} … filled in, Core's and Jega.Revit's (there by a global using).</summary>
public static class Texts
{
    /// <summary>Numbers as the language shows them (Language.Current): a comma in Danish. What is stored stays invariant.</summary>
    public static CultureInfo Numbers => Language.Current;

    public static string Fill(string text, params object?[] args) => string.Format(Numbers, text, args);
}
