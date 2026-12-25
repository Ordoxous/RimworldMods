using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace Ordo.WorkbenchUpgrades;

/// <summary>Multiplies the fuel the bench burns (1.3 = 30% more).</summary>
public class FuelFactor : UpgradeEffect
{
    public float factor = 1f;

    public override float FuelFactorValue => factor;

    public override string Describe(
        float scale
    ) => "Ordo_WorkbenchUpgrades_FuelUse".Translate((factor - 1f).ToStringByStyle(ToStringStyle.PercentZero, ToStringNumberSense.Offset)).Resolve();
}

/// <summary>Multiplies the power the bench draws (0.7 = 30% less).</summary>
public class PowerFactor : UpgradeEffect
{
    public float factor = 1f;

    public override float PowerFactorValue => factor;

    public override string Describe(
        float scale
    ) => "Ordo_WorkbenchUpgrades_PowerUse".Translate((factor - 1f).ToStringByStyle(ToStringStyle.PercentZero, ToStringNumberSense.Offset)).Resolve();
}

/// <summary>Bills at the bench make no filth, such as butchery's blood.</summary>
public class SuppressFilth : UpgradeEffect
{
    public override bool SuppressesFilth => true;

    public override string Describe(
        float scale
    ) => "Ordo_WorkbenchUpgrades_NoFilth".Translate().Resolve();
}

/// <summary>
/// Modifications are built onto the bench: constructors deliver the cost into the bench a stack at a time, as to a
/// frame, then build. Taking one off refunds half its cost. A slot whose wanted modification changes gives back what was
/// delivered for the old one.
/// </summary>
public static class ModificationWork
{
    public const float RemovalRefund = 0.5f;

    public static int Needed(
        UpgradeSlot slot,
        ThingDef def
    )
    {
        var cost = slot.wanted?.costList.FirstOrDefault(entry => entry.thingDef == def)?.count ?? 0;
        return Mathf.Max(0, cost - (slot.delivered.TryGetValue(def, out var have) ? have : 0));
    }

    public static IEnumerable<ThingDefCountClass> Missing(
        UpgradeSlot slot
    ) => slot.wanted?.costList.Where(entry => Needed(slot, entry.thingDef) > 0) ?? Enumerable.Empty<ThingDefCountClass>();

    public static void Deliver(
        CompUpgradeSlots comp,
        UpgradeSlot slot,
        Thing carried
    )
    {
        var count = Mathf.Min(Needed(slot, carried.def), carried.stackCount);
        if (count <= 0)
        {
            return;
        }

        slot.deliveredFor = slot.wanted;
        slot.delivered[carried.def] = (slot.delivered.TryGetValue(carried.def, out var have) ? have : 0) + count;
        carried.SplitOff(count).Destroy();
    }

    // Gives back what was delivered for a modification that won't now be built
    public static void RefundDeliveries(
        CompUpgradeSlots comp,
        UpgradeSlot slot,
        Map map = null,
        IntVec3? cell = null
    )
    {
        foreach (var (def, count) in slot.delivered)
        {
            Spawn(def, count, map ?? comp.parent.Map, cell ?? comp.parent.InteractionCell);
        }

        slot.delivered.Clear();
        slot.deliveredFor = null;
    }

    public static void Build(
        CompUpgradeSlots comp,
        UpgradeSlot slot
    )
    {
        slot.built = slot.wanted;
        slot.delivered.Clear();
        slot.deliveredFor = null;
        comp.Notify_Changed();
    }

    // Takes a built modification off, refunding half its cost
    public static void Remove(
        CompUpgradeSlots comp,
        UpgradeSlot slot,
        Map map = null,
        IntVec3? cell = null
    )
    {
        if (slot.built == null)
        {
            return;
        }

        foreach (var entry in slot.built.costList)
        {
            Spawn(entry.thingDef, Mathf.FloorToInt(entry.count * RemovalRefund), map ?? comp.parent.Map, cell ?? comp.parent.InteractionCell);
        }

        slot.built = null;
        comp.Notify_Changed();
    }

    private static void Spawn(
        ThingDef def,
        int count,
        Map map,
        IntVec3 cell
    )
    {
        if (map == null)
        {
            return;
        }

        while (count > 0)
        {
            var thing = ThingMaker.MakeThing(def);
            thing.stackCount = Mathf.Min(count, def.stackLimit);
            count -= thing.stackCount;
            GenPlace.TryPlaceThing(thing, cell, map, ThingPlaceMode.Near);
        }
    }

    /// <summary>The next modification job for a pawn at a bench, or null.</summary>
    public static Job JobFor(
        Pawn pawn,
        CompUpgradeSlots comp,
        bool forced
    )
    {
        foreach (var slot in comp.SlotsOf(UpgradeKind.Modification))
        {
            if (slot.delivered.Count > 0 && slot.deliveredFor != slot.wanted)
            {
                RefundDeliveries(comp, slot);
            }

            if (slot.Satisfied)
            {
                continue;
            }

            // What's built has to come off before something else goes on
            if (slot.built != null)
            {
                return JobMaker.MakeJob(UpgradeDefOf.Ordo_RemoveModification, comp.parent);
            }

            var missing = Missing(slot).ToList();
            if (missing.Count == 0)
            {
                return JobMaker.MakeJob(UpgradeDefOf.Ordo_BuildModification, comp.parent);
            }

            foreach (var entry in missing)
            {
                var stack = GenClosest.ClosestThingReachable(pawn.Position, pawn.Map, ThingRequest.ForDef(entry.thingDef), PathEndMode.ClosestTouch,
                    TraverseParms.For(pawn), 9999f, thing => !thing.IsForbidden(pawn) && pawn.CanReserve(thing, 1, -1, null, forced));
                if (stack == null)
                {
                    continue;
                }

                var job = JobMaker.MakeJob(UpgradeDefOf.Ordo_DeliverModificationMaterial, comp.parent, stack);
                job.count = Mathf.Min(Needed(slot, entry.thingDef), stack.stackCount, pawn.carryTracker.AvailableStackSpace(entry.thingDef));
                if (job.count > 0)
                {
                    return job;
                }
            }

            JobFailReason.Is(BringFromOtherLevels(comp, slot, missing)
                ? "Ordo_WorkbenchUpgrades_OnItsWay".Translate()
                : "Ordo_WorkbenchUpgrades_NoMaterials".Translate(string.Join(", ", missing.Select(entry => entry.thingDef.label))));
        }

        return null;
    }

    // With none on the bench's level, the materials stored on other levels are marked to be hauled to it (MultiFloors).
    // Whether any are on their way.
    private static bool BringFromOtherLevels(
        CompUpgradeSlots comp,
        UpgradeSlot slot,
        List<ThingDefCountClass> missing
    )
    {
        var bench = comp.parent;
        var coming = false;
        foreach (var entry in missing)
        {
            if (MultiFloorsLevels.OnItsWay(bench, thing => thing.def == entry.thingDef))
            {
                coming = true;
                continue;
            }

            var stack = MultiFloorsLevels.OtherLevels(bench.Map)
                .SelectMany(level => level.listerThings.ThingsOfDef(entry.thingDef))
                .Where(thing => thing.Spawned && !thing.IsForbidden(Faction.OfPlayer))
                .OrderByDescending(thing => thing.stackCount)
                .FirstOrDefault();
            coming |= stack != null && MultiFloorsLevels.BringTo(stack, bench, Needed(slot, entry.thingDef));
        }

        return coming;
    }

    public static UpgradeSlot SlotToBuild(
        CompUpgradeSlots comp
    ) => comp.SlotsOf(UpgradeKind.Modification).FirstOrDefault(slot => !slot.Satisfied && slot.built == null && slot.wanted != null);

    public static UpgradeSlot SlotToClear(
        CompUpgradeSlots comp
    ) => comp.SlotsOf(UpgradeKind.Modification).FirstOrDefault(slot => !slot.Satisfied && slot.built != null);
}

public class WorkGiver_BuildModifications : WorkGiver_FitUpgrades
{
    protected override UpgradeKind Kind => UpgradeKind.Modification;
}

public class JobDriver_DeliverModificationMaterial : JobDriver
{
    private const TargetIndex BenchIndex = TargetIndex.A;
    private const TargetIndex MaterialIndex = TargetIndex.B;

    private Thing Bench => job.GetTarget(BenchIndex).Thing;

    private CompUpgradeSlots Comp => Bench?.TryGetComp<CompUpgradeSlots>();

    public override bool TryMakePreToilReservations(
        bool errorOnFailed
    ) => pawn.Reserve(Bench.Position, job, 1, -1, UpgradeDefOf.Ordo_UpgradeWork, errorOnFailed)
         && pawn.Reserve(job.GetTarget(MaterialIndex), job, 1, job.count, null, errorOnFailed);

    public override IEnumerable<Toil> MakeNewToils()
    {
        this.FailOnDespawnedNullOrForbidden(BenchIndex);
        this.FailOnBurningImmobile(BenchIndex);
        this.FailOn(() => Comp == null || ModificationWork.SlotToBuild(Comp) == null);
        yield return Toils_Goto.GotoThing(MaterialIndex, PathEndMode.ClosestTouch)
            .FailOnDespawnedNullOrForbidden(MaterialIndex)
            .FailOnSomeonePhysicallyInteracting(MaterialIndex);
        yield return Toils_Haul.StartCarryThing(MaterialIndex);
        yield return Toils_Goto.GotoThing(BenchIndex, PathEndMode.Touch);
        var deliver = ToilMaker.MakeToil("DeliverModificationMaterial");
        deliver.initAction = () =>
        {
            if (pawn.carryTracker.CarriedThing is { } carried && ModificationWork.SlotToBuild(Comp) is { } slot)
            {
                ModificationWork.Deliver(Comp, slot, carried);
            }

            if (pawn.carryTracker.CarriedThing != null)
            {
                pawn.carryTracker.TryDropCarriedThing(pawn.Position, ThingPlaceMode.Near, out _);
            }
        };
        deliver.defaultCompleteMode = ToilCompleteMode.Instant;
        yield return deliver;
    }
}

public class JobDriver_BuildModification : JobDriver
{
    private const TargetIndex BenchIndex = TargetIndex.A;

    private Thing Bench => job.GetTarget(BenchIndex).Thing;

    private CompUpgradeSlots Comp => Bench?.TryGetComp<CompUpgradeSlots>();

    public override bool TryMakePreToilReservations(
        bool errorOnFailed
    ) => pawn.Reserve(Bench.Position, job, 1, -1, UpgradeDefOf.Ordo_UpgradeWork, errorOnFailed);

    public override IEnumerable<Toil> MakeNewToils()
    {
        this.FailOnDespawnedNullOrForbidden(BenchIndex);
        this.FailOnBurningImmobile(BenchIndex);
        this.FailOn(() => Comp == null || ModificationWork.SlotToBuild(Comp) is not { } slot || ModificationWork.Missing(slot).Any());
        yield return Toils_Goto.GotoThing(BenchIndex, PathEndMode.Touch);
        var work = Toils_General.Wait(UpgradeWork.TicksFor(pawn, ModificationWork.SlotToBuild(Comp)?.wanted, false), BenchIndex)
            .WithProgressBarToilDelay(BenchIndex)
            .FailOnCannotTouch(BenchIndex, PathEndMode.Touch);
        work.activeSkill = () => SkillDefOf.Construction;
        yield return work;

        var build = ToilMaker.MakeToil("BuildModification");
        build.initAction = () =>
        {
            if (ModificationWork.SlotToBuild(Comp) is { } slot && !ModificationWork.Missing(slot).Any())
            {
                ModificationWork.Build(Comp, slot);
            }
        };
        build.defaultCompleteMode = ToilCompleteMode.Instant;
        yield return build;
    }
}

public class JobDriver_RemoveModification : JobDriver
{
    private const TargetIndex BenchIndex = TargetIndex.A;

    private Thing Bench => job.GetTarget(BenchIndex).Thing;

    private CompUpgradeSlots Comp => Bench?.TryGetComp<CompUpgradeSlots>();

    public override bool TryMakePreToilReservations(
        bool errorOnFailed
    ) => pawn.Reserve(Bench.Position, job, 1, -1, UpgradeDefOf.Ordo_UpgradeWork, errorOnFailed);

    public override IEnumerable<Toil> MakeNewToils()
    {
        this.FailOnDespawnedNullOrForbidden(BenchIndex);
        this.FailOnBurningImmobile(BenchIndex);
        this.FailOn(() => Comp == null || ModificationWork.SlotToClear(Comp) == null);
        yield return Toils_Goto.GotoThing(BenchIndex, PathEndMode.Touch);
        var work = Toils_General.Wait(UpgradeWork.TicksFor(pawn, ModificationWork.SlotToClear(Comp)?.built, true), BenchIndex)
            .WithProgressBarToilDelay(BenchIndex)
            .FailOnCannotTouch(BenchIndex, PathEndMode.Touch);
        work.activeSkill = () => SkillDefOf.Construction;
        yield return work;

        var remove = ToilMaker.MakeToil("RemoveModification");
        remove.initAction = () =>
        {
            if (ModificationWork.SlotToClear(Comp) is { } slot)
            {
                ModificationWork.Remove(Comp, slot);
            }
        };
        remove.defaultCompleteMode = ToilCompleteMode.Instant;
        yield return remove;
    }
}

/// <summary>Fuel, power and filth effects.</summary>
public static class RunningEffectPatches
{
    [ThreadStatic]
    public static bool suppressFilth;

    // Every fuel use goes through ConsumeFuel: burning while in use, and burning all the time for benches that do
    public static void ConsumeFuel_Prefix(
        CompRefuelable __instance,
        ref float amount
    )
    {
        if (__instance.parent.TryGetComp<CompUpgradeSlots>() is { } comp)
        {
            amount *= comp.FuelFactor;
        }
    }

    // A consumer's draw is negative; plants set a positive output every tick and are left alone before the comp lookup
    public static void SetPowerOutput_Prefix(
        CompPowerTrader __instance,
        ref float value
    )
    {
        if (value < 0f && __instance.parent?.TryGetComp<CompUpgradeSlots>() is { } comp)
        {
            value *= comp.PowerFactor;
        }
    }

    public static bool TryMakeFilth_Prefix() => !suppressFilth;
}
