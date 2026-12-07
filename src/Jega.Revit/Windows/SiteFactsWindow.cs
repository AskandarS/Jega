using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Jega.Core;
using Jega.Revit.Resources;
using static Jega.Revit.Ui;

namespace Jega.Revit;

// Only lays out a SiteSheet; SiteSheetBuilder makes it. Not a dialog, so Revit stays free while it is open, and
// nothing here writes to the model.
internal sealed class SiteFactsWindow : Window
{
    // A source that couldn't be had: a warning without alarm, readable on white (not the Firebrick of an error).
    private static readonly Brush DownBrush = Frozen(Color.FromRgb(0xa0, 0x5a, 0x14));
    // A URL inside a line's text (the archive's, the WebLager hint): up to the next space, trailing punctuation left out.
    private static readonly Regex Url = new(@"https?://\S+", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    // The OBS groups: needs a permit (red), and Info, to check and good to know alike (amber); a bar and a tint.
    private static readonly Brush PermitBrush = Frozen(Color.FromRgb(0xb3, 0x26, 0x1e));
    private static readonly Brush PermitTint = Frozen(Color.FromRgb(0xfb, 0xee, 0xed));
    private static readonly Brush CheckBrush = Frozen(Color.FromRgb(0xb2, 0x6b, 0x00));
    private static readonly Brush CheckTint = Frozen(Color.FromRgb(0xfd, 0xf5, 0xe6));
    private static readonly Brush RuleBrush = Frozen(Color.FromRgb(0xd6, 0xd9, 0xdc));
    private const double OverviewLabelWidth = 130;
    private const double SheetLabelWidth = 150;
    private const double ShareOfScreenHeight = 0.7;

    private readonly Func<IProgress<string>, CancellationToken, Task<(SiteSheet Sheet, DateTime FetchedUtc)>>? _fetch;
    private readonly string _address;
    private readonly CultureInfo _language;
    private readonly StackPanel _body = new();
    private readonly TextBlock _status = new() { Foreground = Brushes.DimGray, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6) };
    private readonly TextBlock _footer = new() { Foreground = Brushes.DimGray, FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0) };
    private readonly Button _copy;
    private readonly Button _again;
    private readonly Button _cancel;
    private CancellationTokenSource? _cts;
    private (SiteSheet Sheet, DateTime FetchedUtc)? _shown;

    // $language: the sheet's, for the window's words about it and Copy. $fetchAgain runs off Revit's thread; null = no
    // key on this PC, no Fetch Again button.
    public SiteFactsWindow(string address, SiteSheet sheet, DateTime fetchedUtc, CultureInfo language,
        Func<IProgress<string>, CancellationToken, Task<(SiteSheet Sheet, DateTime FetchedUtc)>>? fetchAgain)
    {
        _fetch = fetchAgain;
        _address = address;
        _language = language;
        Title = Fill(Strings.SiteFacts_WindowTitle, address);
        Width = 680;
        Height = SystemParameters.WorkArea.Height * ShareOfScreenHeight;
        MinWidth = 420;
        MinHeight = 300;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        ResizeMode = ResizeMode.CanResizeWithGrip;
        // With Revit as its owner: one window in the taskbar, and it goes along when Revit is minimised.
        ShowInTaskbar = false;

        _copy = Button(Strings.SiteFacts_Copy, 14);
        _copy.Click += (_, _) => Copy();
        _again = Button(Strings.SiteFacts_FetchAgain, 14);
        _again.Click += async (_, _) => await Load();
        _again.Visibility = fetchAgain is null ? Visibility.Collapsed : Visibility.Visible;
        _cancel = Button(Strings.SiteFacts_Cancel, 14);
        _cancel.Click += (_, _) => _cts?.Cancel();
        var close = Button(Strings.SiteFacts_Close, 14);
        close.IsCancel = true;
        close.Click += (_, _) => Close();
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
        buttons.Children.Add(_copy);
        buttons.Children.Add(_again);
        buttons.Children.Add(_cancel);
        buttons.Children.Add(close);

        var top = new TextBlock { Text = address, FontSize = 16, FontWeight = FontWeights.Bold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6) };
        var bottom = new StackPanel();
        bottom.Children.Add(_footer);
        bottom.Children.Add(buttons);
        var root = new DockPanel { Margin = new Thickness(16), LastChildFill = true };
        DockPanel.SetDock(top, Dock.Top);
        DockPanel.SetDock(_status, Dock.Top);
        DockPanel.SetDock(bottom, Dock.Bottom);
        root.Children.Add(top);
        root.Children.Add(_status);
        root.Children.Add(bottom);
        root.Children.Add(new ScrollViewer
        {
            Content = _body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Padding = new Thickness(0, 0, 6, 0),
        });
        Content = root;

        // The model's sheet, there from the start: nothing is fetched to open the window.
        _shown = (sheet, fetchedUtc);
        Lay(sheet, fetchedUtc);
        Busy(false);
        Say(Strings.SiteFacts_Indicative);
        // Closed while fetching again: the fetch is stopped, and what it still brings is shown nowhere.
        Closed += (_, _) => _cts?.Cancel();
    }

    // Never throws: it runs from the window's events, where a throw would reach Revit. The sheet shown before stays
    // until a new one is had.
    private async Task Load()
    {
        if (_fetch is not { } fetch)
        {
            return;
        }
        _cts?.Cancel();
        var cts = _cts = new CancellationTokenSource();
        Busy(true);
        Say(Strings.SiteFacts_Fetching);
        var progress = new Progress<string>(step =>
        {
            if (_cts == cts && !cts.IsCancellationRequested)
            {
                Say(step);
            }
        });
        try
        {
            var fetched = await Task.Run(() => fetch(progress, cts.Token), cts.Token);
            // Cancelled, closed or fetched again meanwhile: a step that couldn't be stopped finished; not shown.
            if (_cts != cts || cts.IsCancellationRequested)
            {
                return;
            }
            _shown = fetched;
            Lay(fetched.Sheet, fetched.FetchedUtc);
            // Shown here only: the model keeps what Load from Address fetched.
            Say(Strings.SiteFacts_FetchedAgain);
        }
        catch (Exception e)
        {
            // A source that fails is said on its own line in the sheet; this is the whole fetch failing. Logged also when
            // a newer fetch took its place; not when it only stopped as it was told to.
            var stopped = cts.IsCancellationRequested && e is OperationCanceledException;
            if (!stopped)
            {
                JegaLog.Caught("Site Facts: fetch again", e);
            }
            if (_cts != cts)
            {
                return;
            }
            Say(cts.IsCancellationRequested ? Strings.SiteFacts_Cancelled
                : e is FetchException ? Fill(Strings.SiteFacts_Failed, e.Message) : Ui.Unexpected(e));
        }
        finally
        {
            if (_cts == cts)
            {
                Busy(false);
                _cts = null;
            }
            // The fetch has finished here (Task.Run's task ends with it), so nothing holds the token any more.
            cts.Dispose();
        }
    }

    private void Busy(bool busy)
    {
        _copy.IsEnabled = !busy && _shown is not null;
        _again.IsEnabled = !busy;
        _cancel.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Say(string text)
    {
        _status.Text = text;
        _status.Visibility = text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    // The sections the user opened stay open when Fetch Again lays the sheet again.
    private void Lay(SiteSheet sheet, DateTime fetchedUtc)
    {
        var open = _body.Children.OfType<Expander>().Where(e => e.IsExpanded).Select(e => e.Tag as string).ToHashSet();
        _body.Children.Clear();

        var o = sheet.Overview;
        _body.Children.Add(Heading(o.Title, 0));
        foreach (var line in o.Facts)
        {
            _body.Children.Add(Line(line, OverviewLabelWidth));
        }

        _body.Children.Add(Heading(SiteSheetText.ObsTitle(o.Obs.Count, _language), 14));
        if (o.Obs.Count == 0)
        {
            _body.Children.Add(new TextBlock { Text = SiteSheetText.NoObs(_language), TextWrapping = TextWrapping.Wrap, Foreground = Brushes.DimGray });
        }
        // By name, as Copy: Check and Know are both "Info", one group (ObsGroup's colour), so a note's colour doesn't
        // hang on which other notes the lot has.
        foreach (var group in o.Obs.GroupBy(x => SiteSheetText.GroupName(x.Level, _language)))
        {
            _body.Children.Add(ObsGroup(group.First().Level, group.Key.ToUpper(_language), group.ToList()));
        }

        if (o.Links.Count > 0)
        {
            var links = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0), LineHeight = 20 };
            links.Inlines.Add(new Run(SiteSheetText.Links(_language) + "   ") { Foreground = Brushes.DimGray });
            for (var i = 0; i < o.Links.Count; i++)
            {
                if (i > 0)
                {
                    links.Inlines.Add(new Run("  ·  ") { Foreground = Brushes.DimGray });
                }
                links.Inlines.Add(Link(o.Links[i].Label, o.Links[i].Url));
            }
            _body.Children.Add(links);
        }

        _body.Children.Add(new Border { BorderBrush = RuleBrush, BorderThickness = new Thickness(0, 1, 0, 0), Margin = new Thickness(0, 16, 0, 0) });
        _body.Children.Add(Heading(SiteSheetText.Details(_language), 8));
        foreach (var section in sheet.Sections)
        {
            var lines = new StackPanel { Margin = new Thickness(18, 0, 0, 8) };
            foreach (var line in section.Lines)
            {
                lines.Children.Add(Line(line, SheetLabelWidth));
            }
            var header = new TextBlock { TextWrapping = TextWrapping.Wrap };
            header.Inlines.Add(new Run(section.Title) { FontWeight = FontWeights.SemiBold });
            if (section.Hint.Length > 0)
            {
                header.Inlines.Add(new Run("   " + section.Hint) { Foreground = Brushes.DimGray, FontSize = 11 });
            }
            _body.Children.Add(new Expander
            {
                Header = header, Content = lines, Tag = section.Title, IsExpanded = open.Contains(section.Title),
                Margin = new Thickness(0, 2, 0, 2),
            });
        }
        _footer.Text = string.Join("\n", new[] { sheet.Credit, SiteSheetText.Fetched(fetchedUtc, _language) }.Where(t => t.Length > 0));
    }

    private static TextBlock Heading(string text, double top) => new()
    {
        Text = text, FontSize = 14, FontWeight = FontWeights.Bold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, top, 0, 4),
    };

    // Every level but Permit is Info, in Check's colour.
    private static FrameworkElement ObsGroup(SiteObsLevel level, string name, IReadOnlyList<SiteObs> obs)
    {
        var (bar, tint) = level == SiteObsLevel.Permit ? (PermitBrush, PermitTint) : (CheckBrush, CheckTint);
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock
        {
            Text = name, FontSize = 11, FontWeight = FontWeights.Bold, Foreground = bar, Margin = new Thickness(0, 0, 0, 2),
        });
        foreach (var x in obs)
        {
            var line = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 1, 0, 1) };
            line.Inlines.Add(new Run(x.Text));
            line.Inlines.Add(new Run("  " + x.Source) { Foreground = Brushes.DimGray, FontSize = 11 });
            panel.Children.Add(line);
        }
        return new Border
        {
            BorderBrush = bar, BorderThickness = new Thickness(3, 0, 0, 0), Background = tint, Padding = new Thickness(10, 4, 6, 4),
            Margin = new Thickness(0, 0, 0, 8), Child = panel,
        };
    }

    // Without a label the text runs the whole width.
    private static FrameworkElement Line(SiteLine line, double labelWidth)
    {
        var text = Text(line.Text);
        // The caveat as a note: grey and italic, after the text on the same line.
        if (line.Note is { Length: > 0 } note)
        {
            text.Inlines.Add(new Run((line.Text.Length > 0 ? " " : "") + note) { Foreground = Brushes.DimGray, FontStyle = FontStyles.Italic });
        }
        var links = line.Links ?? [];
        for (var i = 0; i < links.Count; i++)
        {
            if (i > 0 || line.Text.Length > 0)
            {
                text.Inlines.Add(new LineBreak());
            }
            text.Inlines.Add(Link(links[i].Label, links[i].Url));
        }
        Dress(text, line.Kind);
        text.Margin = new Thickness(0, line.Kind == SiteLineKind.Heading ? 8 : 1, 0, 1);
        if (line.Label.Length == 0)
        {
            return text;
        }

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(labelWidth) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var label = new TextBlock { Text = line.Label, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, text.Margin.Top, 12, 1) };
        Dress(label, line.Kind);
        if (line.Kind == SiteLineKind.Normal)
        {
            label.Foreground = Brushes.DimGray;
        }
        Grid.SetColumn(text, 1);
        grid.Children.Add(label);
        grid.Children.Add(text);
        return grid;
    }

    private static void Dress(TextBlock block, SiteLineKind kind)
    {
        switch (kind)
        {
            case SiteLineKind.Heading:
                block.FontWeight = FontWeights.Bold;
                break;
            case SiteLineKind.Warning:
                block.FontWeight = FontWeights.SemiBold;
                break;
            case SiteLineKind.Down:
                block.Foreground = DownBrush;
                break;
            case SiteLineKind.Note:
                block.Foreground = Brushes.DimGray;
                block.FontSize = 11;
                break;
        }
    }

    private static TextBlock Text(string text)
    {
        var block = new TextBlock { TextWrapping = TextWrapping.Wrap };
        var at = 0;
        foreach (Match m in Url.Matches(text))
        {
            var url = m.Value.TrimEnd('.', ',', ';', ':', ')', '"');
            block.Inlines.Add(new Run(text[at..m.Index]));
            block.Inlines.Add(Link(url, url));
            at = m.Index + url.Length;
        }
        block.Inlines.Add(new Run(text[at..]));
        return block;
    }

    private static Hyperlink Link(string label, string url)
    {
        var link = new Hyperlink(new Run(label)) { ToolTip = url };
        link.Click += (_, _) => Open(url);
        return link;
    }

    // In the user's browser. Only http and https: the URLs come from public services, never a file or a program.
    private static void Open(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            return;
        }
        try
        {
            Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
        }
        catch (Exception e)
        {
            JegaLog.Caught("Site Facts: open link", e);
        }
    }

    private void Copy()
    {
        if (_shown is not { } shown)
        {
            return;
        }
        try
        {
            // The overview, OBS and links, not the details; in the sheet's language.
            System.Windows.Clipboard.SetText(SiteSheetText.Plain(_address, shown.Sheet, shown.FetchedUtc, _language));
            Say(Strings.SiteFacts_Copied);
        }
        catch (System.Runtime.InteropServices.COMException e)
        {
            // Another program holds the clipboard for a moment.
            Core.Log.Warn("copy failed", ("why", e.Message));
            Say(Strings.SiteFacts_CopyFailed);
        }
    }

    private static Brush Frozen(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }
}
