using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Jega.Core;
using Jega.Revit.Resources;
using static Jega.Revit.Fields;
using static Jega.Revit.Ui;
using ComboBox = System.Windows.Controls.ComboBox;
using TextBox = System.Windows.Controls.TextBox;

namespace Jega.Revit;

internal sealed class LevelsPage
{
    private readonly TextBox _dvr90 = Field(), _offset = Field(), _cross = Field(), _labelText = Field();
    private readonly RadioButton _absolute = new() { Content = Wrapped(Strings.Levels_Absolute), GroupName = "levels" };
    private readonly RadioButton _relative = new() { Content = Wrapped(Strings.Levels_Relative), GroupName = "levels", Margin = new Thickness(0, 4, 0, 0) };
    private readonly RadioButton _onLevel = new() { Content = Wrapped(Strings.Levels_OnLevel), GroupName = "levels", Margin = new Thickness(0, 8, 0, 0) };
    // Only the terrain points there are, and the project's levels.
    private readonly ComboBox _zeroAt, _zeroLevel;
    private readonly LevelsChoice _choice;
    // What On level gives, and the amber line on its own (so it wraps) with "Use" under it; filled by Enable.
    private readonly TextBlock _result = new() { Foreground = Brushes.DimGray, FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(20, 2, 0, 2) };
    private readonly TextBlock _drift = new() { Foreground = Brushes.DarkOrange, FontSize = 11, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
    private readonly StackPanel _driftRow = new() { Margin = new Thickness(20, 2, 0, 2) };
    private readonly Button _use = Button("");
    private readonly Button? _fromHouse;
    // Why On level can't be chosen; null when it can.
    private readonly string? _unavailable;
    private readonly double _startDvr90Mm;
    private readonly string _startZeroAt;
    // The height set last time stays unless the user chooses again (_touched) or presses "Use" on the amber line (_applyNow).
    private bool _touched, _applyNow;

    private bool KeepOnLevel => _choice.Keeps(_touched, _applyNow);

    // What the window holds, as plain values: the rules read only these.
    private bool OnLevelChosen => _onLevel.IsChecked == true;
    private bool RelativeChosen => _relative.IsChecked == true;
    private LevelsWay Way => (OnLevelChosen, RelativeChosen) switch
    {
        (true, _) => LevelsWay.OnLevel,
        (_, true) => LevelsWay.Relative,
        _ => LevelsWay.Absolute,
    };
    private string Floor => _dvr90.Text;
    private string? At => _zeroAt.SelectedItem is null ? null : Value(_zeroAt);
    private string? Level => _zeroLevel.SelectedItem is null ? null : Value(_zeroLevel);

    public StackPanel Panel { get; }

    public LevelsPage(SettingsInputs inputs)
    {
        var options = inputs.Options;
        _choice = new LevelsChoice(options, inputs.Dvr90Mm, inputs.TerrainPoints, inputs.Levels);
        (_startDvr90Mm, _startZeroAt) = (inputs.Dvr90Mm, options.ZeroTerrainAt);
        var page = Page(Strings.Levels_About);
        page.Children.Add(_absolute);
        page.Children.Add(RelativeRow(inputs.FloorInJega, inputs.SurveyPointMm));
        _unavailable = _choice.Missing switch
        {
            OnLevelMissing.Terrain => Strings.Levels_OnLevelNoTerrain,
            OnLevelMissing.Levels => Strings.Levels_OnLevelNoLevels,
            _ => null,
        };
        StartWay().IsChecked = true;
        _fromHouse = AddFloor(page, inputs.HouseGroundMm);

        page.Children.Add(_onLevel);
        _zeroAt = Choices(PointChoices(inputs.TerrainPoints));
        _zeroLevel = Choices(inputs.Levels.Select(l => (l.Id, Fill(Strings.Levels_OnLevelLevel, l.Name, Shown.Level(l.Mm)))));
        Pick(_zeroAt, options.ZeroTerrainAt);
        Pick(_zeroLevel, _choice.StartLevel);
        AddOnLevel(page, inputs.TerrainPoints.Count > 0);
        Enable();
        _absolute.Checked += (_, _) => Enable();
        _relative.Checked += (_, _) => Enable();
        _onLevel.Checked += (_, _) => Enable();
        // Once the point is chosen again, OK works the height out from the choice instead of keeping the stored one.
        _zeroAt.SelectionChanged += (_, _) =>
        {
            _touched = true;
            Enable();
        };
        _zeroLevel.SelectionChanged += (_, _) =>
        {
            _touched = true;
            Enable();
        };

        AddTerrainLines(page, options, inputs.OffsetMm);
        Panel = page;
    }

    private StackPanel RelativeRow(bool floorInJega, double surveyPointMm)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(_relative);
        row.Children.Add(new TextBlock
        {
            Text = RelativeNote(floorInJega, surveyPointMm),
            Foreground = Brushes.DimGray, FontSize = 11,
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 4, 0, 0),
        });
        var surveyHelp = Help(floorInJega ? Strings.Levels_RelativeKeptTip : Strings.Levels_RelativeSurveyTip);
        surveyHelp.Margin = new Thickness(6, 4, 0, 0);
        row.Children.Add(surveyHelp);
        return row;
    }

    // Said when the Survey Point still holds a floor set before, so its elevations aren't taken for DVR90.
    private static string RelativeNote(bool floorInJega, double surveyPointMm)
    {
        if (!floorInJega)
        {
            return Strings.Levels_RelativeSurvey;
        }
        return !ProjectOptions.IsAbsolute(surveyPointMm) ? Fill(Strings.Levels_RelativeKeptSurvey, Shown.Level(surveyPointMm)) : Strings.Levels_RelativeKept;
    }

    private RadioButton StartWay() => _choice.StartWay switch
    {
        LevelsWay.OnLevel => _onLevel,
        LevelsWay.Relative => _relative,
        _ => _absolute,
    };

    // The floor's field and, from the house, the button that fills it; null without one.
    private Button? AddFloor(StackPanel page, double? houseGroundMm)
    {
        // The level stays in the field while Absolute is chosen (greyed), so switching back doesn't lose it.
        _dvr90.Text = _choice.StartFloor;
        _dvr90.ToolTip = Strings.Levels_FloorTip;
        var floorRow = Row(Strings.Levels_Floor, _dvr90, Strings.Levels_FloorUnit);
        floorRow.Margin = new Thickness(20, 6, 0, 2);
        page.Children.Add(floorRow);
        // The highest terrain along the house (Load from Address): the floor that just meets the ground. Only fills
        // the field; the user decides (e.g. adds 0.15). None without a house on the lot, or a terrain of one's own.
        if (houseGroundMm is not { } g)
        {
            return null;
        }
        var fromHouse = Button(Fill(Strings.Levels_UseHouse, Shown.Level(g)));
        fromHouse.HorizontalAlignment = HorizontalAlignment.Left;
        fromHouse.Click += (_, _) => _dvr90.Text = Shown.Level(g);
        page.Children.Add(Indented(fromHouse));
        return fromHouse;
    }

    private static IEnumerable<(string, string)> PointChoices(IReadOnlyDictionary<string, double> terrainPoints) =>
        TerrainPointTexts.Choices
            .Where(p => terrainPoints.ContainsKey(p.Item1))
            .Select(p => (p.Item1, Fill(Strings.Levels_OnLevelPoint, p.Item2, Shown.Level(terrainPoints[p.Item1]))));

    // The point and level, what they give, and the amber line with "Use".
    private void AddOnLevel(StackPanel page, bool hasTerrain)
    {
        var onLevelRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(20, 6, 0, 2) };
        onLevelRow.Children.Add(_zeroAt);
        onLevelRow.Children.Add(new TextBlock { Text = Strings.Levels_OnLevelOn, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 8, 0) });
        onLevelRow.Children.Add(_zeroLevel);
        page.Children.Add(onLevelRow);
        page.Children.Add(_result);
        _use.HorizontalAlignment = HorizontalAlignment.Left;
        _use.Margin = new Thickness(0, 4, 0, 0);
        _use.Click += (_, _) =>
        {
            _applyNow = true;
            Enable();
        };
        _driftRow.Children.Add(_drift);
        _driftRow.Children.Add(_use);
        page.Children.Add(_driftRow);
        _onLevel.IsEnabled = _unavailable is null;

        // Without a terrain the line above already says to load one.
        if (hasTerrain)
        {
            var moves = Note(Strings.Levels_MovesTerrain);
            moves.Margin = new Thickness(20, 2, 0, 2);
            page.Children.Add(moves);
        }
    }

    private void Enable()
    {
        _dvr90.IsEnabled = RelativeChosen;
        if (_fromHouse is not null)
        {
            _fromHouse.IsEnabled = _dvr90.IsEnabled;
        }
        _zeroAt.IsEnabled = _zeroLevel.IsEnabled = OnLevelChosen && _unavailable is null;
        _result.Text = _unavailable ?? Gives();
        _drift.Text = "";
        _use.Visibility = System.Windows.Visibility.Collapsed;
        var (said, now) = _choice.Drift(OnLevelChosen, KeepOnLevel, At, Level);
        switch (said)
        {
            case LevelsDrift.LevelGone:
                _drift.Text = Strings.Levels_OnLevelGone;
                break;
            case LevelsDrift.PointGone:
                _drift.Text = Fill(Strings.Levels_OnLevelPointGone, TerrainPointTexts.Of(_startZeroAt).Point, Shown.Level(_startDvr90Mm));
                break;
            case LevelsDrift.Moved:
                _drift.Text = Fill(Strings.Levels_OnLevelDrift, Shown.Level(_startDvr90Mm), Shown.Level(now!.Value));
                _use.Content = Fill(Strings.Levels_OnLevelUse, Shown.Level(now.Value));
                _use.Visibility = System.Windows.Visibility.Visible;
                break;
        }
        // Collapsed when empty: an empty line still takes up its height between the lines above and below.
        _driftRow.Visibility = _drift.Text.Length > 0 ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;
    }

    private string Gives()
    {
        if (_choice.Gives(OnLevelChosen, KeepOnLevel, At, Level) is not { } mm)
        {
            return Strings.Levels_OnLevelNote;
        }
        return Fill(Strings.Levels_OnLevelResult, Shown.Level(mm)) + " " + Strings.Levels_OnLevelNote;
    }

    private void AddTerrainLines(StackPanel page, ProjectOptions options, int? offsetMm)
    {
        page.Children.Add(Section(Strings.Levels_TerrainLines));
        _offset.Text = offsetMm?.ToString(CultureInfo.InvariantCulture) ?? "";
        _offset.IsEnabled = offsetMm is not null;
        page.Children.Add(Row(Strings.Levels_Offset, _offset, offsetMm is null ? Strings.Levels_OffsetLater : Strings.Levels_OffsetNote));
        _cross.Text = options.LevelCrossMm.ToString("0.##", Numbers);
        _cross.ToolTip = Fill(Strings.Levels_CrossTip, CrossSymbol.Name);
        page.Children.Add(Row(Strings.Levels_Cross, _cross, Strings.Levels_CrossUnit));
        _labelText.Text = options.LabelTextMm.ToString("0.##", Numbers);
        _labelText.ToolTip = Strings.Levels_LabelTextTip;
        page.Children.Add(Row(Strings.Levels_LabelText, _labelText, Strings.Levels_LabelTextUnit));
    }

    // Dvr90Mm: the DVR90 height of Revit's 0. OffsetMm: null when there is no terrain to offset yet.
    public (ProjectOptions Options, double Dvr90Mm, int? OffsetMm) Read(ProjectOptions options, List<string> problems)
    {
        var levels = _choice.Read(Way, Floor, KeepOnLevel, At, Level);
        if (levels.FloorNotNumber)
        {
            problems.Add(Strings.Levels_FloorNumber);
        }
        if (levels.FloorZero)
        {
            problems.Add(Strings.Levels_FloorNotZero);
        }
        if (levels.ChooseOnLevel)
        {
            problems.Add(Strings.Levels_OnLevelChoose);
        }
        int? offset = _offset.IsEnabled ? Int(_offset, Strings.Levels_Offset, problems) : null;
        var read = options with
        {
            LevelCrossMm = Number(_cross, Strings.Levels_Cross, problems),
            LabelTextMm = Number(_labelText, Strings.Levels_LabelText, problems),
            ZeroLevel = levels.ZeroLevel,
            ZeroTerrainAt = levels.ZeroTerrainAt,
        };
        return (read, levels.Dvr90Mm, offset);
    }
}
