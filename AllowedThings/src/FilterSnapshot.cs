using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace Ordo.AllowedThings;

/// <summary>
/// What a filter allows and forbids, to put into another: the clipboard, or a preset. It holds only what its screen listed,
/// and applying it changes only that, so a food policy pasted into a stockpile leaves the weapons alone. Kept by name, so a
/// preset still has the items of a mod that's switched off for a while.
/// </summary>
public sealed class FilterSnapshot : IExposable
{
    private HashSet<string> allowed = new();
    private HashSet<string> forbidden = new();
    private HashSet<string> on = new();
    private HashSet<string> off = new();
    private bool hasHitPoints;
    private FloatRange hitPoints = FloatRange.ZeroToOne;
    private bool hasQuality;
    private QualityRange quality = QualityRange.All;
    private bool hasMentalBreak;
    private FloatRange mentalBreak = FloatRange.ZeroToOne;
    private bool hasSpoilTime;
    private IntRange spoilTime;

    public static FilterSnapshot Of(
        FilterModel model
    )
    {
        var filter = model.Filter;
        var spoilTime = model.HitPoints ? Compat.SpoilTime.Get(filter) : null;
        return new FilterSnapshot
        {
            allowed = model.Root.All.Where(filter.Allows).Select(def => def.defName).ToHashSet(),
            forbidden = model.Root.All.Where(def => !filter.Allows(def)).Select(def => def.defName).ToHashSet(),
            on = model.Conditions.Where(filter.Allows).Select(def => def.defName).ToHashSet(),
            off = model.Conditions.Where(def => !filter.Allows(def)).Select(def => def.defName).ToHashSet(),
            hasHitPoints = model.HitPoints,
            hitPoints = filter.AllowedHitPointsPercents,
            hasQuality = model.Quality,
            quality = filter.AllowedQualityLevels,
            hasMentalBreak = model.MentalBreak,
            mentalBreak = filter.AllowedMentalBreakChance,
            hasSpoilTime = spoilTime != null,
            spoilTime = spoilTime ?? default
        };
    }

    public bool Fits(
        FilterModel model
    ) => model.Root.All.Any(def => allowed.Contains(def.defName) || forbidden.Contains(def.defName));

    // How many of the screen's items it would leave allowed
    public int AllowedIn(
        FilterModel model
    ) => model.Root.All.Count(def => allowed.Contains(def.defName));

    public void Apply(
        FilterModel model
    )
    {
        var filter = model.Filter;
        FilterEditor.Batch(filter, () =>
        {
            foreach (var def in model.Root.All)
            {
                if (allowed.Contains(def.defName))
                    filter.SetAllow(def, true);
                else if (forbidden.Contains(def.defName))
                    filter.SetAllow(def, false);
            }

            foreach (var def in model.Conditions)
            {
                if (on.Contains(def.defName))
                    filter.SetAllow(def, true);
                else if (off.Contains(def.defName))
                    filter.SetAllow(def, false);
            }

            if (hasHitPoints && model.HitPoints)
                filter.AllowedHitPointsPercents = hitPoints;
            if (hasQuality && model.Quality)
                filter.AllowedQualityLevels = quality;
            if (hasMentalBreak && model.MentalBreak)
                filter.AllowedMentalBreakChance = mentalBreak;
            if (hasSpoilTime && model.HitPoints)
                Compat.SpoilTime.Set(filter, spoilTime);
            return true;
        });
        model.MarkDirty();
    }

    public void ExposeData()
    {
        Names(ref allowed, "allowed");
        Names(ref forbidden, "forbidden");
        Names(ref on, "conditionsOn");
        Names(ref off, "conditionsOff");
        Scribe_Values.Look(ref hasHitPoints, "hasHitPoints");
        Scribe_Values.Look(ref hitPoints, "hitPoints", FloatRange.ZeroToOne);
        Scribe_Values.Look(ref hasQuality, "hasQuality");
        Scribe_Values.Look(ref quality, "quality", QualityRange.All);
        Scribe_Values.Look(ref hasMentalBreak, "hasMentalBreak");
        Scribe_Values.Look(ref mentalBreak, "mentalBreak", FloatRange.ZeroToOne);
        Scribe_Values.Look(ref hasSpoilTime, "hasSpoilTime");
        Scribe_Values.Look(ref spoilTime, "spoilTime");
    }

    // On one line, as a modded game has thousands
    private static void Names(
        ref HashSet<string> names,
        string label
    )
    {
        var line = Scribe.mode == LoadSaveMode.Saving ? string.Join(",", names.OrderBy(name => name)) : null;
        Scribe_Values.Look(ref line, label, "");
        if (Scribe.mode == LoadSaveMode.LoadingVars)
            names = (line ?? "").Split(',').Where(name => name.Length > 0).ToHashSet();
    }
}
