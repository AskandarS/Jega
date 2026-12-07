using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Jega.Core;
using Jega.Revit.Resources;
using static Jega.Revit.Fields;
using static Jega.Revit.Ui;
using ComboBox = System.Windows.Controls.ComboBox;

namespace Jega.Revit;

internal sealed class LocationPage
{
    // The Project Base Point first, and the default: once georeferenced, Revit has moved the Survey Point out to
    // the shared 0,0, some 6,240 km off.
    private readonly CheckBox _manual = new() { Content = Wrapped(Strings.Location_Manual) };
    private readonly ComboBox _anchor = Choice((ProjectOptions.AnchorBase, Strings.Location_AnchorBase), (ProjectOptions.AnchorSurvey, Strings.Location_AnchorSurvey),
        (ProjectOptions.AnchorOrigin, Strings.Location_AnchorOrigin));

    public StackPanel Panel { get; }

    public LocationPage(SettingsInputs inputs)
    {
        var (options, trueNorth, siteStatus, georeference) = (inputs.Options, inputs.TrueNorth, inputs.SiteStatus, inputs.Georeference);
        var page = Page(Strings.Location_About);
        _manual.IsChecked = options.SiteAnchor != ProjectOptions.AnchorShared;
        page.Children.Add(_manual);
        var manualNote = Note();
        page.Children.Add(manualNote);
        var anchors = new StackPanel();
        Select(_anchor, options.SiteAnchor);
        anchors.Children.Add(Row(Strings.Location_AnchorInRevit, _anchor, null, top: 8));
        anchors.Children.Add(Note(Strings.Location_AnchorInRevitNote));
        page.Children.Add(anchors);
        if (siteStatus is not null)
        {
            page.Children.Add(Note(siteStatus, top: 8));
        }
        var change = Note();
        change.Foreground = Brushes.DarkOrange;
        page.Children.Add(change);
        var north = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
        page.Children.Add(Row(Strings.Location_TrueNorth, north, null, top: 12));
        var howToFit = Note(top: 10);
        page.Children.Add(howToFit);

        void Show()
        {
            var chosen = options with { SiteAnchor = Anchor() };
            var shared = chosen.SiteAnchor == ProjectOptions.AnchorShared;
            change.Text = chosen.SiteAnchor == options.SiteAnchor ? ""
                : shared && georeference is not null ? georeference
                : inputs.AnchorNotes[chosen.SiteAnchor];
            manualNote.Text = shared ? Strings.Location_AutoNote : Strings.Location_ManualNote;
            north.Text = Fill(shared ? Strings.Location_NorthShared : Strings.Location_NorthProject, trueNorth);
            // The site follows the chosen point, not the import: the point is what's moved.
            howToFit.Text = chosen.SiteAnchor == ProjectOptions.AnchorOrigin ? Strings.Location_HowToFitOrigin
                : Fill(Strings.Location_HowToFit, AnchorPoint.PointName(chosen));
            var manual = shared ? System.Windows.Visibility.Collapsed : System.Windows.Visibility.Visible;
            anchors.Visibility = manual;
            howToFit.Visibility = manual;
        }
        Show();
        _manual.Checked += (_, _) => Show();
        _manual.Unchecked += (_, _) => Show();
        _anchor.SelectionChanged += (_, _) => Show();
        Panel = page;
    }

    public ProjectOptions Read(ProjectOptions options) => options with { SiteAnchor = Anchor() };

    private string Anchor() => _manual.IsChecked == true ? Value(_anchor) : ProjectOptions.AnchorShared;
}
