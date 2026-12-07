using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Jega.Revit.Resources;
using static Jega.Revit.Ui;

namespace Jega.Revit;

// What Jega keeps and draws, one quiet line per part (the data with their sizes, the elements under a rule), and
// "Clear selected" with its own question here, apart from OK: it clears at once, in its own Undo, whether the window
// is then closed with OK or Cancel. What a part holds and what clearing it loses: its tooltip, and under it once ticked.
internal sealed class ModelPage
{
    // The sizes' column, right-aligned, so they line up whatever the names.
    private const double SizeWidth = 70;

    private readonly Func<Cleanup.Overview> _look;
    private readonly Func<IReadOnlyCollection<string>, string> _clear;
    private readonly TextBlock _heading = new() { Foreground = Brushes.DimGray, FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(12, 0, 0, 0) };
    private readonly StackPanel _list = new();
    private readonly List<(Cleanup.Line Line, CheckBox Box)> _boxes = [];
    private readonly TextBlock _sum = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _receipt = Note(top: 6);
    private readonly TextBlock _ask = new() { TextWrapping = TextWrapping.Wrap, Foreground = Brushes.DarkOrange, Margin = new Thickness(0, 0, 0, 4) };
    private readonly StackPanel _confirm = new() { Visibility = System.Windows.Visibility.Collapsed, Margin = new Thickness(0, 6, 0, 0) };
    private readonly DockPanel _start = new() { Margin = new Thickness(0, 8, 0, 0), LastChildFill = true };
    // The ticks before "Clear all" ticked every box, put back by Cancel, so the next "Clear selected" doesn't ask
    // about it all; null when the question came from "Clear selected".
    private List<bool?>? _before;

    public StackPanel Panel { get; }

    public ModelPage(Func<Cleanup.Overview> look, Func<IReadOnlyCollection<string>, string> clear)
    {
        (_look, _clear) = (look, clear);
        var page = new StackPanel { Margin = new Thickness(12, 10, 12, 10) };
        var top = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
        top.Children.Add(Section(Strings.Settings_ThisProject, first: true));
        top.Children.Add(_heading);
        page.Children.Add(top);
        Show();
        page.Children.Add(_list);

        AddConfirm();
        AddStart();
        page.Children.Add(_start);
        page.Children.Add(new TextBlock { Text = Strings.Model_Hint, Foreground = Brushes.Gray, FontSize = 11, Margin = new Thickness(0, 4, 0, 0) });
        page.Children.Add(_confirm);
        page.Children.Add(_receipt);
        Panel = page;
    }

    private static string Label(Cleanup.Line line) => line.Size.Length > 0 ? $"{line.Name} ({line.Size})" : line.Name;

    private void Show()
    {
        _list.Children.Clear();
        _boxes.Clear();
        var overview = _look();
        _heading.Text = overview.Heading;
        foreach (var line in overview.Data)
        {
            _list.Children.Add(PartLine(line, sized: true, _boxes));
        }
        _list.Children.Add(new Separator { Margin = new Thickness(0, 6, 0, 4), ToolTip = Strings.Model_ElementsNoSize });
        foreach (var line in overview.Elements)
        {
            _list.Children.Add(PartLine(line, sized: false, _boxes));
        }
        _sum.Text = overview.Sum;
        _sum.ToolTip = overview.Total;
    }

    private void AddConfirm()
    {
        var yes = Button(Strings.Model_ClearYes);
        var no = Button(Strings.Settings_Cancel);
        no.Margin = new Thickness(8, 0, 0, 0);
        var answer = new StackPanel { Orientation = Orientation.Horizontal };
        answer.Children.Add(yes);
        answer.Children.Add(no);
        _confirm.Children.Add(_ask);
        _confirm.Children.Add(answer);
        no.Click += (_, _) => Cancel();
        yes.Click += (_, _) =>
        {
            _receipt.Text = _clear([.. Chosen().Select(l => l.Part)]);
            _confirm.Visibility = System.Windows.Visibility.Collapsed;
            _start.IsEnabled = _list.IsEnabled = true;
            Show();
        };
    }

    private void AddStart()
    {
        var chosenOnly = Button(Strings.Model_Clear);
        var all = Button(Strings.Model_ClearAll);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        buttons.Children.Add(chosenOnly);
        buttons.Children.Add(all);
        DockPanel.SetDock(buttons, Dock.Right);
        _start.Children.Add(buttons);
        _start.Children.Add(_sum);
        chosenOnly.Click += (_, _) =>
        {
            _before = null;
            Ask();
        };
        all.Click += (_, _) =>
        {
            _before = [.. _boxes.Select(b => b.Box.IsChecked)];
            foreach (var (_, box) in _boxes.Where(b => b.Box.IsEnabled))
            {
                box.IsChecked = true;
            }
            Ask();
        };
    }

    private List<Cleanup.Line> Chosen() => [.. _boxes.Where(b => b.Box.IsChecked == true).Select(b => b.Line)];

    // What, how much, and what goes with it, before anything is cleared.
    private void Ask()
    {
        _receipt.Text = "";
        if (Chosen() is not { Count: > 0 } chosen)
        {
            // "Clear all" ticks every box there is: none means nothing kept, not nothing ticked.
            _receipt.Text = _before is not null ? Strings.Model_ClearAllNone : Strings.Model_ClearNone;
            return;
        }
        var question = Fill(Strings.Model_ClearAsk, string.Join(", ", chosen.Select(Label)));
        _ask.Text = string.Join("\n", [question, .. chosen.Select(l => $"{l.Name}: {l.Loses}")]);
        _confirm.Visibility = System.Windows.Visibility.Visible;
        // The boxes held while asked, so Clear clears what the question named.
        _start.IsEnabled = _list.IsEnabled = false;
    }

    private void Cancel()
    {
        if (_before is not null)
        {
            for (var i = 0; i < _boxes.Count; i++)
            {
                _boxes[i].Box.IsChecked = _before[i];
            }
            _before = null;
        }
        _confirm.Visibility = System.Windows.Visibility.Collapsed;
        _start.IsEnabled = _list.IsEnabled = true;
    }

    // ☐ name . . . . . . size, the leader faint; the tooltip and, once ticked, a grey line under it say what clearing
    // it loses. Elements ($sized false) have no size: Revit doesn't say what they weigh.
    private static FrameworkElement PartLine(Cleanup.Line line, bool sized, List<(Cleanup.Line Line, CheckBox Box)> boxes)
    {
        var row = new Grid { Margin = new Thickness(0, 3, 0, 0) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(sized ? SizeWidth : 0) });
        var box = new CheckBox { IsEnabled = line.Present, VerticalAlignment = VerticalAlignment.Center };
        boxes.Add((line, box));
        row.Children.Add(box);
        var name = new TextBlock { Text = line.Name, Margin = new Thickness(4, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center,
            Foreground = line.Present ? Brushes.Black : Brushes.Gray };
        Grid.SetColumn(name, 1);
        row.Children.Add(name);
        if (sized)
        {
            var leader = new TextBlock { Text = string.Concat(Enumerable.Repeat(". ", 120)), Foreground = Brushes.Gainsboro, TextWrapping = TextWrapping.NoWrap,
                ClipToBounds = true, VerticalAlignment = VerticalAlignment.Bottom };
            Grid.SetColumn(leader, 2);
            row.Children.Add(leader);
            var size = new TextBlock { Text = line.Present ? line.Size : "–", HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center,
                Foreground = line.Present ? Brushes.Black : Brushes.Gray };
            Grid.SetColumn(size, 3);
            row.Children.Add(size);
        }
        var tip = new TextBlock { Text = $"{line.Content}\n{line.Loses}", TextWrapping = TextWrapping.Wrap, MaxWidth = 360 };
        row.ToolTip = new ToolTip { Content = tip };
        // Clicking the name ticks the box too, as a check box's own text would.
        row.Background = Brushes.Transparent;
        row.MouseLeftButtonUp += (_, _) =>
        {
            if (box.IsEnabled)
            {
                box.IsChecked = box.IsChecked != true;
            }
        };
        var loses = new TextBlock { Text = line.Loses, Foreground = Brushes.Gray, FontSize = 11, TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(22, 0, sized ? SizeWidth : 0, 2), Visibility = Visibility.Collapsed };
        box.Checked += (_, _) => loses.Visibility = Visibility.Visible;
        box.Unchecked += (_, _) => loses.Visibility = Visibility.Collapsed;
        var part = new StackPanel();
        part.Children.Add(row);
        part.Children.Add(loses);
        return part;
    }
}
