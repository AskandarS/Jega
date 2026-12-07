using System.Windows;
using System.Windows.Controls;
using Jega.Core;
using Jega.Revit.Resources;
using static Jega.Revit.Fields;
using static Jega.Revit.Ui;
using ComboBox = System.Windows.Controls.ComboBox;

namespace Jega.Revit;

internal sealed class SettingsWindow : Window
{
    private readonly ProjectOptions _start;
    private readonly LocationPage _location;
    private readonly LevelsPage _levels;
    private readonly PlanPage _plan;
    private readonly LayersPage _layers;
    private readonly DataPage _data;

    private readonly ComboBox _language = Choice(Core.Config.Current.Languages.Select(l => (l.Culture, l.Name)).ToArray());

    private readonly TextBlock _error = Error();

    public MachineOptions Machine { get; private set; }
    public ProjectOptions Options { get; private set; }
    public double Dvr90Mm { get; private set; }
    public int? OffsetMm { get; private set; }

    public SettingsWindow(SettingsInputs inputs)
    {
        var options = inputs.Options;
        (_start, Options, Dvr90Mm, OffsetMm, Machine) = (options, options, inputs.Dvr90Mm, inputs.OffsetMm, inputs.Machine);
        Title = Strings.Settings_Title;
        Width = 640;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        _location = new LocationPage(inputs);
        _levels = new LevelsPage(inputs);
        _plan = new PlanPage(options, inputs.PlanLevels);
        _layers = new LayersPage(options);
        _data = new DataPage(inputs.Machine);
        // Jega's own, apart from the project's settings: this PC's above, what the model keeps below.
        var jega = new StackPanel();
        jega.Children.Add(_data.Panel);
        jega.Children.Add(new ModelPage(inputs.Look, inputs.Clear).Panel);

        // One height for every tab, so the window doesn't jump.
        var tabs = new TabControl { Height = 360 };
        foreach (var (header, page) in new[] { (Strings.Settings_TabLocation, _location.Panel), (Strings.Settings_TabLevels, _levels.Panel), (Strings.Settings_TabPlan, _plan.Panel),
            (Strings.Settings_TabLayers, _layers.Panel), (Strings.Settings_TabJega, jega) })
        {
            tabs.Items.Add(new TabItem { Header = header, Content = new ScrollViewer { Content = page, VerticalScrollBarVisibility = ScrollBarVisibility.Auto } });
        }
        // Layers need no key. Without one nothing else works, so a first run starts on Jega.
        TabItem Tab(StackPanel page) => tabs.Items.Cast<TabItem>().First(t => ((ScrollViewer)t.Content).Content == page);
        if (inputs.OnLayers)
        {
            tabs.SelectedItem = Tab(_layers.Panel);
        }
        else if (inputs.KeyMissing)
        {
            tabs.SelectedItem = Tab(jega);
        }

        // The project's language, for the whole window; applied at OK (ProjectLanguage).
        Select(_language, Core.Language.Of(options.Language));
        _language.Width = 110;
        _language.HorizontalAlignment = HorizontalAlignment.Right;
        _language.VerticalAlignment = VerticalAlignment.Top;
        _language.ToolTip = Strings.Settings_LanguageTip;
        var top = new System.Windows.Controls.Grid();
        top.Children.Add(tabs);
        top.Children.Add(_language);

        var root = new StackPanel { Margin = new Thickness(12) };
        if (inputs.Warnings.Count > 0)
        {
            root.Children.Add(Banner(string.Join("\n", inputs.Warnings)));
        }
        root.Children.Add(top);
        root.Children.Add(_error);
        var bar = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
        // Said by OK, as the window itself stays in the language it opened in.
        var languageAtOk = Note(Strings.Settings_LanguageAtOk);
        languageAtOk.Margin = new Thickness(0, 0, 12, 0);
        languageAtOk.VerticalAlignment = VerticalAlignment.Center;
        languageAtOk.Visibility = System.Windows.Visibility.Collapsed;
        var startLanguage = Core.Language.Of(options.Language);
        _language.SelectionChanged += (_, _) => languageAtOk.Visibility = Core.Language.Same(Value(_language), startLanguage)
            ? System.Windows.Visibility.Collapsed : System.Windows.Visibility.Visible;
        bar.Children.Add(languageAtOk);
        var ok = new Button { Content = Strings.Settings_Ok, Padding = new Thickness(24, 4, 24, 4), IsDefault = true, Margin = new Thickness(0, 0, 8, 0) };
        ok.Click += (_, _) => Accept();
        bar.Children.Add(ok);
        bar.Children.Add(new Button { Content = Strings.Settings_Cancel, Padding = new Thickness(14, 4, 14, 4), IsCancel = true });
        root.Children.Add(bar);
        Content = root;
    }

    // The pages in the tabs' order, so the problems are listed in it.
    private void Accept()
    {
        var problems = new List<string>();
        var (levels, dvr90Mm, offset) = _levels.Read(_location.Read(_start), problems);
        var options = _layers.Read(_plan.Read(levels, problems), problems) with { Language = Value(_language) };
        problems.AddRange(options.Problems());
        if (problems.Count > 0)
        {
            _error.Text = string.Join("\n", problems.Distinct());
            return;
        }
        (Options, Dvr90Mm, OffsetMm, Machine) = (options, dvr90Mm, offset, _data.Read());
        DialogResult = true;
    }
}
