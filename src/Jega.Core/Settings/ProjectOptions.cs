using System.Text.Json;
using System.Text.Json.Serialization;
using Jega.Core.Resources;

namespace Jega.Core;

/// <summary>The project's Jega settings, kept in the model as JSON so a new one needs no change to Revit's storage
/// layout; a setting missing from the stored JSON takes its default.</summary>
public sealed record ProjectOptions
{
    /// <summary>Where the site's 0,0 goes in the model, turned to true north; the site then follows the site plan import
    /// (Placement). Shared (real ETRS89/UTM32) by default, so the first Load from Address georeferences the project.</summary>
    public string SiteAnchor { get; init; } = AnchorShared;

    public const string AnchorSurvey = "survey", AnchorBase = "base", AnchorOrigin = "origin", AnchorShared = "shared";

    public static readonly string[] SiteAnchors = [AnchorSurvey, AnchorBase, AnchorOrigin, AnchorShared];

    // Stored JSON may hold settings no longer kept (OrientFromSiteplan, ImportLeads, KeepImportOnAnchor, SiteReference,
    // the seven Show…): System.Text.Json passes them over.

    /// <summary>Where Generate Terrain puts the "Terrain" level (LotTerrain.LevelAt); the lowest is where the Toposolid
    /// starts.</summary>
    public string TerrainLevelAt { get; init; } = LevelLowest;

    public const string LevelLowest = "lowest", LevelHighest = "highest", LevelAverage = "average", LevelAddress = "address", LevelHouse = "house";

    public static readonly string[] TerrainLevels = [LevelLowest, LevelHighest, LevelAverage, LevelAddress, LevelHouse];

    /// <summary>The Toposolid's thickness under the terrain, mm (Jega's own type).</summary>
    public int ToposolidThicknessMm { get; init; } = Config.Current.Revit.ToposolidThicknessMm;

    /// <summary>The Toposolid's points inside the lot, mm apart (on the 0.4 m terrain grid).</summary>
    public int InteriorStepMm { get; init; } = Config.Current.Terrain.InteriorStepMm;

    /// <summary>The Toposolid's points along the lot's outline, at most this far apart, mm (and at every corner).</summary>
    public int EdgeStepMm { get; init; } = Config.Current.Terrain.EdgeStepMm;

    /// <summary>The most points sent to the Toposolid, edge and inside (LotTerrain.Compute's budget).</summary>
    public int MaxToposolidPoints { get; init; } = Config.Current.Terrain.MaxToposolidPoints;

    /// <summary>The elevation cross's width on paper, mm: the "Jega Cross" family's Size, set by Settings and when the
    /// family is loaded.</summary>
    public double LevelCrossMm { get; init; } = Config.Current.Revit.CrossMm;

    /// <summary>The terrain line labels' text height on paper, mm: their text type's Text Size, set by Settings and when
    /// the type is made.</summary>
    public double LabelTextMm { get; init; } = Config.Current.Revit.LabelTextMm;

    /// <summary>The level (UniqueId) a terrain point was put on; empty = not used. Revit 0's DVR90 is worked out from it at
    /// OK and kept as a number, so the levels don't move when the terrain is fetched again.</summary>
    public string ZeroLevel { get; init; } = "";

    /// <summary>With ZeroLevel: which point of the terrain is on it, as TerrainLevelAt (LotTerrain.LevelAt).</summary>
    public string ZeroTerrainAt { get; init; } = LevelLowest;

    /// <summary>The DVR90 of Revit's 0, mm, when kept here: with Manual georeference, or with links if the user keeps it in
    /// Jega. Null (the default) = in the Survey Point's elevation (Dvr90.AtRevitZero).</summary>
    public double? FloorDvr90Mm { get; init; }

    /// <summary>The DVR90 of Revit's 0 that puts terrain at $terrainMm (DVR90) on a level $levelMm above Revit's 0.</summary>
    public static double Dvr90OnLevel(double terrainMm, double levelMm) => terrainMm - levelMm;

    // Settings, the receipts and SettingsChange must agree on when a project is relative.
    private const double LevelMm = 1;

    /// <summary>Absolute levels: $dvr90Mm, the DVR90 of Revit's 0, is 0 within 1 mm.</summary>
    public static bool IsAbsolute(double dvr90Mm) => Math.Abs(dvr90Mm) < LevelMm;

    /// <summary>The same DVR90 for Revit's 0, within 1 mm.</summary>
    public static bool SameLevel(double aMm, double bMm) => Math.Abs(aMm - bMm) < LevelMm;

    /// <summary>The site plan shows the lot plus this much on every side, m.</summary>
    public double SiteplanMarginM { get; init; } = Config.Current.Siteplan.MarginM;

    /// <summary>The dashed line this far inside the lot, m (BR18's 2.5 m); 0 = none.</summary>
    public double SetbackM { get; init; } = Config.Current.Siteplan.SetbackM;

    /// <summary>Context makes the buildings on the lot itself too (commented apart); off, only those around it, as the
    /// existing house is usually modelled by hand. Fetched either way: switching needs no new fetch.</summary>
    public bool ContextIncludesLot { get; init; }

    /// <summary>Jega's language for this project, the drawing's numbers too. In the project, not on the PC, so a shared
    /// model's labels don't change language with whoever edits a line.</summary>
    public string Language { get; init; } = Config.Current.DefaultLanguage;

    /// <summary>Load from Address imports the site plan DXF; off, nothing is imported (Export writes the DXF).</summary>
    public bool ImportSiteplan { get; init; } = true;

    /// <summary>The imported site plan shows in the active plan view only (Revit's "Current view only"); off, in every
    /// view, upper floors and 3D too.</summary>
    public bool ImportViewOnly { get; init; } = true;

    /// <summary>The level (UniqueId) whose floor plan the site plan is imported in (SiteplanView.For); empty = the
    /// active view.</summary>
    public string SiteplanLevel { get; init; } = "";

    /// <summary>The site plan's paper lies straight in its view and only the map turns (SiteplanRedraw.TurnFor); off, the
    /// whole plan turns on import, aslant in a turned Project North view. Export always writes north up.</summary>
    public bool SiteplanPaperStraight { get; init; } = true;

    /// <summary>The site plan's layers left out ("KOTER,SKELMAAL"); Config's HiddenLayers until chosen, empty = every
    /// layer. A text: a record compares a list by reference, and Settings finds a change by comparing.</summary>
    public string HiddenLayers { get; init; } = string.Join(",", Config.Current.Siteplan.HiddenLayers);

    /// <summary>HiddenLayers as names.</summary>
    [JsonIgnore]
    public IReadOnlyList<string> HiddenLayerList => HiddenLayers.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>HiddenLayers in Config's names and order, without FixedLayers, so layers stored in another form aren't
    /// taken for a change when OK is pressed untouched.</summary>
    public ProjectOptions WithLayersAsSettingsWrites() => WithHiddenLayers(HiddenLayerList);

    /// <summary>These layers hidden, written in Config's names and order without FixedLayers, whatever order they come
    /// in (the Settings window lists them in its own).</summary>
    public ProjectOptions WithHiddenLayers(IEnumerable<string> hidden)
    {
        var names = hidden.ToHashSet();
        return this with
        {
            HiddenLayers = string.Join(",", Config.Current.Siteplan.Layers.Select(l => l.Name)
                .Where(n => names.Contains(n) && !SiteplanDxf.FixedLayers.Contains(n))),
        };
    }

    /// <summary>Roof levels only on buildings of at least this many m² (Settings > Layers); 0 = on every one.</summary>
    public double RoofMinAreaM2 { get; init; } = Config.Current.Siteplan.RoofMinAreaM2;

    /// <summary>Roof levels as the ridge alone (the default: ridge over eaves is cramped in a house at 1:2000); off,
    /// the ridge over the eaves where they fit, else the ridge alone.</summary>
    public bool RoofRidgeOnly { get; init; } = true;

    /// <summary>A roof level with no clear place near its building's middle is left out; off, it goes on the middle
    /// over the other texts.</summary>
    public bool RoofSkipCrowded { get; init; } = true;

    /// <summary>The three roof level settings, for the drawing.</summary>
    [JsonIgnore]
    public SiteplanDxf.RoofLabels RoofLabels => new(RoofMinAreaM2, RoofRidgeOnly, RoofSkipCrowded);

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = false, DefaultIgnoreCondition = JsonIgnoreCondition.Never };

    /// <summary>The settings, and the Jega that wrote them ("WrittenBy", Build.Version; passed over when read).</summary>
    public string ToJson()
    {
        var json = JsonSerializer.SerializeToNode(this, Json)!.AsObject();
        json["WrittenBy"] = Build.Version;
        return json.ToJsonString(Json);
    }

    /// <summary>From the stored JSON; null, empty or unreadable gives the defaults (never fails a command).</summary>
    public static ProjectOptions FromJson(string? json) => FromJson(json, out _);

    /// <summary>As FromJson; $unreadable: settings were stored but couldn't be read, so these are the defaults.</summary>
    public static ProjectOptions FromJson(string? json, out bool unreadable)
    {
        unreadable = false;
        if (string.IsNullOrWhiteSpace(json))
        {
            return new ProjectOptions();
        }
        try
        {
            var o = JsonSerializer.Deserialize<ProjectOptions>(json, Json) ?? new ProjectOptions();
            // A setting written as null is read as null whatever its type says (System.Text.Json): its default, as when
            // missing. Numbers and switches can't be: null for one is a JsonException.
            var d = new ProjectOptions();
            return o with
            {
                SiteAnchor = o.SiteAnchor ?? d.SiteAnchor,
                TerrainLevelAt = o.TerrainLevelAt ?? d.TerrainLevelAt,
                ZeroLevel = o.ZeroLevel ?? d.ZeroLevel,
                ZeroTerrainAt = o.ZeroTerrainAt ?? d.ZeroTerrainAt,
                SiteplanLevel = o.SiteplanLevel ?? d.SiteplanLevel,
                Language = o.Language ?? d.Language,
                HiddenLayers = o.HiddenLayers ?? d.HiddenLayers,
            };
        }
        catch (JsonException)
        {
            // Not logged: handed on as $unreadable, which the caller says.
            unreadable = true;
            return new ProjectOptions();
        }
    }

    /// <summary>What's wrong with these settings, for the window; empty when they can be used.</summary>
    public IReadOnlyList<string> Problems()
    {
        var problems = new List<string>();
        // Named as the Settings window's labels, so the user finds the field.
        if (ToposolidThicknessMm is < 10 or > 5000)
        {
            problems.Add(Strings.Options_Thickness);
        }
        if (InteriorStepMm is < 400 or > 10000)
        {
            problems.Add(Strings.Options_InteriorStep);
        }
        if (EdgeStepMm is < 100 or > 10000)
        {
            problems.Add(Strings.Options_EdgeStep);
        }
        if (MaxToposolidPoints is < 1000 or > 100000)
        {
            problems.Add(Strings.Options_MaxPoints);
        }

        if (LevelCrossMm is < 0.5 or > 10)
        {
            problems.Add(Strings.Options_CrossSize);
        }
        if (LabelTextMm is < 1 or > 10)
        {
            problems.Add(Strings.Options_LabelText);
        }
        if (!TerrainLevels.Contains(ZeroTerrainAt))
        {
            problems.Add(Strings.Options_ZeroTerrainAt);
        }
        if (SiteplanMarginM is < 0 or > 100)
        {
            problems.Add(Strings.Options_Margin);
        }
        if (SetbackM is < 0 or > 20)
        {
            problems.Add(Strings.Options_Setback);
        }
        if (RoofMinAreaM2 is < 0 or > 10000)
        {
            problems.Add(Strings.Options_RoofMinArea);
        }
        if (!SiteAnchors.Contains(SiteAnchor))
        {
            problems.Add(Strings.Options_SiteAnchor);
        }
        if (!TerrainLevels.Contains(TerrainLevelAt))
        {
            problems.Add(Strings.Options_TerrainLevelAt);
        }
        // Offered at all: not Language.Of, which turns any other into the default.
        if (!Config.Current.Languages.Any(l => Core.Language.Same(l.Culture, Language)))
        {
            problems.Add(Texts.Fill(Strings.Options_Language, string.Join(", ", Config.Current.Languages.Select(l => l.Name))));
        }
        return problems;
    }
}
