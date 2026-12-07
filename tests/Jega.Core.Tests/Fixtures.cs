using System.Globalization;
using System.Runtime.CompilerServices;
using Jega.Core;

namespace Jega.Core.Tests;

// Made-up features the site plan tests draw (UTM32, m), and the golden files they are compared with.
internal static class Fixtures
{
    // A rectangle from its lower left corner, counter-clockwise and closed.
    public static List<PointM> Rect(double x1, double y1, double x2, double y2) =>
        [new(x1, y1), new(x2, y1), new(x2, y2), new(x1, y2), new(x1, y1)];

    // A parcel as Matriklen gives it: its number and registered area.
    public static Feature Lot(string number, double area, List<PointM> ring) =>
        new([ring], new() { ["matrikelnummer"] = number, ["registreretAreal"] = area.ToString(CultureInfo.InvariantCulture) });

    // A file of the test data, as the build copies it next to the tests.
    public static string DataPath(string name) => Path.Combine(AppContext.BaseDirectory, "Data", name);

    public static string DataText(string name) => File.ReadAllText(DataPath(name));

    // A site as the model keeps it, from the test data's text: each part as its bytes (StoredBytes); null: not kept.
    public static StoredSite Stored(string? surroundings, string? terrainCsv, string? context, string? facts)
    {
        static Kept? Json(string? json) => json is null ? null : new(StoredBytes.Json(json));
        return new(Json(surroundings), terrainCsv is null ? null : new(StoredBytes.Terrain(TerrainGrid.Parse(terrainCsv))), Json(context), Json(facts));
    }

    // Compares $text with Data/$name read with \n line ends, whatever git checked it out with; $text itself must have no
    // \r (it would break a DXF's code/value pairs). With JEGA_UPDATE_GOLDEN=1 saves it in the source folder's Data
    // instead. A difference is told by where it starts.
    public static void AssertGolden(string name, string text)
    {
        if (text.IndexOf('\r') is var r and >= 0)
        {
            Assert.Fail($"{name}: the code wrote a \\r at character {r}; Jega writes \\n line ends only.");
        }
        if (Environment.GetEnvironmentVariable("JEGA_UPDATE_GOLDEN") == "1")
        {
            File.WriteAllText(Path.Combine(SourceData(), name), text);
            return;
        }
        var golden = DataText(name).ReplaceLineEndings("\n");
        if (golden == text)
        {
            return;
        }
        var at = Enumerable.Range(0, Math.Min(golden.Length, text.Length)).FirstOrDefault(i => golden[i] != text[i], Math.Min(golden.Length, text.Length));
        var before = golden[..at].Split('\n')[..^1];
        // DXF is pairs of a group code and its value: the last code 8 before the difference names its layer.
        var layer = "";
        for (var i = 0; name.EndsWith(".dxf", StringComparison.Ordinal) && i + 1 < before.Length; i += 2)
        {
            layer = before[i] == "8" ? $" (layer {before[i + 1]})" : layer;
        }
        string Near(string s) => s[Math.Max(0, at - 40)..Math.Min(s.Length, at + 40)].Replace("\n", "\\n");
        Assert.Fail($"{name} differs from Data/{name} at line {before.Length + 1}{layer}: the file has \"{Near(golden)}\", the code "
            + $"\"{Near(text)}\" ({golden.Length} and {text.Length} characters). Meant? Save it again with JEGA_UPDATE_GOLDEN=1.");
    }

    // The Data folder git keeps: by this file's path, else above the build's output (a Release build maps the path to /_/).
    private static string SourceData([CallerFilePath] string here = "")
    {
        var data = Path.Combine(Path.GetDirectoryName(here) ?? "", "Data");
        if (Directory.Exists(data))
        {
            return data;
        }
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(dir.FullName, "Jega.Core.Tests.csproj")))
        {
            dir = dir.Parent ?? throw new DirectoryNotFoundException($"Jega.Core.Tests.csproj not found above {AppContext.BaseDirectory}");
        }
        return Path.Combine(dir.FullName, "Data");
    }
}
