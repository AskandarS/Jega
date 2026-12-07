namespace Jega.Core;

/// <summary>The choices Jega's functions use, in one place (line styles, text sizes, the site plan's layers, margins,
/// defaults): a value is changed here, not in the function. A contract with the models or a service is a constant.</summary>
public sealed record Config
{
    /// <summary>The config every function reads: the defaults, never changed while Jega runs.</summary>
    public static Config Current { get; } = new();

    public RevitLook Revit { get; init; } = new();
    public SiteplanLook Siteplan { get; init; } = new();
    public FetchSettings Fetch { get; init; } = new();
    public TerrainDefaults Terrain { get; init; } = new();
    public ContextLimits Context { get; init; } = new();

    /// <summary>The languages Settings offers: a name and a culture, which picks the texts and how numbers are shown
    /// (ARCHITECTURE §7, also what another language needs).</summary>
    public IReadOnlyList<LanguageChoice> Languages { get; init; } = [new("Dansk", "da-DK"), new("English", "en-GB")];

    /// <summary>The language of a project that hasn't chosen one.</summary>
    public string DefaultLanguage { get; init; } = "da-DK";
}

/// <summary>A language Settings offers: its name in the list, and its culture (e.g. "da-DK").</summary>
public sealed record LanguageChoice(string Name, string Culture);

/// <summary>A colour, 0–255 each.</summary>
public readonly record struct Rgb(byte R, byte G, byte B);

/// <summary>A Revit line style (a subcategory of Lines): made once with these, then the user's (Line Styles).</summary>
/// <param name="Weight">Revit's line weight number, 1–16.</param>
/// <param name="Dashed">The first line pattern called "Dash…" in the model; solid if there is none.</param>
public sealed record LineStyle(string Name, Rgb Colour, int Weight, bool Dashed);

/// <summary>What Jega makes in Revit: its line styles, text, families, types and levels.</summary>
public sealed record RevitLook
{
    /// <summary>The lot boundary's outline (Draw Lot Boundary): blue, heavy, solid.</summary>
    public LineStyle Edge { get; init; } = new("Jega Edge", new(47, 108, 216), 4, false);

    /// <summary>The two terrain line styles' names, a contract with every model: a terrain line is any line of one of
    /// them, so another name leaves every line drawn so far without its labels.</summary>
    public const string TerrainLineName = "Jega Line";

    public const string TerrainLineLevelsOnlyName = "Jega Line (elevations only)";

    /// <summary>The terrain lines with falls and HIGH / LOW: orange, medium, solid; no init, as its name is the contract.</summary>
    public LineStyle TerrainLine { get; } = new(TerrainLineName, new(217, 122, 31), 3, false);

    /// <summary>The terrain lines with only the elevations: as TerrainLine, dashed to tell them apart.</summary>
    public LineStyle TerrainLineLevelsOnly { get; } = new(TerrainLineLevelsOnlyName, new(217, 122, 31), 3, true);

    /// <summary>The terrain line labels' text type and its first size (mm on paper); the project's LabelTextMm (Settings)
    /// changes it, and the type is then named "Jega &lt;size&gt;mm".</summary>
    public string LabelTextType { get; init; } = "Jega 2mm";

    public double LabelTextMm { get; init; } = 2;

    /// <summary>The elevation cross's annotation family; its first Size (mm on paper) is the project's LevelCrossMm.</summary>
    public string CrossFamily { get; init; } = "Jega Cross";

    public double CrossMm { get; init; } = 3.5;

    /// <summary>The Toposolid's own type, and its thickness under the terrain (mm).</summary>
    public string ToposolidType { get; init; } = "Jega Terrain";

    public int ToposolidThicknessMm { get; init; } = 200;

    /// <summary>The Terrain level's name, and the one used when a level of that name is the project's own.</summary>
    public string TerrainLevel { get; init; } = "Terrain";

    public string TerrainLevelTaken { get; init; } = "Jega Terrain";

    /// <summary>The Terrain level's plan: of the first floor plan type whose name has this in it, else the first.</summary>
    public string TerrainPlanType { get; init; } = "Site";

    /// <summary>The lot edge's filled region type (Draw Lot Boundary).</summary>
    public string LotEdgeType { get; init; } = "Jega Lot Boundary";

    /// <summary>
    /// The line patterns tried, in order, for the site plan's setback line in Revit (its import shows the DXF's
    /// DASHED solid): a pattern of this name, or the first starting with it.
    /// </summary>
    public string[] SetbackPatterns { get; init; } = ["Demolished", "Dash"];
}

/// <summary>A site plan layer and its DXF colour number.</summary>
public sealed record DxfLayer(string Name, int Colour);

/// <summary>The site plan DXF: its layers, the setback line, the plot scales.</summary>
public sealed record SiteplanLook
{
    /// <summary>Each layer's DXF colour (AutoCAD's index), in this order in the file. Which must differ and which go
    /// together: ConfigTests.The_layers_colours_tell_apart_what_the_legend_does.</summary>
    public DxfLayer[] Layers { get; init; } =
    [
        new(SiteplanLayers.Neighbours, 9), new(SiteplanLayers.Buildings, 5), new(SiteplanLayers.NeighbourBuildings, 8),
        new(SiteplanLayers.RoadEdges, 3), new(SiteplanLayers.PathEdges, 94), new(SiteplanLayers.Text, 7), new(SiteplanLayers.AddressPoint, 1),
        new(SiteplanLayers.Origin, 6), new(SiteplanLayers.Frame, 7), new(SiteplanLayers.Lengths, 1), new(SiteplanLayers.Setback, 6), new(SiteplanLayers.Levels, 30),
        new(SiteplanLayers.RoofLevels, 5), new(SiteplanLayers.Water, 4), new(SiteplanLayers.Manholes, 150), new(SiteplanLayers.Gullies, 92),
        new(SiteplanLayers.HouseNumbers, 8), new(SiteplanLayers.StreetNames, 7), new(SiteplanLayers.Trees, 84), new(SiteplanLayers.Hedges, 42),
        new(SiteplanLayers.BuildingNumbers, 5), new(SiteplanLayers.Lot, 1),
    ];

    /// <summary>The layers a project leaves out until Settings > Layers shows them: the house numbers, which stand only
    /// on the buildings with an address of their own and read as building numbers.</summary>
    public string[] HiddenLayers { get; init; } = [SiteplanLayers.HouseNumbers];

    /// <summary>The plan shows the lot plus this much on every side, m (the project's own is in Settings).</summary>
    public double MarginM { get; init; } = 10.0;

    /// <summary>The dashed line this far inside the lot, m (BR18's 2.5 m); 0 = none (the project's own is in Settings).</summary>
    public double SetbackM { get; init; } = 2.5;

    /// <summary>A building on the lot smaller than this gets no roof level (sheds, carports, bin stores), m² (the
    /// project's own is in Settings > Layers).</summary>
    public double RoofMinAreaM2 { get; init; } = 25.0;

    /// <summary>The setback line's dash and gap on paper, mm, at the plot scale.</summary>
    public double SetbackDashMm { get; init; } = 3.0;

    public double SetbackGapMm { get; init; } = 1.5;

    /// <summary>The plot scales to choose from: the smallest where the frame (lot + margin) fits A3.</summary>
    public int[] Scales { get; init; } = [100, 200, 500, 1000, 2000, 5000];
}

/// <summary>How much is fetched round the lot.</summary>
public sealed record FetchSettings
{
    /// <summary>The terrain CSV: the lot plus this, m.</summary>
    public double TerrainMarginM { get; init; } = 5.0;

    /// <summary>
    /// The lots, buildings and road edges, this far round the lot (m), whatever the site plan shows: kept in the model,
    /// so Settings can show any area up to it without fetching again.
    /// </summary>
    public double SurroundingsMarginM { get; init; } = 50.0;

    /// <summary>The context's buildings: the lot plus this, m.</summary>
    public double ContextMarginM { get; init; } = 40.0;

    /// <summary>A context building lower than this above the ground is left out (a terrace, a ruin, noise), m.</summary>
    public double ContextMinHeightM { get; init; } = 1.5;

    /// <summary>The eaves are read from the roof's cells this close to the outline, m: GeoDanmark's outline is the roof's edge.</summary>
    public double EaveBandM { get; init; } = 1.0;

    /// <summary>
    /// A context building's roof is read from the surface's cells at least this far inside the outline, m: a cell
    /// nearer is half roof, half ground.
    /// </summary>
    public double RoofEdgeM { get; init; } = 0.5;

    /// <summary>The context buildings get their measured roofs (BuildingMesh.Read); false: flat at their tops, as boxes.</summary>
    public bool ContextRoofs { get; init; } = true;

    /// <summary>The terrain grids a large lot can choose from, m (the service resamples).</summary>
    public double[] Cells { get; init; } = [0.4, 0.8, 1.2, 1.6, 2.0];

    /// <summary>Calls at a time for a terrain in several parts.</summary>
    public int ParallelParts { get; init; } = 4;

    /// <summary>
    /// The most terrain points fetched (about 1,730 × 1,730): the 0.4 m grid up to about 680 m. A larger lot gets a
    /// coarser grid, or none.
    /// </summary>
    // Not the bytes in the model but the time and memory: the grid is read on every terrain line edit, and Generate
    // Terrain holds every node inside the lot as a candidate for Tin.
    public long MaxPoints { get; init; } = 3_000_000;
}

/// <summary>The terrain's defaults (the project's own are in Settings).</summary>
public sealed record TerrainDefaults
{
    /// <summary>The Toposolid's points inside the lot, mm apart (on the 0.4 m grid).</summary>
    // Every node: the terrain lines read every node, so Tin must measure them all to keep within its tolerance.
    public int InteriorStepMm { get; init; } = 400;

    /// <summary>The Toposolid's points along the outline, at most this far apart, mm (and at every corner).</summary>
    public int EdgeStepMm { get; init; } = 400;

    /// <summary>The most points sent to a Toposolid, edge and inside, a limit on time: Revit is slower the more. The edge
    /// is sent whole even over it; the nodes inside then fit what is left (Tin).</summary>
    public int MaxToposolidPoints { get; init; } = 20_000;

    /// <summary>The most points handed to Revit's Toposolid.Create, the edge's first; the rest are added after it
    /// (ToposolidPoints): over about 10,000 Create thins them out, edge points too.</summary>
    public int MaxCreatePoints { get; init; } = 9_000;
}

/// <summary>The most triangles the context buildings' masses get: a roof measured every 0.4 m is about two per cell,
/// and Revit takes minutes over a few hundred thousand.</summary>
public sealed record ContextLimits
{
    /// <summary>One building's: above it its roof is read on a coarser grid, or it is a flat box.</summary>
    public int MaxTrianglesPerBuilding { get; init; } = 20_000;

    /// <summary>All of them: above it the largest are flat boxes first.</summary>
    public int MaxTriangles { get; init; } = 400_000;
}
