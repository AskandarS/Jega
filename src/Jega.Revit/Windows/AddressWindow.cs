using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Jega.Core;
using Jega.Revit.Resources;
using static Jega.Revit.Ui;

namespace Jega.Revit;

// The address field with suggestions (AddressSearch): from 2 characters and a 200 ms pause, an answer for older text
// thrown away; ↓/↑ and Enter pick, a street fills in and waits for the house number. Load fetches here, on worker
// threads with its steps shown, so Revit never freezes; Cancel (or Esc) stops the fetch, a second one closes.
internal sealed class AddressWindow : Window
{
    // What the window fetched: the address's text and point (UTM32, m), the site and its terrain, and Grunden's facts as
    // the model keeps them (FetchedFacts JSON; null when not even their guard held, logged: the load goes on without them).
    public sealed record Fetched(string Address, double X, double Y, LoadedSite Site, TerrainGrid Grid, string? Facts);

    private readonly SiteFetcher _fetcher;
    private readonly ProjectOptions _options;
    private readonly System.Windows.Controls.TextBox _text = Field(410);
    private readonly ListBox _hits = new() { Height = 180, Margin = new Thickness(0, 8, 0, 0) };
    private readonly TextBlock _status = Error();
    private readonly Button _load = Button(Strings.Address_Load, 18);
    private readonly CheckBox _georeference = new()
    {
        Content = new TextBlock { Text = Strings.Address_Georeference, TextWrapping = TextWrapping.Wrap },
        Margin = new Thickness(0, 12, 0, 0),
    };
    private readonly DispatcherTimer _pause = new() { Interval = TimeSpan.FromMilliseconds(200) };
    private CancellationTokenSource? _search;
    private CancellationTokenSource? _fetch;
    // The fetcher's note that the field has left Adressevælger (SiteFetcher.AddressFallbackNote) is said once.
    private bool _fallbackSaid;

    public Fetched? Result { get; private set; }

    // The check box above Load: georeference to the address (the "shared" anchor), else Manual georeference.
    public bool Georeference => _georeference.IsChecked == true;

    // $georeference: the check box as it starts; $fixed: the site stands, so it only shows the project's choice, which
    // Settings changes (it moves the site plan, asked there).
    public AddressWindow(SiteFetcher fetcher, ProjectOptions options, bool georeference, bool @fixed)
    {
        _fetcher = fetcher;
        _options = options;
        _georeference.IsChecked = georeference;
        if (@fixed)
        {
            _georeference.IsEnabled = false;
            _georeference.ToolTip = Strings.Address_GeoreferenceKept;
            ToolTipService.SetShowOnDisabled(_georeference, true);
        }
        Title = Strings.Address_WindowTitle;
        Width = 460;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        _pause.Tick += (_, _) =>
        {
            _pause.Stop();
            _ = Search();
        };
        _text.TextChanged += (_, _) =>
        {
            _pause.Stop();
            if (_text.Text.Trim().Length < 2)
            {
                _search?.Cancel();
                _hits.Items.Clear();
                Say("");
            }
            else
            {
                _pause.Start();
            }
        };
        _text.PreviewKeyDown += Keys;
        _hits.MouseDoubleClick += (_, _) => Choose();
        _load.IsDefault = true;
        _load.Click += (_, _) => Choose();
        var cancel = Button(Strings.Address_Cancel, 14);
        cancel.IsCancel = true;
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
        buttons.Children.Add(_load);
        buttons.Children.Add(cancel);

        var root = new StackPanel { Margin = new Thickness(16) };
        root.Children.Add(new TextBlock { Text = Strings.Address_Field, Margin = new Thickness(0, 0, 0, 4) });
        root.Children.Add(_text);
        root.Children.Add(_hits);
        root.Children.Add(_status);
        root.Children.Add(_georeference);
        root.Children.Add(buttons);
        Content = root;
        Loaded += (_, _) =>
        {
            _text.Focus();
            _ = Task.Run(_fetcher.WarmUp);  // the connection ready by the second character
        };
        // While fetching, Cancel, Esc and the window's X stop the fetch and keep the window: nothing half loaded. Once
        // the site is had and only Grunden's facts are awaited, they skip the facts and the site loads without them.
        Closing += (_, e) =>
        {
            if (_fetch is not null)
            {
                _fetch.Cancel();
                e.Cancel = true;
                return;
            }
            _pause.Stop();
            _search?.Cancel();
        };
    }

    private void Say(string text, bool error = false)
    {
        _status.Text = text;
        _status.Foreground = error ? Brushes.Firebrick : Brushes.DimGray;
    }

    private void Keys(object sender, KeyEventArgs e)
    {
        var n = _hits.Items.Count;
        switch (e.Key)
        {
            case Key.Down when n > 0:
                _hits.SelectedIndex = Math.Min(_hits.SelectedIndex + 1, n - 1);
                break;
            case Key.Up when n > 0:
                _hits.SelectedIndex = Math.Max(_hits.SelectedIndex - 1, 0);
                break;
            case Key.Enter:
                Choose();
                break;
            default:
                return;
        }
        if (_hits.SelectedItem is { } item)
        {
            _hits.ScrollIntoView(item);
        }
        e.Handled = true;
    }

    private async Task Search()
    {
        _search?.Cancel();
        var cts = _search = new CancellationTokenSource();
        var text = _text.Text.Trim();
        try
        {
            var found = await Task.Run(() => _fetcher.SearchAddress(text, cts.Token), cts.Token);
            // Only what's still in the field.
            if (cts.IsCancellationRequested || _text.Text.Trim() != text)
            {
                return;
            }
            _hits.Items.Clear();
            foreach (var s in found)
            {
                _hits.Items.Add(new ListBoxItem { Content = s.Text, Tag = s });
            }
            _hits.SelectedIndex = found.Count > 0 ? 0 : -1;
            if (_fetcher.AddressFallbackNote is { } note && !_fallbackSaid)
            {
                _fallbackSaid = true;
                Say(note);
            }
            else
            {
                Say(found.Count == 0 ? Strings.Address_NoneFound : "");
            }
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
            // Not logged: a newer search took this one's place, or the window closed.
        }
        catch (Exception e)
        {
            // Logged also when a newer search took its place; said only by the one still in the field.
            JegaLog.Caught("address search", e);
            if (!cts.IsCancellationRequested && e is not OperationCanceledException)
            {
                Say(Ui.Why(e), true);
            }
        }
    }

    // The selected suggestion: a street fills the field and waits for the number; an address loads.
    private void Choose()
    {
        if (_fetch is not null)
        {
            return;
        }
        if (_hits.SelectedItem is not ListBoxItem { Tag: AddressSearch.Suggestion s })
        {
            Say(Strings.Address_Pick);
            return;
        }
        if (s.Id is null)
        {
            _text.Text = s.Fill;
            _text.CaretIndex = s.Caret;
            _text.Focus();
            return;
        }
        _ = Load(s.Id);
    }

    private async Task Load(string id)
    {
        _pause.Stop();
        _search?.Cancel();
        var cts = _fetch = new CancellationTokenSource();
        _text.IsEnabled = _hits.IsEnabled = _load.IsEnabled = false;
        var georeferenceEnabled = _georeference.IsEnabled;
        _georeference.IsEnabled = false;
        // Reported from the worker, shown here; a late one after a cancel is dropped.
        var progress = new Progress<string>(step =>
        {
            if (_fetch == cts)
            {
                Say(step);
            }
        });
        try
        {
            Result = await Fetch(id, progress, cts.Token);
            _fetch = null;
            DialogResult = true;
            return;
        }
        catch (OperationCanceledException)
        {
            // Not logged: the user's Cancel, which the window says.
            Say(Strings.Address_Cancelled);
        }
        catch (Exception e) when (e is FetchException or TerrainGridException)
        {
            JegaLog.Caught("Load from Address", e);
            Say(Fill(Strings.Address_NothingLoaded, e.Message), true);
        }
        catch (Exception e)
        {
            // Never left fetching: Closing would refuse every close and Revit's modal window could never go.
            JegaLog.Caught("Load from Address", e);
            Say(Fill(Strings.Address_NothingLoaded, Ui.Unexpected(e)), true);
        }
        // Nothing loaded (said above): the facts, if still on their way, aren't waited for or asked for any more.
        cts.Cancel();
        _fetch = null;
        _text.IsEnabled = _hits.IsEnabled = _load.IsEnabled = true;
        _georeference.IsEnabled = georeferenceEnabled;
        _text.Focus();
    }

    // On the window's thread, each call on a worker; $progress shows the site's steps.
    private async Task<Fetched> Fetch(string id, IProgress<string> progress, CancellationToken ct)
    {
        Say(Strings.Address_StepAddress);
        var (address, x, y) = await Task.Run(() => _fetcher.AddressPoint(id, ct), ct);
        Say(Strings.Address_StepLot);
        var lot = await Task.Run(() => _fetcher.Lot(x, y, ct), ct);
        var cell = Cell(lot);
        // The site measured from the project's origin, the address point rounded (ModelState.Origin).
        var look = SiteplanDxf.Look.Of(_options, address, Core.Language.Current, ProjectOrigin.Of(x, y));
        var siteFetch = Task.Run(() => _fetcher.Fetch(x, y, look, _options.SiteplanMarginM, progress, ct, lot, cell), ct);
        // Grunden's facts beside it, on their own: a source that fails is said on its line in Grunden, never
        // here (SiteFactsFetch), so the site plan and the terrain come whatever Plandata and BBR do.
        var facts = Task.Run(() => _fetcher.FetchFacts(new SiteAddress(address, x, y, null), note => Core.Log.Info(note), ct), ct);
        var site = await siteFetch;
        var grid = await Task.Run(() => TerrainGrid.Parse(site.Csv), ct);
        if (!facts.IsCompleted)
        {
            Say(Strings.Address_StepFacts);
        }
        return new Fetched(address, x, y, site, grid, await FactsOrSkipped(facts));
    }

    // A lot larger than one call of the height model (about 150 m): the user chooses the grid, or stops here.
    private static double Cell(List<PointM> lot)
    {
        var cell = HeightCells.Size;
        if (HeightPlan.PlanTerrain(lot, cell).Parts <= 1)
        {
            return cell;
        }
        return GridChoice(lot) ?? throw new OperationCanceledException();
    }

    // The site plan and the terrain are had: a cancel now skips only the facts, it doesn't throw the site
    // away. The receipt says the facts are missing (or kept, for the same address).
    private static async Task<string?> FactsOrSkipped(Task<FetchedFacts> facts)
    {
        try
        {
            return await FactsJson(facts);
        }
        catch (OperationCanceledException)
        {
            Core.Log.Info("Load from Address: the site facts were cancelled; the site is loaded without them");
            return null;
        }
    }

    // The facts as the model keeps them, or null when even their guard fell over (a fault, logged): the load goes
    // on, and Site Facts says to load again. A cancel is the load's.
    private static async Task<string?> FactsJson(Task<FetchedFacts> facts)
    {
        try
        {
            return (await facts).ToJson();
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception e)
        {
            Core.Log.Escaped("Load from Address: facts", e);
            return null;
        }
    }

    // A lot larger than one call: its size, and the grids that fit (the finest first, at most three), to choose from.
    // Null = cancel. None fits (over about 3.5 km): a FetchException saying so.
    private static double? GridChoice(List<PointM> lot)
    {
        var (w, h) = (lot.Max(p => p.X) - lot.Min(p => p.X), lot.Max(p => p.Y) - lot.Min(p => p.Y));
        var plans = HeightPlan.Cells.Select(c => HeightPlan.PlanTerrain(lot, c)).Where(p => p.Fits).Take(3).ToList();
        if (plans.Count == 0)
        {
            throw new FetchException(Fill(Strings.Address_LotTooLarge, w, h, HeightPlan.MaxPoints));
        }
        var choices = plans.Select((p, k) => (
            Fill(k == 0 && p.Cell == HeightCells.Size ? Strings.Address_GridOwn : Strings.Address_Grid, p.Cell),
            (string?)Fill(p.Cell == HeightCells.Size ? Strings.Address_GridPoints : Strings.Address_GridResampled, p.Points, p.Parts))).ToList();
        return Ui.Ask(Fill(Strings.Address_LargeLot, w, h), Strings.Address_LargeLotContent, choices) is { } i ? plans[i].Cell : null;
    }
}
