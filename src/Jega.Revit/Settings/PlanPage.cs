using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using Jega.Core;
using Jega.Revit.Resources;
using static Jega.Revit.Fields;
using static Jega.Revit.Ui;
using ComboBox = System.Windows.Controls.ComboBox;
using TextBox = System.Windows.Controls.TextBox;

namespace Jega.Revit;

internal sealed class PlanPage
{
    private readonly TextBox _thickness = Field(), _interior = Field(), _edge = Field(), _maxPoints = Field();
    private readonly TextBox _margin = Field(), _setback = Field();
    private readonly ComboBox _levelAt = Choice(TerrainPointTexts.Choices);
    private readonly CheckBox _import = new() { Content = Wrapped(Strings.Plan_Import) };
    private readonly CheckBox _viewOnly = new() { Content = Wrapped(Strings.Plan_ViewOnly) };
    private readonly CheckBox _paperStraight = new() { Content = Wrapped(Strings.Plan_PaperStraight) };
    private readonly CheckBox _contextLot = new() { Content = Wrapped(Strings.Plan_ContextLot) };
    private readonly ComboBox _siteplanLevel;
    private readonly string _startLevel;
    // Untouched, OK keeps the stored level even when it is gone (SiteplanView.Read).
    private bool _levelTouched;

    public StackPanel Panel { get; }

    public PlanPage(ProjectOptions options, IReadOnlyList<LevelChoice> levels)
    {
        _startLevel = options.SiteplanLevel;
        (string, string)[] gone = SiteplanView.Gone(_startLevel, levels) ? [(_startLevel, Strings.Plan_LevelGone)] : [];
        _siteplanLevel = Choices([("", Strings.Plan_LevelActive), .. gone, .. levels.Select(l => (l.Id, l.Name))]);
        Pick(_siteplanLevel, _startLevel);
        _siteplanLevel.SelectionChanged += (_, _) => _levelTouched = true;
        var page = Page(Strings.Plan_About);
        page.Children.Add(Section(Strings.Plan_SitePlan, first: true));
        _import.IsChecked = options.ImportSiteplan;
        page.Children.Add(WithHelp(_import, Strings.Plan_ImportNote));
        _viewOnly.IsChecked = options.ImportViewOnly;
        _viewOnly.Margin = new Thickness(0, 6, 0, 0);
        // Off, the import is no longer view-specific, so it can stand on its plan's level (SiteplanImport.OnLevel).
        var viewOnly = WithHelp(_viewOnly, Strings.Plan_ViewOnlyNote);
        // The paper straight in its view, only the map turning; or the whole plan turned as one.
        _paperStraight.IsChecked = options.SiteplanPaperStraight;
        _paperStraight.Margin = new Thickness(0, 4, 0, 0);
        var paper = WithHelp(_paperStraight, Strings.Plan_PaperStraightNote);
        _viewOnly.IsEnabled = _paperStraight.IsEnabled = _siteplanLevel.IsEnabled = _import.IsChecked == true;
        _import.Checked += (_, _) => _viewOnly.IsEnabled = _paperStraight.IsEnabled = _siteplanLevel.IsEnabled = true;
        _import.Unchecked += (_, _) => _viewOnly.IsEnabled = _paperStraight.IsEnabled = _siteplanLevel.IsEnabled = false;
        page.Children.Add(UnderBox(Row(Strings.Plan_Level, _siteplanLevel, null), viewOnly, paper));
        _margin.Text = options.SiteplanMarginM.ToString(Numbers);
        page.Children.Add(Row(Strings.Plan_Margin, _margin, Strings.Plan_MarginUnit));
        _setback.Text = options.SetbackM.ToString(Numbers);
        page.Children.Add(Row(Strings.Plan_Setback, _setback, Strings.Plan_SetbackUnit));
        // What the plan shows is switched with Revit's own Visibility/Graphics (each kind on its own DXF layer).

        page.Children.Add(Section(Strings.Plan_Toposolid));
        _thickness.Text = options.ToposolidThicknessMm.ToString(CultureInfo.InvariantCulture);
        page.Children.Add(Row(Strings.Plan_Thickness, _thickness, Strings.Plan_ThicknessUnit));
        // Where Generate Terrain puts its "Terrain" level: about the Toposolid, not Revit's 0 (the Elevations tab).
        Select(_levelAt, options.TerrainLevelAt);
        page.Children.Add(Row(Strings.Plan_TerrainLevelAt, _levelAt, null));
        page.Children.Add(Note(Strings.Plan_TerrainLevelNote));

        // The lot's buildings are already fetched: OK's Refresh just makes the masses again.
        page.Children.Add(Section(Strings.Plan_Context));
        _contextLot.IsChecked = options.ContextIncludesLot;
        page.Children.Add(WithHelp(_contextLot, Strings.Plan_ContextLotNote));

        // Point spacing in mm.
        _interior.Text = options.InteriorStepMm.ToString(CultureInfo.InvariantCulture);
        _edge.Text = options.EdgeStepMm.ToString(CultureInfo.InvariantCulture);
        _maxPoints.Text = options.MaxToposolidPoints.ToString(CultureInfo.InvariantCulture);
        var advanced = new StackPanel();
        advanced.Children.Add(Row(Strings.Plan_SpacingInside, _interior, Strings.Plan_SpacingInsideUnit, top: 6));
        advanced.Children.Add(Row(Strings.Plan_SpacingEdge, _edge, Strings.Plan_SpacingEdgeUnit));
        advanced.Children.Add(Row(Strings.Plan_MaxPoints, _maxPoints, Strings.Plan_MaxPointsUnit));
        page.Children.Add(new Expander { Header = Strings.Settings_Advanced, Content = advanced, Margin = new Thickness(0, 10, 0, 0) });
        Panel = page;
    }

    // One line per switch: its note behind a "?" as on the Elevations tab, so the page stays short.
    private static StackPanel WithHelp(CheckBox box, string note)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = box.Margin };
        box.Margin = new Thickness(0);
        row.Children.Add(box);
        row.Children.Add(Help(note));
        return row;
    }

    public ProjectOptions Read(ProjectOptions options, List<string> problems) => options with
    {
        TerrainLevelAt = Value(_levelAt),
        ImportSiteplan = _import.IsChecked == true,
        ImportViewOnly = _viewOnly.IsChecked == true,
        SiteplanLevel = SiteplanView.Read(_startLevel, _siteplanLevel.SelectedItem is null ? null : Value(_siteplanLevel), _levelTouched),
        SiteplanPaperStraight = _paperStraight.IsChecked == true,
        ContextIncludesLot = _contextLot.IsChecked == true,
        SiteplanMarginM = Number(_margin, Strings.Plan_Margin, problems),
        SetbackM = Number(_setback, Strings.Plan_Setback, problems),
        ToposolidThicknessMm = Int(_thickness, Strings.Plan_Thickness, problems),
        InteriorStepMm = Int(_interior, Strings.Plan_SpacingInside, problems),
        EdgeStepMm = Int(_edge, Strings.Plan_SpacingEdge, problems),
        MaxToposolidPoints = Int(_maxPoints, Strings.Plan_MaxPoints, problems),
    };
}
