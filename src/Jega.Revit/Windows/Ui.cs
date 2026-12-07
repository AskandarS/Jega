using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Jega.Revit.Resources;
using ComboBox = System.Windows.Controls.ComboBox;
using Grid = System.Windows.Controls.Grid;
using TaskDialog = Autodesk.Revit.UI.TaskDialog;
using TaskDialogCommandLinkId = Autodesk.Revit.UI.TaskDialogCommandLinkId;
using TaskDialogIcon = Autodesk.Revit.UI.TaskDialogIcon;
using TaskDialogResult = Autodesk.Revit.UI.TaskDialogResult;
using TextBox = System.Windows.Controls.TextBox;
using ToolTip = System.Windows.Controls.ToolTip;

namespace Jega.Revit;

// The pieces Jega's windows are built from, so they look the same.
internal static class Ui
{
    public const double LabelWidth = 190;

    // The running command's button (JegaCommand), "Jega" outside one. Revit puts the add-in's name in front
    // ("Jega - Nabobygninger"), so "Jega" alone would read "Jega - Jega".
    public static string Title { get; set; } = "Jega";

    // "Nabo-\nbygninger" is Nabobygninger, "Hent fra\nadresse" Hent fra adresse.
    public static string OneLine(string text) => text.Replace("\r", "").Replace("-\n", "").Replace("\n", " ");

    // A text looked up by a name made at run time (a layer's, a part's), so the build can't see one missing: in the
    // project's language, else $fallback.
    public static string Text(string key, string fallback) => Strings.ResourceManager.GetString(key, Strings.Culture) ?? fallback;

    // How far and how much the site goes, with what shows as 0 left out ("flyttes 14,73 m", "drejes 3,0°", both, or
    // null when it stays): a dialog never says "flyttes 0,00 m" or "-0,0°".
    public static string? Movement(double metres, double degrees)
    {
        return Core.SiteMove.Shows(metres, degrees) switch
        {
            (true, true) => Fill(Strings.Move_Both, metres, degrees),
            (true, false) => Fill(Strings.Move_Only, metres),
            (false, true) => Fill(Strings.Move_Turn, degrees),
            _ => null,
        };
    }

    // $stayNote when the site doesn't move.
    public static string Moved(string moveNote, string stayNote, double metres, double degrees) =>
        Movement(metres, degrees) is { } go ? Fill(moveNote, go) : stayNote;

    public static TextBox Field(double width = 90) => new() { Width = width, Padding = new Thickness(4, 2, 4, 2), HorizontalAlignment = HorizontalAlignment.Left };

    public static ComboBox Choice(params (string Value, string Label)[] items)
    {
        var box = new ComboBox { Width = 260, HorizontalAlignment = HorizontalAlignment.Left };
        foreach (var (value, label) in items)
        {
            box.Items.Add(new ComboBoxItem { Content = label, Tag = value });
        }
        box.SelectedIndex = 0;
        return box;
    }

    public static void Select(ComboBox box, string value) =>
        box.SelectedItem = box.Items.Cast<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == value) ?? box.Items[0];

    public static string Value(ComboBox box) => (string)((ComboBoxItem)box.SelectedItem).Tag;

    public static TextBlock Section(string text, bool first = false) => new()
    {
        Text = text, Foreground = Brushes.DimGray, FontSize = 11, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, first ? 0 : 14, 0, 6),
    };

    public static TextBlock Note(string text = "", double top = 2) => new()
    {
        Text = text, Foreground = Brushes.DimGray, FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(LabelWidth, top, 0, 2),
    };

    public static TextBlock Error() => new() { Foreground = Brushes.Firebrick, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) };

    public static FrameworkElement Indented(FrameworkElement e)
    {
        e.Margin = new Thickness(LabelWidth, 4, 0, 2);
        return e;
    }

    public static Grid Row(string label, FrameworkElement field, string? note, double top = 2)
    {
        var grid = new Grid { Margin = new Thickness(0, top, 0, 2) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(LabelWidth) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.Children.Add(new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center });
        Grid.SetColumn(field, 1);
        grid.Children.Add(field);
        if (note is not null)
        {
            var n = new TextBlock { Text = note, Foreground = Brushes.DimGray, FontSize = 11, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
            Grid.SetColumn(n, 2);
            grid.Children.Add(n);
        }
        return grid;
    }

    // $text wrapped (a plain tooltip runs on in one line), at once (the default half second felt slow on a help mark),
    // also on a click (people click a "?"), and until the mouse leaves.
    public static Border Help(string text)
    {
        var tip = new ToolTip { Content = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, MaxWidth = 360 } };
        var help = new Border
        {
            Width = 14, Height = 14, CornerRadius = new CornerRadius(7), BorderBrush = Brushes.Gray, BorderThickness = new Thickness(1),
            Background = Brushes.Transparent, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0),
            Cursor = System.Windows.Input.Cursors.Hand,
            ToolTip = tip,
            Child = new TextBlock
            {
                Text = "?", FontSize = 10, FontWeight = FontWeights.SemiBold, Foreground = Brushes.Gray,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            },
        };
        tip.PlacementTarget = help;
        help.MouseLeftButtonUp += (_, e) => { tip.IsOpen = true; e.Handled = true; };
        help.MouseLeave += (_, _) => tip.IsOpen = false;
        ToolTipService.SetInitialShowDelay(help, 100);
        ToolTipService.SetShowDuration(help, 30_000);
        return help;
    }

    public static Button Button(string text, double padding = 8) => new() { Content = text, Padding = new Thickness(padding, 1, padding, 1), Margin = new Thickness(6, 0, 0, 0) };

    // The details folded away, under Revit's "Show details".
    public static void Receipt(ReceiptText r)
    {
        var shown = Core.ReceiptOrder.Shown(r.Lines, r.Steps, r.Next);
        var details = r.Details.Where(d => !string.IsNullOrWhiteSpace(d)).ToList();
        var dialog = new TaskDialog(Title)
        {
            MainInstruction = r.Result,
            MainContent = string.Join("\n", shown),
            ExpandedContent = string.Join("\n", details),
            FooterText = r.Footer ?? "",
            MainIcon = r.Warning ? TaskDialogIcon.TaskDialogIconWarning : TaskDialogIcon.TaskDialogIconNone,
        };
        dialog.Show();
    }

    // Every question Jega asks: a command link per choice, and Cancel. The choice's index from 0, or null when
    // cancelled or closed; up to four choices (Revit's command links), more throw.
    public static int? Ask(string question, string content, IReadOnlyList<(string Text, string? Note)> choices, string? footer = null)
    {
        TaskDialogCommandLinkId[] links = [TaskDialogCommandLinkId.CommandLink1, TaskDialogCommandLinkId.CommandLink2,
            TaskDialogCommandLinkId.CommandLink3, TaskDialogCommandLinkId.CommandLink4];
        // A fifth would be left out without a word: the user couldn't pick it, nor see it was offered.
        ArgumentOutOfRangeException.ThrowIfGreaterThan(choices.Count, links.Length, nameof(choices));
        var dialog = new TaskDialog(Title)
        {
            MainInstruction = question,
            MainContent = content,
            CommonButtons = Autodesk.Revit.UI.TaskDialogCommonButtons.Cancel,
            FooterText = footer ?? "",
        };
        for (var i = 0; i < choices.Count; i++)
        {
            if (choices[i].Note is { } note)
            {
                dialog.AddCommandLink(links[i], choices[i].Text, note);
            }
            else
            {
                dialog.AddCommandLink(links[i], choices[i].Text);
            }
        }
        var result = dialog.Show();
        TaskDialogResult[] results = [TaskDialogResult.CommandLink1, TaskDialogResult.CommandLink2, TaskDialogResult.CommandLink3, TaskDialogResult.CommandLink4];
        var index = Array.IndexOf(results, result);
        return index >= 0 && index < choices.Count ? index : null;
    }

    // Ask with two choices: true for $yes (the first link), false for $no, null when cancelled or closed.
    public static bool? AskYesNo(string question, string content, (string Text, string? Note) yes, (string Text, string? Note) no,
        string? footer = null) => Ask(question, content, [yes, no], footer) switch
        {
            0 => true,
            1 => false,
            _ => null,
        };

    // A window's text for a failure it didn't foresee (logged by the caller): the message and Core's advice for Jega's
    // own fault, never the type; the message's own full stop left off, as the text adds one.
    public static string Unexpected(Exception e) => Fill(Strings.Unexpected, e.Message.TrimEnd().TrimEnd('.'), Core.FetchAdvice.Jega);

    // A window's text for a failure: a service's says itself what to do (FetchException), anything else is Jega's.
    public static string Why(Exception e) => e is Core.FetchException ? e.Message : Unexpected(e);

    // A command stopped by a failure it didn't foresee (JegaCommand): the error's type only under "Show details"; the
    // rest is in the log, whose folder the link opens.
    public static void Failed(Exception e)
    {
        var dialog = new TaskDialog(Title)
        {
            MainInstruction = Fill(Strings.Failed_Title, e.Message),
            MainContent = Strings.Failed_Content,
            ExpandedContent = e.GetType().FullName,
            MainIcon = TaskDialogIcon.TaskDialogIconError,
        };
        dialog.AddCommandLink(TaskDialogCommandLinkId.CommandLink1, Strings.Failed_OpenFolder);
        if (dialog.Show() == TaskDialogResult.CommandLink1)
        {
            try
            {
                Process.Start(new ProcessStartInfo(JegaLog.Folder) { UseShellExecute = true });
            }
            catch (Exception)
            {
                // Not logged: the path is in the message, it can be opened by hand.
            }
        }
    }
}

// The same for every command: $Result in one line (past tense; with $Warning, the problem that needs action), a few
// $Lines worth seeing at once, the $Steps to take now, $Next what can be done after (ReceiptOrder.Shown), the rest
// ($Details) under "Show details", $Footer the data's credit. Empty lines are left out.
internal sealed record ReceiptText(string Result)
{
    public IReadOnlyList<string?> Lines { get; init; } = [];
    public IReadOnlyList<string> Steps { get; init; } = [];
    public IReadOnlyList<string?> Next { get; init; } = [];
    public IReadOnlyList<string?> Details { get; init; } = [];
    public bool Warning { get; init; }
    public string? Footer { get; init; }

    // Those of $Details still said where this receipt is shown without its Details (Refresh's Toposolid line).
    public IReadOnlyList<string?> KeyDetails { get; init; } = [];
}
