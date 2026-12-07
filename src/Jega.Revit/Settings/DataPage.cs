using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Jega.Core;
using Jega.Revit.Resources;
using static Jega.Revit.Fields;
using static Jega.Revit.Ui;
using Hyperlink = System.Windows.Documents.Hyperlink;
using Run = System.Windows.Documents.Run;
using TextBox = System.Windows.Controls.TextBox;

namespace Jega.Revit;

// The keys stay on this PC, never in the project: a .rvt gets sent on. The token is for the day Adressevælger
// wants one.
internal sealed class DataPage
{
    private readonly MachineOptions _machine;
    private readonly string _startKey;
    private readonly PasswordBox _key = new() { Width = 250, Padding = new Thickness(4, 2, 4, 2), HorizontalAlignment = HorizontalAlignment.Left };
    private readonly TextBox _token = Field(250);
    private readonly TextBlock _test = Note();

    public StackPanel Panel { get; }

    public DataPage(MachineOptions machine)
    {
        _machine = machine;
        _startKey = Secret.Unprotect(machine.DatafordelerKeyProtected);
        var page = Page(Strings.Data_About, Strings.Settings_ThisPc);
        _key.Password = _startKey;
        var test = Button(Strings.Data_Test);
        test.Click += async (_, _) => await Test(test);
        var keyRow = new StackPanel { Orientation = Orientation.Horizontal };
        keyRow.Children.Add(_key);
        keyRow.Children.Add(test);
        page.Children.Add(Row(Strings.Data_Key, keyRow, null));
        page.Children.Add(Note(Strings.Data_KeyHelp));
        // The first wall for a new user: the place to get a key, one click away.
        var link = new Hyperlink(new Run(Strings.Data_KeyLink));
        link.Click += (_, _) => Keys.OpenKeyPage();
        page.Children.Add(new TextBlock(link) { FontSize = 11, Margin = new Thickness(LabelWidth, 0, 0, 2) });
        page.Children.Add(_test);
        _token.Text = machine.AddressToken;

        // The log for a report, a click away instead of a path in an error message: one line of links, and under them
        // where it lies and that it holds the addresses searched for, in sight before anyone sends it.
        var logLinks = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
        void Link(string text, Action click)
        {
            if (logLinks.Inlines.Count > 0)
            {
                logLinks.Inlines.Add(new Run(" · ") { Foreground = Brushes.Gray });
            }
            var link = new Hyperlink(new Run(text));
            link.Click += (_, _) => click();
            logLinks.Inlines.Add(link);
        }
        Link(Strings.Data_OpenLog, () => Open(new ProcessStartInfo("notepad.exe", $"\"{JegaLog.LogFile}\""), "Settings: open the log"));
        Link(Strings.Failed_OpenFolder, () =>
        {
            // Not there before the first line is written: made, so the link opens it instead of failing unseen.
            try
            {
                System.IO.Directory.CreateDirectory(JegaLog.Folder);
            }
            catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException)
            {
                // Not logged: Open then fails and says so in the log.
            }
            Open(new ProcessStartInfo(JegaLog.Folder) { UseShellExecute = true }, "Settings: open the log's folder");
        });
        Link(Strings.Data_Report, () => Open(new ProcessStartInfo(Core.Build.IssuesUrl) { UseShellExecute = true }, "Settings: report a fault"));
        page.Children.Add(Row(Strings.Data_Log, logLinks, null, top: 8));
        page.Children.Add(Note(Strings.Data_ReportNote));

        var advanced = new StackPanel();
        advanced.Children.Add(Row(Strings.Data_Token, _token, null, top: 6));
        advanced.Children.Add(Note(Fill(Strings.Data_TokenNote, SiteFetcher.DefaultAddressToken)));
        // Which Jega this is, as About says it: what a report needs first.
        var version = Note(BuildInfo.Text);
        version.Margin = new Thickness(0, 8, 0, 2);
        advanced.Children.Add(version);
        page.Children.Add(new Expander { Header = Strings.Settings_Advanced, Content = advanced, Margin = new Thickness(0, 10, 0, 0) });
        Panel = page;
    }

    private static void Open(ProcessStartInfo start, string where)
    {
        try
        {
            Process.Start(start);
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException)
        {
            // The note under the links says where the log is: it can be opened by hand.
            JegaLog.Caught(where, e);
        }
    }

    // With the key and token as typed, not yet saved. Awaited off Revit's thread, so Revit never freezes while the
    // services answer (up to 30 s each).
    private async Task Test(Button button)
    {
        button.IsEnabled = false;
        _test.Text = Strings.Data_Testing;
        _test.Foreground = Brushes.DimGray;
        try
        {
            var fetcher = new SiteFetcher(_key.Password, _token.Text);
            var results = await Task.Run(fetcher.Test);
            _test.Text = string.Join("\n", results.Select(r => r.Problem is not null ? Fill(Strings.Data_TestFailed, r.Service, r.Problem)
                : r.Via is not null ? Fill(Strings.Data_TestOkVia, r.Service, r.Via) : Fill(Strings.Data_TestOk, r.Service)));
            _test.Foreground = results.All(r => r.Problem is null) ? Brushes.DarkGreen : Brushes.Firebrick;
        }
        catch (Exception e)
        {
            // Each service's failure is in its result: what comes here is Jega's own.
            JegaLog.Caught("Settings: key test", e);
            _test.Text = Unexpected(e);
            _test.Foreground = Brushes.Firebrick;
        }
        finally
        {
            button.IsEnabled = true;
        }
    }

    public MachineOptions Read()
    {
        // The key protected again only when it changed: DPAPI gives a new text each time, which would rewrite the file for nothing.
        var key = _key.Password.Trim();
        return _machine with
        {
            DatafordelerKeyProtected = key == _startKey ? _machine.DatafordelerKeyProtected : Secret.Protect(key),
            AddressToken = _token.Text.Trim(),
        };
    }
}
