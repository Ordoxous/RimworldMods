using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace Ordo.AllowedThings;

/// <summary>
/// What a filter allows and forbids, to put into another: the clipboard, or a preset. It holds only what its screen listed,
/// and applying it changes only that, so a food policy pasted into a stockpile leaves the weapons alone. Kept by name, so a
/// preset still has the items of a mod that's switched off for a while. Categories that were ticked or unticked as a whole are
/// kept too, for the items of mods added later.
/// </summary>
public sealed class FilterSnapshot : IExposable
{
    private HashSet<string> allowed = new();
    private HashSet<string> forbidden = new();
    private HashSet<string> wholeAllowed = new();
    private HashSet<string> wholeForbidden = new();

    // In a whole category, but not listed on the screen, so not to be taken for a new item
    private HashSet<string> unlisted = new();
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
        var snapshot = new FilterSnapshot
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
        snapshot.FindWhole(CategoriesOf(model));
        return snapshot;
    }

    /// <summary>
    /// This one with what the screen lists taken from there. A weapon rack that follows a preset lists only weapons, and
    /// the rest of the preset stays.
    /// </summary>
    public FilterSnapshot UpdatedFrom(
        FilterModel model
    )
    {
        var now = Of(model);
        Keep(allowed, forbidden, now.allowed, now.forbidden);
        Keep(on, off, now.on, now.off);
        if (!now.hasHitPoints)
            (now.hasHitPoints, now.hitPoints) = (hasHitPoints, hitPoints);
        if (!now.hasQuality)
            (now.hasQuality, now.quality) = (hasQuality, quality);
        if (!now.hasMentalBreak)
            (now.hasMentalBreak, now.mentalBreak) = (hasMentalBreak, mentalBreak);
        if (!now.hasSpoilTime)
            (now.hasSpoilTime, now.spoilTime) = (hasSpoilTime, spoilTime);

        now.FindWhole(CategoriesOf(model).Concat(wholeAllowed.Concat(wholeForbidden)
            .Select(DefDatabase<ThingCategoryDef>.GetNamedSilentFail).Where(def => def != null)));
        // Of a mod that isn't loaded now
        now.wholeAllowed.UnionWith(wholeAllowed.Where(name => DefDatabase<ThingCategoryDef>.GetNamedSilentFail(name) == null));
        now.wholeForbidden.UnionWith(wholeForbidden.Where(name => DefDatabase<ThingCategoryDef>.GetNamedSilentFail(name) == null));
        now.unlisted.UnionWith(unlisted.Where(name => !now.allowed.Contains(name) && !now.forbidden.Contains(name)));
        return now;
    }

    public bool Fits(
        FilterModel model
    ) => model.Root.All.Any(def => allowed.Contains(def.defName) || forbidden.Contains(def.defName));

    // How many of the screen's items it would leave allowed
    public int AllowedIn(
        FilterModel model
    ) => model.Root.All.Count(def => Wants(def) ?? model.Filter.Allows(def));

    /// <summary>What applying it would change.</summary>
    public FilterChange Compare(
        FilterModel model
    )
    {
        var filter = model.Filter;
        var change = new FilterChange();
        foreach (var def in model.Root.All)
        {
            if (Wants(def) is { } wanted && wanted != filter.Allows(def))
                (wanted ? change.Allow : change.Forbid).Add(def);
        }

        foreach (var def in model.Conditions)
        {
            if ((filter.Allows(def) ? off : on).Contains(def.defName))
                change.Toggles.Add(def);
        }

        if (hasHitPoints && model.HitPoints && filter.AllowedHitPointsPercents != hitPoints)
            change.Sliders.Add(() => filter.AllowedHitPointsPercents = hitPoints);
        if (hasQuality && model.Quality && filter.AllowedQualityLevels != quality)
            change.Sliders.Add(() => filter.AllowedQualityLevels = quality);
        if (hasMentalBreak && model.MentalBreak && filter.AllowedMentalBreakChance != mentalBreak)
            change.Sliders.Add(() => filter.AllowedMentalBreakChance = mentalBreak);
        if (hasSpoilTime && model.HitPoints && Compat.SpoilTime.Get(filter) is { } now && now != spoilTime)
            change.Sliders.Add(() => Compat.SpoilTime.Set(filter, spoilTime));
        return change;
    }

    public void Apply(
        FilterModel model
    )
    {
        Compare(model).ApplyTo(model.Filter);
        model.MarkDirty();
    }

    // Null to leave it as it is
    private bool? Wants(
        ThingDef def
    )
    {
        if (allowed.Contains(def.defName))
            return true;
        if (forbidden.Contains(def.defName))
            return false;
        if (def.thingCategories == null || unlisted.Contains(def.defName))
            return null;

        // New since: as the nearest category that was whole. In several that disagree, it's forbidden.
        bool? wanted = null;
        foreach (var category in def.thingCategories)
        {
            for (var at = category; at != null; at = at.parent)
            {
                if (wholeForbidden.Contains(at.defName))
                    return false;
                if (!wholeAllowed.Contains(at.defName))
                    continue;
                wanted = true;
                break;
            }
        }

        return wanted;
    }

    private static IEnumerable<ThingCategoryDef> CategoriesOf(
        FilterModel model
    ) => model.Root.ThisAndDescendants().Select(node => node.Def).Where(def => def != null);

    private void FindWhole(
        IEnumerable<ThingCategoryDef> categories
    )
    {
        foreach (var category in categories.Distinct())
        {
            var defs = category.DescendantThingDefs.Select(def => def.defName).ToList();
            var anyAllowed = defs.Any(allowed.Contains);
            if (anyAllowed == defs.Any(forbidden.Contains))
                continue;
            (anyAllowed ? wholeAllowed : wholeForbidden).Add(category.defName);
            unlisted.UnionWith(defs.Where(name => !allowed.Contains(name) && !forbidden.Contains(name)));
        }
    }

    // Moves the old names the new sets don't have
    private static void Keep(
        HashSet<string> oldYes,
        HashSet<string> oldNo,
        HashSet<string> yes,
        HashSet<string> no
    )
    {
        var known = yes.Concat(no).ToHashSet();
        yes.UnionWith(oldYes.Where(name => !known.Contains(name)));
        no.UnionWith(oldNo.Where(name => !known.Contains(name)));
    }

    public void ExposeData()
    {
        Names(ref allowed, "allowed");
        Names(ref forbidden, "forbidden");
        Names(ref wholeAllowed, "categoriesAllowed");
        Names(ref wholeForbidden, "categoriesForbidden");
        Names(ref unlisted, "notListed");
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

/// <summary>What would change in a filter to make it as a snapshot, or as another filter.</summary>
public sealed class FilterChange
{
    public readonly List<ThingDef> Allow = new();
    public readonly List<ThingDef> Forbid = new();
    public readonly List<SpecialThingFilterDef> Toggles = new();
    public readonly List<Action> Sliders = new();

    private Func<FilterChange> reversed;

    /// <summary>What makes one filter as the other, in what the screen lists. How long items may still last isn't compared.</summary>
    public static FilterChange Between(
        ThingFilter filter,
        ThingFilter wanted,
        FilterModel model
    )
    {
        var change = new FilterChange { reversed = () => Between(wanted, filter, model) };
        foreach (var def in model.Root.All)
        {
            if (wanted.Allows(def) != filter.Allows(def))
                (wanted.Allows(def) ? change.Allow : change.Forbid).Add(def);
        }

        change.Toggles.AddRange(model.Conditions.Where(def => wanted.Allows(def) != filter.Allows(def)));
        if (model.HitPoints && filter.AllowedHitPointsPercents != wanted.AllowedHitPointsPercents)
            change.Sliders.Add(() => filter.AllowedHitPointsPercents = wanted.AllowedHitPointsPercents);
        if (model.Quality && filter.AllowedQualityLevels != wanted.AllowedQualityLevels)
            change.Sliders.Add(() => filter.AllowedQualityLevels = wanted.AllowedQualityLevels);
        if (model.MentalBreak && filter.AllowedMentalBreakChance != wanted.AllowedMentalBreakChance)
            change.Sliders.Add(() => filter.AllowedMentalBreakChance = wanted.AllowedMentalBreakChance);
        return change;
    }

    // Of the other filter, to be as this one. Only for a change between two filters.
    public FilterChange Reversed() => reversed();

    // The owner is told once
    public void ApplyTo(
        ThingFilter filter
    ) => FilterEditor.Batch(filter, () =>
    {
        foreach (var def in Allow)
            filter.SetAllow(def, true);
        foreach (var def in Forbid)
            filter.SetAllow(def, false);
        foreach (var def in Toggles)
            filter.SetAllow(def, !filter.Allows(def));
        foreach (var set in Sliders)
            set();
        return !None;
    });

    public bool None => Allow.Count == 0 && Forbid.Count == 0 && Toggles.Count == 0 && Sliders.Count == 0;

    public string Describe()
    {
        if (None)
            return "Ordo_AllowedThings_ChangesNothing".Translate();
        var lines = new List<string>();
        if (Allow.Count > 0)
            lines.Add("Ordo_AllowedThings_ChangeAllows".Translate(Allow.Count, FilterSummary.Names(Allow)));
        if (Forbid.Count > 0)
            lines.Add("Ordo_AllowedThings_ChangeForbids".Translate(Forbid.Count, FilterSummary.Names(Forbid)));
        if (Toggles.Count + Sliders.Count > 0)
            lines.Add("Ordo_AllowedThings_ChangeConditions".Translate(Toggles.Count + Sliders.Count));
        return string.Join("\n", lines);
    }
}
