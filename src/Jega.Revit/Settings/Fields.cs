using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Jega.Core;
using Jega.Revit.Resources;
using static Jega.Revit.Ui;
using ComboBox = System.Windows.Controls.ComboBox;
using TextBox = System.Windows.Controls.TextBox;

namespace Jega.Revit;

// The pieces Settings' pages are built from and read back with.
internal static class Fields
{
    // $name: the field's label, so the user finds it.
    public static int Int(TextBox box, string name, List<string> problems, string? problem = null)
    {
        if (Typed.Int(box.Text) is { } n)
        {
            return n;
        }
        problems.Add(problem ?? Fill(Strings.Check_WholeNumber, name));
        return 0;
    }

    public static double Number(TextBox box, string name, List<string> problems, string? problem = null)
    {
        if (Typed.Number(box.Text) is { } v)
        {
            return v;
        }
        problems.Add(problem ?? Fill(Strings.Check_Number, name));
        return 0;
    }

    public static ComboBox Choices(IEnumerable<(string Value, string Label)> items)
    {
        var list = items.ToArray();
        var box = list.Length > 0 ? Choice(list) : new ComboBox();
        box.Width = 220;
        box.HorizontalAlignment = HorizontalAlignment.Left;
        return box;
    }

    public static void Pick(ComboBox box, string? value)
    {
        if (box.Items.Count > 0 && value is not null)
        {
            Select(box, value);
        }
    }

    // $heading: for a page that shares its tab with another (Jega).
    public static StackPanel Page(string about, string? heading = null)
    {
        var page = new StackPanel { Margin = new Thickness(12, 10, 12, 10) };
        if (heading is not null)
        {
            page.Children.Add(Section(heading, first: true));
        }
        page.Children.Add(new TextBlock { Text = about, Foreground = Brushes.DimGray, FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) });
        return page;
    }

    // What belongs to the check box above it, a grey line down from its box.
    public static Border UnderBox(params UIElement[] items)
    {
        var group = new StackPanel();
        foreach (var item in items)
        {
            group.Children.Add(item);
        }
        return new Border
        {
            BorderBrush = Brushes.LightGray, BorderThickness = new Thickness(2, 0, 0, 0), Padding = new Thickness(10, 0, 0, 0),
            Margin = new Thickness(6, 2, 0, 2), Child = group,
        };
    }

    // A plain string as Content doesn't wrap and runs out of the window.
    public static TextBlock Wrapped(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap };

    public static Border Banner(string text) => new()
    {
        Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0xFF, 0xF4, 0xCE)),
        BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0xE0, 0xB4, 0x2B)),
        BorderThickness = new Thickness(1), Padding = new Thickness(8, 6, 8, 6), Margin = new Thickness(0, 0, 0, 10),
        Child = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap },
    };
}
