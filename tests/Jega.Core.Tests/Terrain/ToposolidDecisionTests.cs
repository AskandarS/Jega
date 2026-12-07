namespace Jega.Core.Tests;

// Whether Generate Terrain and Refresh keep the Toposolid made before, move it along, or make it again: making it again
// takes the spot elevations, dimensions and tags on it along. Revit's part (Follow, Keep) is faked: it follows or
// refuses, and keeps or can't.
public class ToposolidDecisionTests
{
    // What Kept did: the place it followed from, the DVR90 it asked Keep to keep it at, kept, and why it was made again
    // (to the log); the shape recorded, which Follow and Keep record again, and whether it was edited by hand.
    private sealed record Outcome(string? FollowedFrom, double? KeepAt, bool Kept, string? MadeAgain, string? Shape, bool Edited);

    // Kept's decision as ExistingToposolid.cs takes it, with Follow and Keep faked: $followRefused is Follow's problem
    // (null: followed), $keeps whether Keep could keep or move it.
    private static Outcome Decide((string Inputs, double Dvr90Mm)? record, string siteInputs, string place, string shapeNow,
        bool fromButton, string? followRefused = null, bool keeps = true)
    {
        var inputs = ToposolidInputs.Inputs(siteInputs, place);
        var decision = ToposolidDecision.Read(record, siteInputs, place);
        var edited = decision.Edited(() => shapeNow);
        var followedFrom = decision.FollowFrom;
        if (followedFrom is not null)
        {
            decision = followRefused is null ? decision.Followed(inputs) : decision.Refused(followRefused);
        }
        decision = decision.After(fromButton, edited);
        var keepAt = decision.KeepAt(inputs);
        if (keepAt is not null && keeps)
        {
            return new(followedFrom, keepAt, true, null, decision.Shape, edited);
        }
        return new(followedFrom, keepAt, false, decision.MadeAgain(inputs), decision.Shape, edited);
    }

    private const string Site = "A1B2", Here = "1000,2000,12.5", There = "-500,0,0", Shape = "4:0,10,20,30", ByHand = "5:0,10,20,30,40";

    private static (string, double) Made(string site = Site, string place = Here, string? shape = Shape, double dvr90Mm = 12_000) =>
        (shape is null ? ToposolidInputs.Inputs(site, place) : ToposolidInputs.Record(ToposolidInputs.Inputs(site, place), shape), dvr90Mm);

    [Fact]
    public void None_recorded_is_made_again()
    {
        Assert.Equal(new Outcome(null, null, false, "no inputs recorded", null, false), Decide(null, Site, Here, Shape, fromButton: false));
        Assert.Equal(new Outcome(null, null, false, "no inputs recorded", null, false), Decide(null, Site, Here, Shape, fromButton: true));
    }

    [Fact]
    public void The_same_inputs_keep_it_at_the_dvr90_it_was_made_at()
    {
        Assert.Equal(new Outcome(null, 12_000, true, null, Shape, false), Decide(Made(), Site, Here, Shape, fromButton: false));
        Assert.Equal(new Outcome(null, 12_000, true, null, Shape, false), Decide(Made(), Site, Here, Shape, fromButton: true));
        // Recorded before shapes were: never taken for edited.
        Assert.Equal(new Outcome(null, 12_000, true, null, null, false), Decide(Made(shape: null), Site, Here, ByHand, fromButton: true));
    }

    // Only Revit 0's DVR90 changed: kept, and Keep moves it up or down from the DVR90 recorded.
    [Fact]
    public void Only_the_dvr90_changed_is_moved_up_or_down()
    {
        Assert.Equal(new Outcome(null, 11_000, true, null, Shape, false), Decide(Made(dvr90Mm: 11_000), Site, Here, Shape, fromButton: false));
        Assert.Equal(new Outcome(null, 11_000, false, "couldn't be moved up or down", Shape, false),
                     Decide(Made(dvr90Mm: 11_000), Site, Here, Shape, fromButton: false, keeps: false));
    }

    // Moved, it wasn't the terrain any more (ToposolidCheck.StillTheTerrain): the log says how far the level went, what
    // the Toposolid was moved back by, and how far off it was after, so the cause can be found from a report.
    [Fact]
    public void Not_the_terrain_after_the_move_says_how_far_it_went_and_how_far_off_it_was()
    {
        var inputs = ToposolidInputs.Inputs(Site, Here);
        var decision = ToposolidDecision.Read(Made(dvr90Mm: 11_000), Site, Here);
        Assert.Equal("couldn't be moved up or down: it was to go up 1000 mm (Revit 0's DVR90) and its level up 11230 mm; "
                     + "it was moved back down 11228.5 mm (the median); after it 38 of 40 edge points measured, median +3 mm, "
                     + "worst vertex on the edge -512.3 mm (+ = above the terrain)",
                     decision.NotTheTerrain(1000, 11_230.04, -11_228.5, 2.96, 38, 40, -512.34).MadeAgain(inputs));
        // Down, no level before (made), none measured, and a hair either side of 0 is 0.
        Assert.Equal("couldn't be moved up or down: it was to go down 250 mm (Revit 0's DVR90) and its level made; "
                     + "it was moved back 0 mm (the median); after it 0 of 40 edge points measured, median 0 mm, "
                     + "worst vertex on the edge 0 mm (+ = above the terrain)",
                     decision.NotTheTerrain(-250, null, -0.01, 0.01, 0, 40, 0).MadeAgain(inputs));
        Assert.Contains("worst vertex on the edge +20.5 mm", decision.NotTheTerrain(0, 0, 0, 0, 40, 40, 20.5).MadeAgain(inputs));
        Assert.Contains("it was to go 0 mm (Revit 0's DVR90) and its level 0 mm;", decision.NotTheTerrain(0, 0, 0, 0, 40, 40, 20.5).MadeAgain(inputs));
    }

    [Fact]
    public void New_inputs_are_made_again_wherever_the_site_is()
    {
        const string changed = "what it is made from changed (lot, terrain, spacing or thickness)";
        Assert.Equal(new Outcome(null, null, false, changed, Shape, false), Decide(Made(), "C3D4", Here, Shape, fromButton: false));
        Assert.Equal(new Outcome(null, null, false, changed, Shape, false), Decide(Made(place: There), "C3D4", Here, Shape, fromButton: false));
    }

    // Made by an earlier Jega with all points ($earlierSiteInputs): made again once, and said why, so the receipt
    // doesn't say the lot or the terrain changed. Anything else changed is said as it is.
    [Fact]
    public void Made_by_an_earlier_Jega_is_made_again_and_said_so()
    {
        var decision = ToposolidDecision.Read(Made(site: "OLD"), Site, Here, earlierSiteInputs: "OLD");
        Assert.True(decision.Earlier);
        Assert.Null(decision.KeepAt(ToposolidInputs.Inputs(Site, Here)));
        Assert.Equal("made by an earlier Jega with all points, now thinned", decision.MadeAgain(ToposolidInputs.Inputs(Site, Here)));
        Assert.False(ToposolidDecision.Read(Made(site: "C3D4"), Site, Here, earlierSiteInputs: "OLD").Earlier);
        Assert.False(ToposolidDecision.Read(Made(), Site, Here, earlierSiteInputs: Site).Earlier);
        Assert.Equal(12_000, ToposolidDecision.Read(Made(), Site, Here, earlierSiteInputs: Site).KeepAt(ToposolidInputs.Inputs(Site, Here)));
    }

    // Asked before an earlier Jega's Toposolid with something on it is made again, the question says that, not that the
    // lot or the terrain changed; kept, it is recorded as made now at its own place, so neither Refresh nor the button
    // asks again, and a move since is still followed.
    [Fact]
    public void An_earlier_Jega_s_Toposolid_kept_when_asked_is_not_asked_about_again()
    {
        Assert.Equal(RemakeQuestion.Earlier, ToposolidDecision.Ask(fromButton: false, edited: false, lost: 2, earlier: true));
        Assert.Equal(RemakeQuestion.Earlier, ToposolidDecision.Ask(fromButton: true, edited: false, lost: 2, earlier: true));
        Assert.Equal(RemakeQuestion.Changed, ToposolidDecision.Ask(fromButton: false, edited: false, lost: 2, earlier: false));
        Assert.Equal(RemakeQuestion.None, ToposolidDecision.Ask(fromButton: false, edited: false, lost: 0, earlier: true));
        // Edited by hand, the button says so first.
        Assert.Equal(RemakeQuestion.Edited, ToposolidDecision.Ask(fromButton: true, edited: true, lost: 0, earlier: true));
        Assert.Equal(RemakeQuestion.Earlier, ToposolidDecision.Ask(fromButton: false, edited: true, lost: 0, earlier: true));

        var earlier = ToposolidDecision.Read(Made(site: "OLD"), Site, Here, earlierSiteInputs: "OLD");
        var kept = earlier.KeptEarlier(Site, RemakeQuestion.Earlier);
        Assert.Equal(ToposolidInputs.Inputs(Site, Here), kept);
        Assert.Equal(new Outcome(null, 12_000, true, null, Shape, false),
                     Decide((ToposolidInputs.Record(kept!, Shape), 12_000), Site, Here, Shape, fromButton: true));
        var keptThere = ToposolidDecision.Read(Made(site: "OLD", place: There), Site, Here, earlierSiteInputs: "OLD")
            .KeptEarlier(Site, RemakeQuestion.Earlier);
        Assert.Equal(There, Decide((ToposolidInputs.Record(keptThere!, Shape), 12_000), Site, Here, Shape, fromButton: false).FollowedFrom);
        // Kept when asked about hand edits, it is asked about again; any other is made again as it would be.
        Assert.Null(earlier.KeptEarlier(Site, RemakeQuestion.Edited));
        Assert.Null(ToposolidDecision.Read(Made(site: "C3D4"), Site, Here, earlierSiteInputs: "OLD").KeptEarlier(Site, RemakeQuestion.Changed));
    }

    [Fact]
    public void A_new_place_is_followed_then_kept()
    {
        Assert.Equal(new Outcome(There, 12_000, true, null, Shape, false), Decide(Made(place: There), Site, Here, Shape, fromButton: false));
        Assert.Equal(new Outcome(There, 12_000, false, "couldn't be moved up or down", Shape, false),
                     Decide(Made(place: There), Site, Here, Shape, fromButton: false, keeps: false));
    }

    // The same place written another way (a rounded -0.4 mm is "-0"): nothing to follow, kept as it is. A real move of
    // a millimetre or a turn of 0.002° is still followed.
    [Fact]
    public void The_same_place_written_another_way_is_kept_without_following()
    {
        Assert.Equal(new Outcome(null, 12_000, true, null, Shape, false),
                     Decide(Made(place: "0,0,21.752"), Site, "0,-0,21.752", Shape, fromButton: false));
        Assert.Equal(new Outcome(null, 12_000, true, null, Shape, false),
                     Decide(Made(place: "-0,0,21.752"), Site, "0,0,21.752", Shape, fromButton: true));
        Assert.Equal("1000,2000,12.5", Decide(Made(), Site, "1001,2000,12.5", Shape, fromButton: false).FollowedFrom);
        Assert.Equal("1000,2000,12.5", Decide(Made(), Site, "1000,2000,12.502", Shape, fromButton: false).FollowedFrom);
    }

    [Fact]
    public void A_new_place_revit_refuses_is_made_again_and_says_why()
    {
        Assert.Equal(new Outcome(There, null, false, $"couldn't follow the site from {There} to {Here}: edge points on a vertex: 1 of 40", Shape, false),
                     Decide(Made(place: There), Site, Here, Shape, fromButton: false, followRefused: "edge points on a vertex: 1 of 40"));
    }

    // The button on a shape changed by hand: made again (asked first); Refresh keeps it, with what was done by hand.
    [Fact]
    public void Changed_by_hand_the_button_makes_it_again_and_refresh_keeps_it()
    {
        const string byHand = "Generate Terrain on a shape changed by hand";
        Assert.Equal(new Outcome(null, null, false, byHand, Shape, true), Decide(Made(), Site, Here, ByHand, fromButton: true));
        Assert.Equal(new Outcome(null, 12_000, true, null, Shape, true), Decide(Made(), Site, Here, ByHand, fromButton: false));
        // Followed first, then made again all the same; a move refused is said with it.
        Assert.Equal(new Outcome(There, null, false, byHand, Shape, true), Decide(Made(place: There), Site, Here, ByHand, fromButton: true));
        Assert.Equal(new Outcome(There, null, false, $"{byHand}; couldn't follow the site from {There} to {Here}: refused", Shape, true),
                     Decide(Made(place: There), Site, Here, ByHand, fromButton: true, followRefused: "refused"));
        Assert.Equal(new Outcome(null, null, false, $"{byHand}; what it is made from changed (lot, terrain, spacing or thickness)", Shape, true),
                     Decide(Made(), "C3D4", Here, ByHand, fromButton: true));
        // A turn's float noise (a centimetre) isn't by hand.
        Assert.Equal(new Outcome(null, 12_000, true, null, Shape, false), Decide(Made(), Site, Here, "4:0,11,19,30", fromButton: true));
    }

    // The shape now is read only when one is recorded: reading it is costly, and Revit can refuse.
    [Fact]
    public void The_shape_now_is_read_only_when_one_is_recorded()
    {
        static string Refused() => throw new InvalidOperationException("Revit refused the shape");
        Assert.False(ToposolidDecision.Read(null, Site, Here).Edited(Refused));
        Assert.False(ToposolidDecision.Read(Made(shape: null), Site, Here).Edited(Refused));
        Assert.Throws<InvalidOperationException>(() => ToposolidDecision.Read(Made(), Site, Here).Edited(Refused));
    }

    // Made without the points Revit refused after Create (recorded Coarse): made again at the next run though nothing
    // changed, from the button and from Refresh, never followed or kept; a hand edit is still told.
    [Fact]
    public void A_coarse_Toposolid_is_made_again()
    {
        const string coarse = "made coarse: Revit refused the points added after Create";
        (string, double) Coarse(string place) =>
            (ToposolidInputs.Record(ToposolidInputs.Coarse(ToposolidInputs.Inputs(Site, place)), Shape), 12_000);
        Assert.Equal(new Outcome(null, null, false, coarse, Shape, false), Decide(Coarse(Here), Site, Here, Shape, fromButton: false));
        Assert.Equal(new Outcome(null, null, false, coarse, Shape, false), Decide(Coarse(Here), Site, Here, Shape, fromButton: true));
        Assert.Equal(new Outcome(null, null, false, coarse, Shape, false), Decide(Coarse(There), Site, Here, Shape, fromButton: false));
        Assert.True(Decide(Coarse(Here), Site, Here, ByHand, fromButton: false).Edited);
        Assert.True(ToposolidDecision.Read(Coarse(Here), Site, Here).Coarse);
        Assert.False(ToposolidDecision.Read(Made(), Site, Here).Coarse);
        Assert.False(ToposolidInputs.IsCoarse(ToposolidInputs.Inputs(Site, Here)));
    }

    // Recorded in a form without a place ("site@place"): never followed, made again.
    [Fact]
    public void Inputs_in_another_form_are_made_again()
    {
        Assert.Equal(new Outcome(null, null, false, "its inputs recorded in another form", null, false),
                     Decide(("A1B2", 12_000), Site, Here, Shape, fromButton: false));
        Assert.Equal(new Outcome(null, null, false, "its inputs recorded in another form", Shape, false),
                     Decide(("A1B2#" + Shape, 12_000), Site, Here, Shape, fromButton: false));
    }
}
