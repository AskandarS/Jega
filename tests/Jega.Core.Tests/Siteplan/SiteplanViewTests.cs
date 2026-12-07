namespace Jega.Core.Tests;

public class SiteplanViewTests
{
    private static readonly PlanView Ground = new("plan-ground", "level-ground");
    private static readonly PlanView GroundToo = new("plan-ground-2", "level-ground");
    private static readonly PlanView First = new("plan-first", "level-first");
    private static readonly PlanView[] Plans = [Ground, GroundToo, First];

    [Fact]
    public void Without_a_level_chosen_it_stays_in_the_view_it_would_be_in()
    {
        Assert.Equal(("plan-first", false), SiteplanView.For("", First, Plans));
        Assert.Equal(((string?)null, false), SiteplanView.For("", null, Plans));
    }

    [Fact]
    public void A_chosen_level_takes_its_plan_not_the_active_view()
    {
        Assert.Equal(("plan-ground", false), SiteplanView.For("level-ground", First, Plans));
        // No active plan at all (a 3D view, a deleted import's redraw): the level's plan still.
        Assert.Equal(("plan-first", false), SiteplanView.For("level-first", null, Plans));
    }

    [Fact]
    public void The_view_it_would_be_in_wins_among_the_level_s_plans()
    {
        Assert.Equal(("plan-ground-2", false), SiteplanView.For("level-ground", GroundToo, Plans));
    }

    // An import made "Only in that plan" is seen there alone: the user's view only when it shows imports, else a plan
    // of its level that does.
    [Fact]
    public void Only_in_that_plan_takes_a_plan_that_shows_it()
    {
        var hiding = new PlanView("plan-ground-hiding", "level-ground", Preferred: false);
        Assert.Equal("plan-ground-2", SiteplanView.ViewOnly("level-ground", GroundToo, [hiding, Ground, GroundToo]));
        Assert.Equal("plan-ground", SiteplanView.ViewOnly("level-ground", hiding, [hiding, Ground, First]));
        // From 3D (no active plan): the level's first that shows it, not Revit's first.
        Assert.Equal("plan-ground", SiteplanView.ViewOnly("level-ground", null, [hiding, Ground, First]));
        // The level has none that shows it: the user's view on it, then any of its plans.
        Assert.Equal("plan-ground-hiding", SiteplanView.ViewOnly("level-ground", hiding, [First, hiding]));
        Assert.Equal("plan-ground-hiding", SiteplanView.ViewOnly("level-ground", First, [First, hiding]));
        // No level to go by (a deleted import): any plan that shows it.
        Assert.Equal("plan-first", SiteplanView.ViewOnly(null, hiding, [hiding, First]));
    }

    // A dependent view or one hiding imports, listed first by Revit, would show the import cropped or not at all.
    [Fact]
    public void A_dependent_or_import_hiding_plan_is_taken_only_when_the_level_has_no_other()
    {
        var dependent = new PlanView("plan-ground-dependent", "level-ground", Preferred: false);
        Assert.Equal(("plan-ground", false), SiteplanView.For("level-ground", First, [dependent, Ground, First]));
        Assert.Equal(("plan-ground-dependent", false), SiteplanView.For("level-ground", First, [dependent, First]));
        // The view the user stands in, or the import's own, still wins.
        Assert.Equal(("plan-ground-dependent", false), SiteplanView.For("level-ground", dependent, [dependent, Ground]));
    }

    [Fact]
    public void A_level_without_a_plan_falls_back_and_says_so()
    {
        Assert.Equal(("plan-first", true), SiteplanView.For("level-roof", First, Plans));
        Assert.Equal(((string?)null, true), SiteplanView.For("level-roof", null, []));
    }

    // Left in the fallback while the level had no plan (or moved by hand): once it has one, Refresh moves it there,
    // so a turn worked out for that plan isn't measured against the view the import is in.
    [Fact]
    public void An_import_in_another_view_than_the_chosen_level_s_plan_moves()
    {
        var chosen = SiteplanView.For("level-ground", First, Plans).Id!;
        Assert.True(SiteplanView.Moves(First.Id, chosen));
        Assert.True(SiteplanView.Moves(null, chosen));
        // No level, or one without a plan: the import's own view, so it stays (and isn't drawn again every time).
        Assert.False(SiteplanView.Moves(First.Id, SiteplanView.For("", First, Plans).Id!));
        Assert.False(SiteplanView.Moves(First.Id, SiteplanView.For("level-roof", First, Plans).Id!));
        Assert.False(SiteplanView.Moves(Ground.Id, chosen));
    }

    [Fact]
    public void A_stored_level_gone_since_is_shown_as_gone()
    {
        LevelChoice[] levels = [new("level-ground", "Level 0", 0), new("level-first", "Level 1", 3000)];
        Assert.True(SiteplanView.Gone("level-gone", levels));
        Assert.False(SiteplanView.Gone("level-first", levels));
        Assert.False(SiteplanView.Gone("", levels));
    }

    [Fact]
    public void An_untouched_ok_keeps_the_stored_level_even_one_gone()
    {
        Assert.Equal("level-gone", SiteplanView.Read("level-gone", "", touched: false));
        Assert.Equal("", SiteplanView.Read("level-gone", "", touched: true));
        Assert.Equal("level-first", SiteplanView.Read("", "level-first", touched: true));
        Assert.Equal("", SiteplanView.Read("level-first", null, touched: true));
    }

    [Fact]
    public void A_model_without_the_setting_imports_in_the_active_view()
    {
        Assert.Equal("", ProjectOptions.FromJson("""{"ToposolidThicknessMm":250}""").SiteplanLevel);
        Assert.Equal("", ProjectOptions.FromJson("""{"SiteplanLevel":null}""").SiteplanLevel);
        Assert.Equal("a-level", ProjectOptions.FromJson(new ProjectOptions { SiteplanLevel = "a-level" }.ToJson()).SiteplanLevel);
    }
}
