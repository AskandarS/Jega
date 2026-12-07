namespace Jega.Core;

/// <summary>How Settings › Levels sets Revit's 0: absolute levels, a typed floor level, or a terrain point on a level.</summary>
public enum LevelsWay { Absolute, Relative, OnLevel }

/// <summary>Why a terrain point on a level can't be chosen: no terrain points, or no levels.</summary>
public enum OnLevelMissing { Terrain, Levels }

/// <summary>What the amber line says: the level set last time is gone, its terrain point is gone, or its height moved.</summary>
public enum LevelsDrift { None, LevelGone, PointGone, Moved }

/// <summary>A level of the project: $Mm above Revit's 0.</summary>
public sealed record LevelChoice(string Id, string Name, double Mm);

/// <summary>Settings › Levels read back at OK: Revit 0's DVR90, the terrain point on a level, and what is wrong.</summary>
public sealed record LevelsRead(double Dvr90Mm, string ZeroLevel, string ZeroTerrainAt, bool FloorNotNumber, bool FloorZero, bool ChooseOnLevel);

/// <summary>The rules of Settings › Levels, from what the window opened with ($startDvr90Mm: Revit 0's DVR90).</summary>
public sealed class LevelsChoice
{
    private readonly ProjectOptions _start;
    private readonly double _startDvr90Mm;
    private readonly IReadOnlyDictionary<string, double> _terrainPoints;
    private readonly IReadOnlyList<LevelChoice> _levels;

    public LevelsChoice(ProjectOptions start, double startDvr90Mm, IReadOnlyDictionary<string, double> terrainPoints, IReadOnlyList<LevelChoice> levels)
    {
        (_start, _startDvr90Mm, _terrainPoints, _levels) = (start, startDvr90Mm, terrainPoints, levels);
        Missing = terrainPoints.Count == 0 ? OnLevelMissing.Terrain : levels.Count == 0 ? OnLevelMissing.Levels : null;
        // On a level only when Settings set it last time and the level and a terrain are still there; else the
        // number it gave stays as the relative floor level and the amber line says so.
        StartedOnLevel = start.ZeroLevel.Length > 0 && levels.Any(l => l.Id == start.ZeroLevel) && Missing is null;
    }

    /// <summary>Why a terrain point on a level can't be chosen; null when it can.</summary>
    public OnLevelMissing? Missing { get; }

    /// <summary>Opened on the terrain point on a level Settings set last time.</summary>
    public bool StartedOnLevel { get; }

    /// <summary>The way chosen when the window opens.</summary>
    public LevelsWay StartWay => StartedOnLevel ? LevelsWay.OnLevel : !ProjectOptions.IsAbsolute(_startDvr90Mm) ? LevelsWay.Relative : LevelsWay.Absolute;

    /// <summary>The floor field when the window opens: Revit 0's DVR90 as shown, empty for absolute levels.</summary>
    public string StartFloor => !ProjectOptions.IsAbsolute(_startDvr90Mm) ? Shown.Level(_startDvr90Mm) : "";

    /// <summary>The level offered: the one set last time, else the one nearest Revit's 0 (usually the ground floor).</summary>
    public string? StartLevel => StartedOnLevel ? _start.ZeroLevel : _levels.MinBy(l => Math.Abs(l.Mm))?.Id;

    /// <summary>The height set last time stays unless the user chooses again ($touched) or presses "Use" ($applyNow).</summary>
    public bool Keeps(bool touched, bool applyNow) => StartedOnLevel && !touched && !applyNow;

    /// <summary>Revit 0's DVR90 that puts terrain point $at on level $level, mm; null without both.</summary>
    public double? OnLevelMm(string? at, string? level)
    {
        if (at is null || level is null || !_terrainPoints.TryGetValue(at, out var terrain) || _levels.FirstOrDefault(l => l.Id == level) is not { } chosen)
        {
            return null;
        }
        return ProjectOptions.Dvr90OnLevel(terrain, chosen.Mm);
    }

    /// <summary>What a terrain point on a level gives Revit's 0, as the line under the choice says it.</summary>
    public double? Gives(bool onLevel, bool keeps, string? at, string? level) => onLevel && keeps ? _startDvr90Mm : OnLevelMm(at, level);

    /// <summary>The amber line, and the height "Use" would apply ($NowMm, with Moved). Nothing changes until "Use".</summary>
    public (LevelsDrift Drift, double? NowMm) Drift(bool onLevel, bool keeps, string? at, string? level)
    {
        if (_start.ZeroLevel.Length > 0 && !StartedOnLevel)
        {
            return (LevelsDrift.LevelGone, null);
        }
        if (onLevel && keeps && !_terrainPoints.ContainsKey(_start.ZeroTerrainAt))
        {
            return (LevelsDrift.PointGone, null);
        }
        if (onLevel && keeps && OnLevelMm(at, level) is { } now && !ProjectOptions.SameLevel(now, _startDvr90Mm))
        {
            return (LevelsDrift.Moved, now);
        }
        return (LevelsDrift.None, null);
    }

    /// <summary>The window read at OK: $way chosen, $floor as typed, $at and $level as chosen (null: none).</summary>
    public LevelsRead Read(LevelsWay way, string floor, bool keeps, string? at, string? level)
    {
        // The field as shown (2 decimals) keeps the exact height it was shown from: a level set from the terrain
        // (whole mm) isn't moved a few mm by an OK that didn't touch it.
        var floorNotNumber = false;
        double dvr90Mm;
        if (way != LevelsWay.Relative)
        {
            dvr90Mm = 0;
        }
        else if (!ProjectOptions.IsAbsolute(_startDvr90Mm) && floor.Trim() == Shown.Level(_startDvr90Mm))
        {
            dvr90Mm = _startDvr90Mm;
        }
        else
        {
            var typed = Typed.Number(floor);
            floorNotNumber = typed is null;
            dvr90Mm = (typed ?? 0) * 1000;
        }
        // 0 m DVR90 would be absolute levels again, and Relative gone at the next opening: said here instead.
        var floorZero = way == LevelsWay.Relative && !floorNotNumber && ProjectOptions.IsAbsolute(dvr90Mm);
        // A terrain point on a level: Revit's 0 worked out now and kept as a number, as a typed floor level is. Set
        // before and nothing touched: kept as it is, even if the terrain has moved since (only "Use" applies that).
        var onLevel = way == LevelsWay.OnLevel;
        if (onLevel && keeps)
        {
            return new LevelsRead(_startDvr90Mm, _start.ZeroLevel, _start.ZeroTerrainAt, floorNotNumber, floorZero, ChooseOnLevel: false);
        }
        var onLevelMm = onLevel ? OnLevelMm(at, level) : null;
        return new LevelsRead(
            Math.Round(onLevelMm ?? dvr90Mm),
            onLevelMm is not null ? level! : "",
            onLevelMm is not null ? at! : _start.ZeroTerrainAt,
            floorNotNumber, floorZero, onLevel && onLevelMm is null);
    }
}
