using System.Reflection;
using Jega.Revit.Resources;
using static Jega.Revit.Ui;

namespace Jega.Revit;

// In About's footer, so an old build in Revit, or a tester's version, is seen at once. The copy of the project only
// in a Debug build (the .csproj writes it): a release never carries the build machine's folders.
internal static class BuildInfo
{
    public static string Text => Meta("SourceDir") is { } dir
        ? Fill(Strings.About_BuiltFrom, Core.Build.Version, Meta("BuildTime") ?? "?", dir)
        : Fill(Strings.About_Built, Core.Build.Version, Meta("BuildTime") ?? "?");

    private static string? Meta(string key) =>
        typeof(BuildInfo).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(a => a.Key == key)?.Value;
}
