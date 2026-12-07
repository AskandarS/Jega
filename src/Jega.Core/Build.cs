using System.Reflection;

namespace Jega.Core;

/// <summary>This build of Jega.</summary>
public static class Build
{
    /// <summary>
    /// Its version (Directory.Build.props) without the SDK's "+commit". Stored as "writtenBy" and not read yet, so a
    /// later Jega can tell which models an earlier one wrote: that can't be added to models afterwards.
    /// </summary>
    public static string Version { get; } =
        typeof(Build).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "";

    /// <summary>Where a fault is reported: a new issue on Jega's repository. Beside the version, as the addresses that
    /// go with a release belong together.</summary>
    public const string IssuesUrl = "https://github.com/AskandarS/Jega/issues/new";
}
