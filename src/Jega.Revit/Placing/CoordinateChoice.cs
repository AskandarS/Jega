using Autodesk.Revit.DB;
using Jega.Core;
using Jega.Revit.Resources;
using static Jega.Revit.Ui;

namespace Jega.Revit;

// Where Load from Address puts a site, asked before anything is changed: another address than the one loaded before.
// Also Settings leaving Manual georeference in a project with coordinates of its own (ExistingCoordinates).
internal static class CoordinateChoice
{
    // $Options' anchor is written with the site (StoreSite), not here, so a cancelled load leaves it. $Restart: placed
    // afresh, not where the old one was. $Lines go in the receipt's details; $Info is shown.
    public sealed record Choice(ProjectOptions Options, bool NewAddress, bool Restart, bool SetCoordinates, List<string> Lines, List<string> Info);

    // The questions for the address at ($x, $y), UTM32 m, with $old the site loaded before; null = cancel.
    public static Choice? Ask(Document doc, ModelState state, ProjectOptions options, SiteData? old, string address, double x, double y)
    {
        // Another address than the one loaded before (its point more than 1 m off). The old site plan's place was fitted
        // to its own lot: ask. The context is in mm from the old site's 0,0: it goes, whatever the answer.
        var restart = false;
        var lines = new List<string>();
        // What happened to the coordinates (moved origin, Manual georeference on, fitted): shown, not in the details.
        var info = new List<string>();
        var place = AnchorPoint.Describe(options);
        var newAddress = AddressMove.IsNew(old is { AddressE: { } oldE, AddressN: { } oldN } ? new PointM(oldE, oldN) : null, x, y);
        if (newAddress && state.Frame is not null)
        {
            // Real coordinates: beside the old one by them, the project's origin moved here, or (far off) Manual
            // georeference: on the Project Base Point, the coordinates left to the old address.
            var shared = options.SiteAnchor == ProjectOptions.AnchorShared;
            if (shared)
            {
                var away = AddressMove.Away(new PointM(old!.AddressE!.Value, old.AddressN!.Value), x, y);
                if (NewAddressUtm(old.Address, address, away, SharedCoordinates.Fits(doc, x, y), SharedCoordinates.HasLinks(doc)) is not { } chosen)
                {
                    return null;
                }
                restart = AddressLoad.Restarts(chosen);
                if (chosen == NewPlace.Manual)
                {
                    // Written with the site (StoreSite).
                    options = options with { SiteAnchor = ProjectOptions.AnchorBase };
                    info.Add(Strings.Placement_ManualOn);
                }
            }
            else if (NewAddress(old!.Address, address, place) is { } answer)
            {
                restart = answer;
            }
            else
            {
                return null;
            }
            if (restart && !shared)
            {
                lines.Add(Fill(Strings.Address_NewAddress, old.Address, place));
            }
        }
        // Real coordinates, ticked in the window for the first site in a project with coordinates of its own (a
        // template's, a surveyor's): placed by them if they place this address already, else Jega's set over them.
        var setCoordinates = AddressMove.SetCoordinates(options.SiteAnchor == ProjectOptions.AnchorShared, state.Frame is not null,
            SharedCoordinates.HasCoordinates(doc), SharedCoordinates.Fits(doc, x, y));
        if (setCoordinates == false)
        {
            info.Add(Strings.Placement_FitsCoordinates);
        }
        return new Choice(options, newAddress, restart, setCoordinates == true, lines, info);
    }

    // A new address in a project with a site plan: true = start where the address point lands, false = keep the old
    // place, null = cancel.
    private static bool? NewAddress(string before, string now, string place) =>
        Ui.AskYesNo(Strings.Address_NewAsk, Fill(Strings.Address_NewAskContent, before, now),
            (Strings.Address_NewFresh, Fill(Strings.Address_NewFreshNote, place)), (Strings.Address_NewKeep, Strings.Address_NewKeepNote),
            Strings.Address_NewCancel);

    // $fits: within 10 km of the internal origin (SharedCoordinates.Fits). $links move with the origin, so the dialog
    // says so. Null: cancelled.
    private static NewPlace? NewAddressUtm(string before, string now, double away, bool fits, bool links)
    {
        // The same in the text and on the button ("43,1 km").
        var distance = AddressMove.InMetres(away) ? Fill(Strings.Address_DistanceM, away) : Fill(Strings.Address_DistanceKm, away / 1000);
        var content = Fill(Strings.Address_NewAwayContent, before, now, distance);
        var origin = (Strings.Address_NewOrigin,
            (string?)(links ? $"{Strings.Address_NewOriginNote} {Strings.Address_NewOriginLinks}" : Strings.Address_NewOriginNote));
        var choices = AddressLoad.NewPlaces(fits).Select(p => (Place: p, Link: p switch
        {
            NewPlace.Beside => (Strings.Address_NewBeside, Fill(Strings.Address_NewBesideNote, distance)),
            NewPlace.MoveOrigin => origin,
            _ => (Strings.Location_Manual, (string?)Strings.Address_NewManualNote),
        })).ToArray();
        return Ui.Ask(Strings.Address_NewAsk,
            fits && AddressMove.InMetres(away) ? content
                : $"{content}\n\n{(fits ? Fill(Strings.Address_NewFar, away / 1000) : Strings.Address_NewTooFar)}",
            [.. choices.Select(c => c.Link)], Strings.Address_NewCancel) is { } i ? choices[i].Place : null;
    }

    // True = set Jega's coordinates over the project's own, false = keep them and follow, null = cancel. Each choice
    // says how far the site moves and turns ($moves), so neither surprises; keeping coordinates that aren't UTM32
    // turns Manual georeference on, offered only $orManual.
    public static bool? ExistingCoordinates((double? Apart, (double M, double Deg)? ToTheirs, (double M, double Deg)? ToBase) moves,
        bool links, string footer, bool orManual)
    {
        var fits = moves.Apart is not null;
        // False: keep them, offered only where they fit or $orManual. Where they don't fit, the site doesn't follow
        // them: the link says Manual georeference.
        var choices = new List<(bool Set, (string, string?) Link)>();
        if (fits || orManual)
        {
            choices.Add((false, (fits ? Strings.Address_FitCoordinates : Strings.Location_Manual,
                !fits ? Strings.Address_FitCoordinatesManualNote
                : moves.ToTheirs is var (m, deg) ? Moved(Strings.Address_FitCoordinatesMoveNote, Strings.Address_FitCoordinatesStayNote, m, deg)
                : Fill(Strings.Address_FitCoordinatesNote, moves.Apart!.Value))));
        }
        // Set over them: the site onto the Project Base Point; links placed by them move as far as their place for the
        // address is from it (another system's: just that they move; not at all: nothing said).
        var set = moves.ToBase is var (bm, bdeg) ? Moved(Strings.Address_SetCoordinatesMoveNote, Strings.Address_SetCoordinatesStayNote, bm, bdeg)
            : Strings.Address_SetCoordinatesNote;
        var linksMove = moves.Apart is not { } shift ? Strings.Address_NewOriginLinks
            : AddressMove.LinksMove(shift) ? Fill(Strings.Address_SetCoordinatesLinks, shift) : null;
        choices.Add((true, (Strings.Address_SetCoordinates, links && linksMove is not null ? $"{set} {linksMove}" : set)));
        return Ui.Ask(Strings.Address_HasCoordinates,
            moves.Apart is { } apart ? Fill(Strings.Address_HasCoordinatesFit, apart) : Strings.Address_HasCoordinatesOther,
            [.. choices.Select(c => c.Link)], footer) is { } i ? choices[i].Set : null;
    }
}
