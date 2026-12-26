using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using RimWorld;
using UnityEngine;
using Verse;

namespace Ordo.AllowedThings;

/// <summary>Everything the panel can change in a filter, at one moment.</summary>
public sealed class FilterState
{
    public HashSet<ThingDef> Allowed;
    public HashSet<SpecialThingFilterDef> Off;
    public FloatRange HitPoints;
    public QualityRange Quality;
    public FloatRange MentalBreak;
    public IntRange? SpoilTime;

    public static FilterState Of(
        ThingFilter filter
    ) => new()
    {
        Allowed = filter.AllowedThingDefs.ToHashSet(),
        Off = filter.disallowedSpecialFilters.ToHashSet(),
        HitPoints = filter.AllowedHitPointsPercents,
        Quality = filter.AllowedQualityLevels,
        MentalBreak = filter.AllowedMentalBreakChance,
        SpoilTime = Compat.SpoilTime.Get(filter)
    };
}

/// <summary>
/// One change, kept as the difference it made. Undoing it leaves alone what other code changed in the filter since.
/// </summary>
public sealed class FilterStep
{
    private readonly FilterState before;
    private readonly FilterState after;
    private readonly List<ThingDef> items;
    private readonly List<SpecialThingFilterDef> toggles;

    private FilterStep(
        FilterState before,
        FilterState after
    )
    {
        this.before = before;
        this.after = after;
        items = before.Allowed.Except(after.Allowed).Concat(after.Allowed.Except(before.Allowed)).ToList();
        toggles = before.Off.Except(after.Off).Concat(after.Off.Except(before.Off)).ToList();
    }

    private int Conditions => toggles.Count + (before.HitPoints != after.HitPoints ? 1 : 0) + (before.Quality != after.Quality ? 1 : 0) +
                              (before.MentalBreak != after.MentalBreak ? 1 : 0) + (before.SpoilTime != after.SpoilTime ? 1 : 0);

    // Null when nothing changed
    public static FilterStep Between(
        FilterState before,
        FilterState after
    )
    {
        var step = new FilterStep(before, after);
        return step.items.Count == 0 && step.Conditions == 0 ? null : step;
    }

    public string Describe()
    {
        var parts = new List<string>();
        if (items.Count == 1)
            parts.Add(items[0].LabelCap);
        else if (items.Count > 1)
            parts.Add("Ordo_AllowedThings_ItemCount".Translate(items.Count));
        if (Conditions > 0)
            parts.Add("Ordo_AllowedThings_ConditionCount".Translate(Conditions));
        return string.Join(", ", parts);
    }

    public void Apply(
        ThingFilter filter,
        bool undo
    )
    {
        var to = undo ? before : after;
        FilterEditor.Batch(filter, () =>
        {
            foreach (var def in items)
                filter.SetAllow(def, to.Allowed.Contains(def));
            foreach (var def in toggles)
                filter.SetAllow(def, !to.Off.Contains(def));
            if (before.HitPoints != after.HitPoints)
                filter.AllowedHitPointsPercents = to.HitPoints;
            if (before.Quality != after.Quality)
                filter.AllowedQualityLevels = to.Quality;
            if (before.MentalBreak != after.MentalBreak)
                filter.AllowedMentalBreakChance = to.MentalBreak;
            if (before.SpoilTime != after.SpoilTime && to.SpoilTime is { } spoilTime)
                Compat.SpoilTime.Set(filter, spoilTime);
            return true;
        });
    }
}

/// <summary>
/// Undo and redo for one filter, until the game is closed. Rows and sliders are vanilla's and other mods' code, so the panel
/// can't be told of each change. Instead the filter is compared from before a mouse button goes down to after it's
/// up, which also makes painting over many ticks, or dragging a slider, one step.
/// </summary>
public sealed class FilterHistory
{
    private const int MaxSteps = 50;

    private static readonly ConditionalWeakTable<ThingFilter, FilterHistory> Histories = new();

    private readonly ThingFilter filter;
    private readonly List<FilterStep> undo = new();
    private readonly List<FilterStep> redo = new();
    private FilterState pending;
    private int drawnAt;

    private FilterHistory(
        ThingFilter filter
    )
    {
        this.filter = filter;
    }

    public static FilterHistory For(
        ThingFilter filter
    ) => Histories.GetValue(filter, key => new FilterHistory(key));

    public FilterStep NextUndo => undo.LastOrDefault();
    public FilterStep NextRedo => redo.LastOrDefault();

    // Before anything in the panel is drawn, for every event
    public void Watch(
        EventType type,
        bool buttonHeld
    )
    {
        // Closed with the button down: what changed since may not be the player's doing
        if (Time.frameCount - drawnAt > 2)
            pending = null;
        drawnAt = Time.frameCount;

        if (type == EventType.layout && !buttonHeld)
            Commit();
        else if (type is EventType.mouseDown or EventType.mouseDrag or EventType.mouseUp)
            pending ??= FilterState.Of(filter);
    }

    // For changes from a menu, which don't happen while the panel is drawn
    public void Record(
        Action change
    )
    {
        Commit();
        pending = FilterState.Of(filter);
        change();
        Commit();
    }

    public void Undo() => Move(undo, redo, true);

    public void Redo() => Move(redo, undo, false);

    private void Move(
        List<FilterStep> from,
        List<FilterStep> to,
        bool isUndo
    )
    {
        // The click on the undo button isn't a change of its own
        pending = null;
        if (from.Count == 0)
            return;
        var step = from.Pop();
        step.Apply(filter, isUndo);
        to.Add(step);
    }

    private void Commit()
    {
        if (pending == null)
            return;
        var step = FilterStep.Between(pending, FilterState.Of(filter));
        pending = null;
        if (step == null)
            return;
        undo.Add(step);
        if (undo.Count > MaxSteps)
            undo.RemoveAt(0);
        redo.Clear();
    }
}
