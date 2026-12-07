using System.Windows;
using System.Windows.Controls;
using Jega.Core;
using Jega.Revit.Resources;
using static Jega.Revit.Fields;
using static Jega.Revit.Ui;
using TextBox = System.Windows.Controls.TextBox;

namespace Jega.Revit;

internal sealed class LayersPage
{
    // At the top, as they are turned off first: GeoDanmark's many small symbols weigh most on a large lot. Only the
    // window's order; the DXF keeps Config's.
    private static readonly string[] FirstLayers = [SiteplanLayers.Trees, SiteplanLayers.Hedges, SiteplanLayers.Manholes, SiteplanLayers.Gullies];

    // Ticked = drawn; not SiteplanDxf.FixedLayers, which are always drawn.
    private readonly List<(string Name, CheckBox Box)> _layers = [];
    private readonly TextBox _roofArea = Field();
    private readonly RadioButton _roofRidge = new() { Content = Wrapped(Strings.Layers_RoofRidge), GroupName = "roof" };
    private readonly RadioButton _roofBoth = new() { Content = Wrapped(Strings.Layers_RoofBoth), GroupName = "roof", Margin = new Thickness(16, 0, 0, 0) };
    private readonly CheckBox _roofSkip = new() { Content = Wrapped(Strings.Layers_RoofSkip), Margin = new Thickness(0, 4, 0, 0) };

    public StackPanel Panel { get; }

    // Fixed layers ticked and greyed after the rest. Each named in words and by the layer's own name, which
    // Visibility/Graphics lists.
    public LayersPage(ProjectOptions options)
    {
        var page = Page(Strings.Layers_About);
        var hidden = options.HiddenLayerList;
        var names = Core.Config.Current.Siteplan.Layers.Select(l => l.Name)
            .OrderBy(n => Array.IndexOf(FirstLayers, n) is var i and >= 0 ? i : FirstLayers.Length).ToList();
        foreach (var name in names.Where(n => !SiteplanDxf.FixedLayers.Contains(n)).Concat(names.Where(n => SiteplanDxf.FixedLayers.Contains(n))))
        {
            var fixedLayer = SiteplanDxf.FixedLayers.Contains(name);
            var box = new CheckBox
            {
                Content = Wrapped(Text("Layer_" + name, name)),
                IsChecked = fixedLayer || !hidden.Contains(name), IsEnabled = !fixedLayer, Margin = new Thickness(0, 2, 0, 2),
            };
            page.Children.Add(box);
            if (!fixedLayer)
            {
                _layers.Add((name, box));
            }
            if (name == SiteplanLayers.RoofLevels)
            {
                page.Children.Add(RoofChoices(options, box));
            }
        }
        var fixedNote = Note(Strings.Layers_FixedNote);
        fixedNote.Margin = new Thickness(0, 6, 0, 2);
        page.Children.Add(fixedNote);
        var viewNote = Note(Strings.Layers_ViewNote);
        viewNote.Margin = new Thickness(0, 2, 0, 2);
        page.Children.Add(viewNote);
        Panel = page;
    }

    // Changed, OK draws the plan again from what the model keeps, as for the layers.
    private Border RoofChoices(ProjectOptions options, CheckBox box)
    {
        _roofArea.Text = options.RoofMinAreaM2.ToString(Numbers);
        (options.RoofRidgeOnly ? _roofRidge : _roofBoth).IsChecked = true;
        _roofSkip.IsChecked = options.RoofSkipCrowded;
        var show = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 0) };
        show.Children.Add(_roofRidge);
        show.Children.Add(_roofBoth);
        var choices = UnderBox(Row(Strings.Layers_RoofMinArea, _roofArea, Strings.Layers_RoofMinAreaUnit), Note(Strings.Layers_RoofMinAreaNote), show, _roofSkip);
        choices.IsEnabled = box.IsChecked == true;
        box.Checked += (_, _) => choices.IsEnabled = true;
        box.Unchecked += (_, _) => choices.IsEnabled = false;
        return choices;
    }

    public ProjectOptions Read(ProjectOptions options, List<string> problems) => options.WithHiddenLayers(
        _layers.Where(l => l.Box.IsChecked != true).Select(l => l.Name)) with
    {
        RoofMinAreaM2 = Number(_roofArea, Strings.Layers_RoofMinArea, problems),
        RoofRidgeOnly = _roofRidge.IsChecked == true,
        RoofSkipCrowded = _roofSkip.IsChecked == true,
    };
}
