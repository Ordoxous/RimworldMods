using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace Ordo.DrugPolicyUi;

// What a pawn has taken of a group: its members' records added together
public readonly struct GroupIntake
{
    public readonly bool everTaken;
    public readonly int timesTakenToday;
    public readonly int lastTakenTicks;
    public readonly ThingDef lastDrug;

    private GroupIntake(
        bool everTaken,
        int timesTakenToday,
        int lastTakenTicks,
        ThingDef lastDrug
    )
    {
        this.everTaken = everTaken;
        this.timesTakenToday = timesTakenToday;
        this.lastTakenTicks = lastTakenTicks;
        this.lastDrug = lastDrug;
    }

    public int LastTakenDays => GenDate.DaysPassedAt(lastTakenTicks);

    public static GroupIntake Of(
        Pawn_DrugPolicyTracker tracker,
        DrugGroup group
    )
    {
        var everTaken = false;
        var today = 0;
        var last = int.MinValue;
        ThingDef lastDrug = null;
        foreach (var record in tracker.drugTakeRecords)
        {
            if (record.drug == null || DrugGroups.GroupOf(record.drug) != group)
                continue;
            everTaken = true;
            today += record.TimesTakenThisDay;
            if (record.lastTakenTicks > last)
            {
                last = record.lastTakenTicks;
                lastDrug = record.drug;
            }
        }

        return new GroupIntake(everTaken, today, last, lastDrug);
    }
}

// The game times each drug on its own record. For a drug in a group, these postfixes time it on the group's records instead,
// so one dose of any member counts for all of them.
public static class Scheduling
{
    // Pawn_DrugPolicyTracker.AllowedToTakeScheduledNow: the day count and the tolerance limit, on the group
    public static void AllowedToTakeScheduledNow_Postfix(
        Pawn_DrugPolicyTracker __instance,
        ThingDef thingDef,
        ref bool __result
    )
    {
        if (!__result)
            return;
        var settings = PolicyGroups.ForDrug(__instance.CurrentPolicy, thingDef, out var group);
        if (settings == null)
            return;
        if (Tolerance.Blocks(__instance.pawn, thingDef, settings))
        {
            __result = false;
            return;
        }

        __result = !TakenEnough(GroupIntake.Of(__instance, group), settings.daysFrequency);
    }

    // Whether the group has had its doses for now: today's count for several a day, the days since the last for one every few
    public static bool TakenEnough(
        GroupIntake intake,
        float daysFrequency
    )
    {
        if (!intake.everTaken)
            return false;
        if (daysFrequency < 1f)
            return intake.timesTakenToday >= Mathf.RoundToInt(1f / daysFrequency);
        return Mathf.Abs(GenDate.DaysPassed - intake.LastTakenDays) < Mathf.RoundToInt(daysFrequency);
    }

    // Pawn_DrugPolicyTracker.ShouldTryToTakeScheduledNow: when in the day, as the game works it out, on the group's records
    public static void ShouldTryToTakeScheduledNow_Postfix(
        Pawn_DrugPolicyTracker __instance,
        ThingDef ingestible,
        ref bool __result
    )
    {
        if (!__result)
            return;
        var settings = PolicyGroups.ForDrug(__instance.CurrentPolicy, ingestible, out var group);
        if (settings == null)
            return;
        var intake = GroupIntake.Of(__instance, group);
        if (!intake.everTaken)
            return;
        __result = DueNow(__instance, intake, settings.daysFrequency);
    }

    public static bool DueNow(
        Pawn_DrugPolicyTracker tracker,
        GroupIntake intake,
        float daysFrequency
    )
    {
        var dayPercent = tracker.DayPercentNotSleeping;
        if (daysFrequency >= 1f)
        {
            // The game's own pick of when in the day, the same for every drug
            Rand.PushState();
            Rand.Seed = Gen.HashCombineInt(GenDate.DaysPassed, tracker.pawn.thingIDNumber);
            var due = dayPercent >= Rand.Range(0.1f, 0.35f);
            Rand.PopState();
            return due;
        }

        var doses = Mathf.RoundToInt(1f / daysFrequency);
        var step = 1f / (doses + 1);
        var dueSoFar = 0;
        for (var i = 0; i < doses; i++)
        {
            if (dayPercent > (i + 1) * step - step * 0.5f)
                dueSoFar++;
        }

        if (intake.timesTakenToday >= dueSoFar)
            return false;
        return intake.timesTakenToday == 0
            || (Find.TickManager.TicksGame - intake.lastTakenTicks) / (tracker.HoursPerDayNotSleeping * 2500f) >= 0.6f * step;
    }

    // JobGiver_TakeDrugsForDrugPolicy.TryGiveJob: the game takes the first due drug in the policy's list. When that's in a group,
    // take the group's first member that's due and can be had instead, preferring what the pawn already carries.
    public static void TakeDrugsForDrugPolicy_Postfix(
        JobGiver_TakeDrugsForDrugPolicy __instance,
        Pawn pawn,
        ref Job __result
    )
    {
        var chosen = __result?.targetA.Thing;
        if (chosen == null)
            return;
        var settings = PolicyGroups.ForDrug(pawn.drugs?.CurrentPolicy, chosen.def, out var group);
        if (settings == null)
            return;
        var chosenCarried = Carried(pawn, chosen);
        // A member already carried saves a walk: the first carried one that's due, if the game's pick isn't carried
        if (!chosenCarried)
        {
            foreach (var drug in group.members)
            {
                if (drug == chosen.def || !settings.Enabled(drug))
                    continue;
                var carried = CarriedThing(pawn, drug);
                if (carried != null && pawn.drugs.ShouldTryToTakeScheduledNow(drug))
                {
                    __result = TakeJob(pawn, carried);
                    return;
                }
            }
        }

        // Otherwise the first member before the game's pick that's due and can be had, carried if the pick was
        foreach (var drug in group.members)
        {
            if (drug == chosen.def)
                break;
            if (!settings.Enabled(drug) || !pawn.drugs.ShouldTryToTakeScheduledNow(drug))
                continue;
            var thing = __instance.FindDrugFor(pawn, drug);
            if (thing == null || (chosenCarried && !Carried(pawn, thing)))
                continue;
            __result = TakeJob(pawn, thing);
            return;
        }
    }

    private static Thing CarriedThing(
        Pawn pawn,
        ThingDef drug
    )
    {
        foreach (var thing in pawn.inventory.innerContainer)
        {
            if (thing.def == drug)
                return thing;
        }

        return null;
    }

    private static bool Carried(
        Pawn pawn,
        Thing thing
    ) => thing.ParentHolder is Pawn_InventoryTracker inventory && inventory.pawn == pawn;

    // As JobGiver_TakeDrugsForDrugPolicy.TryGiveJob makes it
    private static Job TakeJob(
        Pawn pawn,
        Thing thing
    )
    {
        var holder = (thing.ParentHolder as Pawn_InventoryTracker)?.pawn;
        if (holder != null && holder != pawn)
        {
            var job = JobMaker.MakeJob(JobDefOf.TakeFromOtherInventory, thing, holder);
            job.count = 1;
            return job;
        }

        return DrugAIUtility.IngestAndTakeToInventoryJob(thing, pawn, 1);
    }

    // JoyGiver_Ingest.CanIngestForJoy: the tolerance limit for recreation too
    public static void CanIngestForJoy_Postfix(
        Pawn pawn,
        Thing t,
        ref bool __result
    )
    {
        if (!__result || t?.def?.IsDrug != true)
            return;
        var settings = PolicyGroups.ForDrug(pawn.drugs?.CurrentPolicy, t.def, out _);
        if (Tolerance.Blocks(pawn, t.def, settings))
            __result = false;
    }
}

// A group's carry count: keep that many of its enabled members, of any kind, in inventory, first members first. The game
// carries drug by drug, so its own carrying is switched off for grouped drugs.
public static class GroupCarry
{
    public static int Carried(
        Pawn pawn,
        DrugGroup group
    )
    {
        var count = 0;
        foreach (var thing in pawn.inventory.innerContainer)
        {
            if (DrugGroups.GroupOf(thing.def) == group)
                count += thing.stackCount;
        }

        return count;
    }

    private static bool CanCarry(
        Pawn pawn,
        ThingDef drug,
        GroupSettings settings
    ) => settings.Enabled(drug) && (!drug.IsNonMedicalDrug || pawn.CanTakeDrug(drug));

    // The groups short of their count, with how many are missing
    private static IEnumerable<(DrugGroup group, GroupSettings settings, int missing)> Short(
        Pawn pawn
    )
    {
        var policy = pawn.drugs?.CurrentPolicy;
        if (policy == null || pawn.inventory == null)
            yield break;
        foreach (var group in DrugGroups.All)
        {
            if (group.members.Count == 0)
                continue;
            var settings = PolicyGroups.For(policy, group);
            if (settings.takeToInventory <= 0)
                continue;
            var missing = settings.takeToInventory - Carried(pawn, group);
            if (missing > 0)
                yield return (group, settings, missing);
        }
    }

    // Pawn_DrugPolicyTracker.AllowedToTakeToInventory: never per drug for a grouped drug
    public static void AllowedToTakeToInventory_Postfix(
        ThingDef thingDef,
        ref bool __result
    )
    {
        if (__result && DrugGroups.GroupOf(thingDef) != null)
            __result = false;
    }

    // DrugAIUtility.IngestAndTakeToInventoryJob: no extra doses picked up with a scheduled one; the carry job tops the group up
    public static void IngestAndTakeToInventoryJob_Postfix(
        Thing drug,
        Job __result
    )
    {
        if (__result != null && __result.takeExtraIngestibles > 0 && DrugGroups.GroupOf(drug.def) != null)
            __result.takeExtraIngestibles = 0;
    }

    // JobGiver_MoveDrugsToInventory.GetPriority
    public static void MoveDrugsToInventoryPriority_Postfix(
        Pawn pawn,
        ref float __result
    )
    {
        if (__result > 0f)
            return;
        foreach (var (group, settings, _) in Short(pawn))
        {
            foreach (var drug in group.members)
            {
                if (CanCarry(pawn, drug, settings))
                {
                    __result = 7.5f;
                    return;
                }
            }
        }
    }

    // JobGiver_MoveDrugsToInventory.TryGiveJob: when the game has nothing to carry, top up the first group that's short
    public static void MoveDrugsToInventory_Postfix(
        JobGiver_MoveDrugsToInventory __instance,
        Pawn pawn,
        ref Job __result
    )
    {
        if (__result != null || pawn.Map == null)
            return;
        foreach (var (group, settings, missing) in Short(pawn))
        {
            foreach (var drug in group.members)
            {
                if (!CanCarry(pawn, drug, settings))
                    continue;
                var thing = __instance.FindDrugFor(pawn, drug, missing);
                if (thing == null)
                    continue;
                var job = JobMaker.MakeJob(JobDefOf.TakeInventory, thing);
                job.count = Mathf.Min(missing, thing.stackCount);
                __result = job;
                return;
            }
        }
    }
}
