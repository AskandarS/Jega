namespace Jega.Core;

/// <summary>A floor plan of the project: its view's and its level's ids. $Preferred false: a dependent view, or one
/// hiding imports (itself or by its template), taken only when its level has no other plan.</summary>
public sealed record PlanView(string Id, string LevelId, bool Preferred = true);

/// <summary>Which plan view the site plan is imported in, from the level Settings chose (ProjectOptions.SiteplanLevel).</summary>
public static class SiteplanView
{
    /// <summary>A plan of $level: $fallback when it is one (the active view, the old import's), else the first of
    /// $plans, a preferred one first. No level chosen, or none of its plans: $fallback, $NoPlan when one was chosen.</summary>
    public static (string? Id, bool NoPlan) For(string level, PlanView? fallback, IReadOnlyList<PlanView> plans)
    {
        if (level.Length == 0)
        {
            return (fallback?.Id, false);
        }
        // The view the user stands in, or the plan's own, before another plan of the same level.
        if (fallback?.LevelId == level)
        {
            return (fallback.Id, false);
        }
        var onLevel = plans.Where(p => p.LevelId == level).ToList();
        return (onLevel.FirstOrDefault(p => p.Preferred) ?? onLevel.FirstOrDefault()) is { } plan ? (plan.Id, false) : (fallback?.Id, true);
    }

    /// <summary>The plan a redraw made "Only in that plan" goes in without a view of its own: of $level (null: any), a
    /// preferred one, $active first; else $active, else any of the level's, else any.</summary>
    public static string? ViewOnly(string? level, PlanView? active, IReadOnlyList<PlanView> plans)
    {
        var onLevel = level is null ? plans : plans.Where(p => p.LevelId == level).ToList();
        var activeOn = active is not null && (level is null || active.LevelId == level) ? active : null;
        return (activeOn is { Preferred: true } ? activeOn : onLevel.FirstOrDefault(p => p.Preferred)
            ?? activeOn ?? onLevel.FirstOrDefault() ?? active ?? plans.FirstOrDefault())?.Id;
    }

    /// <summary>Whether the import, standing in $current (its own view), belongs in $chosen (For's): then it is drawn
    /// again there, as when its turn doesn't fit, and the turn is worked out for $chosen.</summary>
    public static bool Moves(string? current, string chosen) => chosen != current;

    /// <summary>The stored $level when it is none of $levels any more: Settings shows it as gone, so "the active view"
    /// can be chosen instead of seeming chosen already.</summary>
    public static bool Gone(string level, IReadOnlyList<LevelChoice> levels) => level.Length > 0 && levels.All(l => l.Id != level);

    /// <summary>The level read back at OK: the stored one unless the user chose ($touched), so a level gone since isn't
    /// turned into "the active view" (and a redraw) by an untouched OK.</summary>
    public static string Read(string stored, string? chosen, bool touched) => touched ? chosen ?? "" : stored;
}
