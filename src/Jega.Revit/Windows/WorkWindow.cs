using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using Jega.Core;
using Jega.Revit.Resources;
using static Jega.Revit.Ui;

namespace Jega.Revit;

// Work off Revit's thread (a fetch, a computation in Core) with its steps and Cancel (Esc), so Revit never freezes.
// The work must never call Revit's API, which only works on Revit's thread: everything it needs from the model is
// read before, and what it gives back is drawn after, on Revit's thread.
internal sealed class WorkWindow : Window
{
    // Work done by then shows no window: a small lot, or the Refresh before a command, mustn't flash one.
    private const int QuietMs = 300;

    private readonly CancellationTokenSource _cts = new();
    private readonly TextBlock _status;
    private readonly string _failed;
    private bool _closed;
    private object? _result;
    private WorkEnd _end = WorkEnd.Cancelled;

    // The result of $work, or null when it was cancelled or failed ($end; the window then said why, and the log has it).
    // $failed: what the window says has happened when the work failed (default: nothing was changed).
    public static T? Run<T>(string title, string doing, Func<IProgress<string>, CancellationToken, Task<T>> work, out WorkEnd end, string? failed = null) where T : class
    {
        var window = new WorkWindow(title, doing, failed ?? Strings.Work_NothingChanged);
        var steps = new Steps(window._status);
        var task = Task.Run(() => work(steps, window._cts.Token));
        if (Task.WaitAny([task], QuietMs) == 0 && task.IsCompletedSuccessfully)
        {
            // Never shown, but made: closed, or every quick Refresh leaves a window behind.
            window.Close();
            window._cts.Dispose();
            end = WorkEnd.Done;
            return task.Result;
        }
        window.Await(task);
        new WindowInteropHelper(window) { Owner = Process.GetCurrentProcess().MainWindowHandle };
        window.ShowDialog();
        // Cancel can close the window while a step that can't be cancelled still runs with the token.
        task.ContinueWith(_ => window._cts.Dispose(), TaskScheduler.Default);
        end = window._end;
        return window._result as T;
    }

    private WorkWindow(string title, string doing, string failed)
    {
        _failed = failed;
        Title = title;
        Width = 380;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        _status = new TextBlock { Text = doing, TextWrapping = TextWrapping.Wrap };
        Closing += (_, _) =>
        {
            _closed = true;
            _cts.Cancel();
        };
    }

    // Shown until $task ends: closed with its result, or with what went wrong and Close.
    private void Await<T>(Task<T> task)
    {
        var error = Error();
        var cancel = Button(Strings.Work_Cancel, 14);
        cancel.IsCancel = true;
        cancel.HorizontalAlignment = HorizontalAlignment.Right;
        cancel.Margin = new Thickness(0, 12, 0, 0);
        var root = new StackPanel { Margin = new Thickness(16) };
        root.Children.Add(_status);
        root.Children.Add(error);
        root.Children.Add(cancel);
        Content = root;
        Loaded += async (_, _) =>
        {
            try
            {
                var result = await task;
                // Closed (Cancel) while a step that can't be cancelled finished: nothing to show it in, the result dropped.
                if (_closed)
                {
                    return;
                }
                _result = result;
                _end = WorkEnd.Done;
                DialogResult = true;
            }
            catch (Exception e)
            {
                _end = WorkEnds.Of(e, _closed);
                // Closed (Cancel), a fault has nothing to show it in: the log only.
                if (e is not OperationCanceledException || _end == WorkEnd.Failed)
                {
                    JegaLog.Caught(Title, e);
                }
                if (_end == WorkEnd.Failed)
                {
                    _status.Text = _failed;
                    error.Text = Why(e);
                    cancel.Content = Strings.Work_Close;
                }
            }
        };
    }

    // Core's fraction done (0 to 1) as a step: $text with {0} in whole per cent, said only when that changes.
    public static IProgress<double> Percent(IProgress<string> steps, string text) => new Fraction(steps, text);

    // A step said from the work's thread, shown on the window's.
    private sealed class Steps(TextBlock status) : IProgress<string>
    {
        public void Report(string value) => status.Dispatcher.InvokeAsync(() => status.Text = value);
    }

    private sealed class Fraction(IProgress<string> steps, string text) : IProgress<double>
    {
        private int _said = -1;

        public void Report(double value)
        {
            var percent = (int)Math.Round(value * 100);
            if (Interlocked.Exchange(ref _said, percent) != percent)
            {
                steps.Report(Fill(text, percent));
            }
        }
    }
}
