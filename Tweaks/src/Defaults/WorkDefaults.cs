using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using RimWorld;
using UnityEngine;
using Verse;
using Settings = Defaults.Settings;

namespace Ordo.Tweaks;

/// <summary>A work type whose default differs from a colonist's. Off is 0, and -1 is a default that leaves it to the game.</summary>
public sealed class WorkChange
{
    public WorkTypeDef Work;
    public int Default;
    public int Now;
}

/// <summary>
/// The work priorities 1trickPwnyta's Defaults gives new colonists, made from one colonist's. Work the colonist can't do keeps
/// its default. Defaults' advanced mode works them out by rules instead, so nothing is set there.
/// </summary>
public static class WorkDefaults
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static bool ByRules() => Settings.Get<bool>(Settings.WORK_PRIORITIES_ADVANCED_MODE);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static List<WorkChange> Changes(
        Pawn pawn
    )
    {
        var defaults = Settings.Get<Dictionary<WorkTypeDef, int>>(Settings.WORK_PRIORITIES_BASIC);
        var numbers = Current.Game.playSettings.useWorkPriorities;
        var changes = new List<WorkChange>();
        foreach (var work in WorkTypeDefsUtility.WorkTypeDefsInPriorityOrder)
        {
            if (!work.visible || pawn.WorkTypeIsDisabled(work))
                continue;
            var now = pawn.workSettings.GetPriority(work);
            var was = defaults.TryGetValue(work, out var known) ? known : -1;
            // Without manual priorities work is only on or off, so an on doesn't replace a number
            if (now != was && (numbers || now == 0 || was <= 0))
                changes.Add(new WorkChange { Work = work, Default = was, Now = now });
        }

        return changes;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void Save(
        List<WorkChange> changes
    )
    {
        var defaults = Settings.Get<Dictionary<WorkTypeDef, int>>(Settings.WORK_PRIORITIES_BASIC);
        foreach (var change in changes)
            defaults[change.Work] = change.Now;
        ModDefaults.Save();
    }

    public static string Describe(
        List<WorkChange> changes
    ) => string.Join("\n", changes.Select(change =>
        "Ordo_Tweaks_Defaults_Change".Translate(change.Work.labelShort.CapitalizeFirst(), Level(change.Default), Level(change.Now)).ToString()));

    private static string Level(
        int priority
    ) => priority < 0 ? "Ordo_Tweaks_Defaults_WorkUnset".Translate() : priority == 0 ? "Off".Translate().ToString().UncapitalizeFirst() : priority.ToString();
}

/// <summary>A button per colonist in the work tab, beside Defaults' own that gives the colonist the defaults.</summary>
public class PawnColumnWorker_WorkDefaults : PawnColumnWorker
{
    private const int Width = 18;

    private static bool Shown => TweaksSettings.SetDefaults && ModDefaults.CanSet(ModDefaults.WorkPriorities);

    public override void DoCell(
        Rect rect,
        Pawn pawn,
        PawnTable table
    )
    {
        if (!Shown || pawn.workSettings is not { EverWork: true } || !pawn.IsFreeColonist)
            return;
        rect = rect.MiddlePartPixels(Width, 24f);
        if (Mouse.IsOver(rect))
            TooltipHandler.TipRegion(rect, new TipSignal(() => Tip(pawn), 0x0D2DE1 ^ pawn.thingIDNumber));
        if (Widgets.ButtonImage(rect, TexButton.Save))
            Ask(pawn);
    }

    private static string Tip(
        Pawn pawn
    )
    {
        var tip = "Ordo_Tweaks_Defaults_WorkTip".Translate(pawn.LabelShortCap).ToString();
        if (WorkDefaults.ByRules())
            return tip + "\n\n" + "Ordo_Tweaks_Defaults_WorkByRules".Translate();
        var changes = WorkDefaults.Changes(pawn);
        return tip + "\n\n" + (changes.Count == 0 ? "Ordo_Tweaks_Defaults_Already".Translate().ToString() : WorkDefaults.Describe(changes));
    }

    // The changes are listed before anything is saved
    public static void Ask(
        Pawn pawn
    )
    {
        var changes = WorkDefaults.ByRules() ? null : WorkDefaults.Changes(pawn);
        if (changes is not { Count: > 0 })
        {
            Messages.Message((changes == null ? "Ordo_Tweaks_Defaults_WorkByRules" : "Ordo_Tweaks_Defaults_Already").Translate(), MessageTypeDefOf.RejectInput, false);
            return;
        }

        Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation(
            "Ordo_Tweaks_Defaults_WorkConfirm".Translate(pawn.LabelShortCap) + "\n\n" + WorkDefaults.Describe(changes), () =>
            {
                WorkDefaults.Save(changes);
                Messages.Message("Ordo_Tweaks_Defaults_WorkSaved".Translate(pawn.LabelShortCap), MessageTypeDefOf.PositiveEvent, false);
            }));
    }

    public override int GetMinWidth(
        PawnTable table
    ) => Shown ? Mathf.Max(base.GetMinWidth(table), Width) : 0;

    public override int GetMaxWidth(
        PawnTable table
    ) => Shown ? Mathf.Min(base.GetMaxWidth(table), GetMinWidth(table)) : 0;
}
