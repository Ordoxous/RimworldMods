using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Defaults.Schedule;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Settings = Defaults.Settings;

namespace Ordo.Tweaks;

/// <summary>One of Defaults' schedules, which new colonists take in turn.</summary>
public sealed class DefaultSchedule
{
    public Schedule Schedule;
    public string Name;

    // The hours at which a colonist's differs
    public string Differences;

    public bool Same => Differences == "";
}

/// <summary>
/// The save button of 1trickPwnyta's Defaults in the schedule tab always adds a schedule. With this its button opens a menu,
/// where one of the default schedules can be updated instead.
/// </summary>
[StaticConstructorOnStartup]
public static class ScheduleDefaults
{
    static ScheduleDefaults()
    {
        if (ModDefaults.Active)
            Patch(new Harmony(typeof(ScheduleDefaults).Namespace));
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Patch(
        Harmony harmony
    ) => harmony.TryPatch(
        AccessTools.DeclaredMethod(typeof(PawnColumnWorker_SaveLoadSchedule), nameof(PawnColumnWorker.DoCell)),
        "Defaults' PawnColumnWorker_SaveLoadSchedule.DoCell",
        "a default schedule can't be updated from the schedule tab",
        prefix: new HarmonyMethod(typeof(ScheduleDefaults), nameof(Prefix_DoCell))
    );

    // In place of the original, whose buttons are drawn here with its icons and places
    public static bool Prefix_DoCell(
        Rect rect,
        Pawn pawn
    )
    {
        if (!TweaksSettings.SetDefaults || !ModDefaults.CanSet(ModDefaults.Schedule))
            return true;
        if (pawn.timetable?.times == null || pawn.IsMutant)
            return false;
        var button = new Rect(rect.x, rect.y + 3f, 18f, 24f);
        if (Mouse.IsOver(button))
            TooltipHandler.TipRegion(button, new TipSignal(() => Tip(pawn), 0x0D2DE2 ^ pawn.thingIDNumber));
        if (Widgets.ButtonImage(button, TexButton.Save))
            Find.WindowStack.Add(new FloatMenu(SaveOptions(pawn)));
        if (!ModDefaults.CanLoad(ModDefaults.Schedule))
            return false;
        button.x += button.width;
        TooltipHandler.TipRegionByKey(button, "Defaults_ReplaceWithDefaultSchedule");
        if (Widgets.ButtonImage(button, TexButton.HotReloadDefs))
        {
            var options = All(pawn).Select(known => new FloatMenuOption(known.Name, () => Load(known, pawn))).ToList();
            if (options.Count > 0)
                Find.WindowStack.Add(new FloatMenu(options));
        }

        return false;
    }

    private static string Tip(
        Pawn pawn
    )
    {
        var same = All(pawn).Where(known => known.Same).Select(known => known.Name).ToList();
        return "Ordo_Tweaks_Defaults_ScheduleTip".Translate() +
               (same.Count > 0 ? "\n\n" + "Ordo_Tweaks_Defaults_ScheduleIs".Translate(same.ToCommaList()).ToString() : "");
    }

    public static List<FloatMenuOption> SaveOptions(
        Pawn pawn
    )
    {
        var options = new List<FloatMenuOption>();
        foreach (var known in All(pawn))
        {
            options.Add(known.Same
                ? new FloatMenuOption("Ordo_Tweaks_Defaults_ScheduleSame".Translate(known.Name), null)
                : new FloatMenuOption("Ordo_Tweaks_Defaults_ScheduleUpdate".Translate(known.Name), () => Update(known, pawn)) { tooltip = known.Differences });
        }

        options.Add(new FloatMenuOption("Ordo_Tweaks_Defaults_ScheduleNew".Translate(), () => SaveNew(pawn)));
        return options;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static List<DefaultSchedule> All(
        Pawn pawn
    )
    {
        var all = new List<DefaultSchedule>();
        foreach (var schedule in Settings.Get<List<Schedule>>(Settings.SCHEDULES))
            all.Add(new DefaultSchedule { Schedule = schedule, Name = schedule.name, Differences = Differences(schedule, pawn.timetable.times) });
        return all;
    }

    // Hours in a row with the same change are one line, such as "22 to 24 h: anything to sleep"
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static string Differences(
        Schedule schedule,
        List<TimeAssignmentDef> times
    )
    {
        var lines = new List<string>();
        for (var hour = 0; hour < times.Count;)
        {
            var (was, now, start) = (schedule[hour], times[hour], hour);
            while (hour < times.Count && schedule[hour] == was && times[hour] == now)
                hour++;
            if (was != now)
                lines.Add("Ordo_Tweaks_Defaults_ScheduleHours".Translate(start, hour, was.label, now.label));
        }

        return string.Join("\n", lines);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void Update(
        DefaultSchedule known,
        Pawn pawn
    )
    {
        for (var hour = 0; hour < pawn.timetable.times.Count; hour++)
            known.Schedule[hour] = pawn.timetable.times[hour];
        ModDefaults.Save();
        Messages.Message("Ordo_Tweaks_Defaults_ScheduleSaved".Translate(known.Name), MessageTypeDefOf.PositiveEvent, false);
    }

    // As the original names it, but not twice the same after one was deleted
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void SaveNew(
        Pawn pawn
    )
    {
        var all = Settings.Get<List<Schedule>>(Settings.SCHEDULES);
        var taken = All(pawn).Select(known => known.Name).ToHashSet();
        var number = all.Count + 1;
        while (taken.Contains("Defaults_ScheduleName".Translate(number)))
            number++;
        string name = "Defaults_ScheduleName".Translate(number);
        all.Add(new Schedule(name, pawn));
        ModDefaults.Save();
        Messages.Message("Ordo_Tweaks_Defaults_ScheduleSaved".Translate(name), MessageTypeDefOf.PositiveEvent, false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Load(
        DefaultSchedule known,
        Pawn pawn
    ) => known.Schedule.ApplyToPawnTimetable(pawn.timetable);
}
