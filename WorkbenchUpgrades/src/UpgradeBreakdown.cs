using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
using Verse.AI;

namespace Ordo.WorkbenchUpgrades;

/// <summary>
/// Powered attachments break down like vanilla's powered buildings, which they can't use CompBreakdownable for since
/// they aren't buildings: the same mean time of 13,680,000 ticks (228 days), checked while the bench has power. A broken
/// attachment gives no bonus until a constructor repairs it with a component.
/// </summary>
public static class UpgradeBreakdown
{
    public const int CheckInterval = 250;

    // CompBreakdownable.BreakdownMTBTicks
    public const float MeanTicks = 13680000f;

    public const int RepairTicks = 1000;

    public static bool Powered(
        Thing bench
    ) => bench.TryGetComp<CompPowerTrader>() is { PowerOn: true };

    public static UpgradeSlot BrokenSlot(
        CompUpgradeSlots comp
    ) => comp.Slots.FirstOrDefault(slot => slot.item?.TryGetComp<CompUpgradeItem>()?.broken == true);

    public static void Tick(
        UpgradeTracker tracker
    )
    {
        foreach (var comp in tracker.Benches)
        {
            if (!Powered(comp.parent))
            {
                continue;
            }

            foreach (var slot in comp.Slots)
            {
                if (slot.item?.TryGetComp<CompUpgradeItem>() is not { broken: false } itemComp
                    || !itemComp.Upgrade.durability.HasFlag(UpgradeDurability.Breakdown)
                    || !Rand.MTBEventOccurs(MeanTicks, 1f, CheckInterval))
                {
                    continue;
                }

                BreakDown(comp, slot);
            }
        }
    }

    public static void BreakDown(
        CompUpgradeSlots comp,
        UpgradeSlot slot
    )
    {
        slot.item.TryGetComp<CompUpgradeItem>().broken = true;
        comp.Notify_Changed();
        if (comp.parent.Faction == Faction.OfPlayer)
        {
            Messages.Message("Ordo_WorkbenchUpgrades_BrokeDown".Translate(slot.item.LabelNoCount, comp.parent.LabelShort), comp.parent,
                MessageTypeDefOf.NegativeEvent);
        }
    }

    public static void Repair(
        CompUpgradeSlots comp,
        UpgradeSlot slot
    )
    {
        slot.item.TryGetComp<CompUpgradeItem>().broken = false;
        comp.Notify_Changed();
    }
}

/// <summary>Constructors bring a component to a bench with a broken-down attachment and repair it.</summary>
public class WorkGiver_RepairAttachments : WorkGiver_Scanner
{
    public override PathEndMode PathEndMode => PathEndMode.Touch;

    // With no component on the bench's level, one on another level is marked to be hauled to it (MultiFloors). Whether one
    // is on its way.
    private static bool BringComponent(
        Thing bench
    )
    {
        if (MultiFloorsLevels.OnItsWay(bench, thing => thing.def == ThingDefOf.ComponentIndustrial))
        {
            return true;
        }

        var component = MultiFloorsLevels.OtherLevels(bench.Map)
            .SelectMany(level => level.listerThings.ThingsOfDef(ThingDefOf.ComponentIndustrial))
            .FirstOrDefault(part => part.Spawned && !part.IsForbidden(Faction.OfPlayer));
        return component != null && MultiFloorsLevels.BringTo(component, bench, 1);
    }

    public override IEnumerable<Thing> PotentialWorkThingsGlobal(
        Pawn pawn
    )
    {
        var benches = UpgradeTracker.For(pawn.Map)?.Benches;
        if (benches == null)
        {
            yield break;
        }

        for (var i = 0; i < benches.Count; i++)
        {
            if (UpgradeBreakdown.BrokenSlot(benches[i]) != null)
            {
                yield return benches[i].parent;
            }
        }
    }

    public override bool ShouldSkip(
        Pawn pawn,
        bool forced = false
    ) => !PotentialWorkThingsGlobal(pawn).Any();

    public override Job JobOnThing(
        Pawn pawn,
        Thing thing,
        bool forced = false
    )
    {
        var comp = thing.TryGetComp<CompUpgradeSlots>();
        if (comp == null
            || UpgradeBreakdown.BrokenSlot(comp) == null
            || thing.IsForbidden(pawn)
            || thing.IsBurning()
            || !pawn.CanReserve(thing.Position, 1, -1, UpgradeDefOf.Ordo_UpgradeWork, forced))
        {
            return null;
        }

        var component = GenClosest.ClosestThingReachable(pawn.Position, pawn.Map, ThingRequest.ForDef(ThingDefOf.ComponentIndustrial),
            PathEndMode.ClosestTouch, TraverseParms.For(pawn), 9999f, part => !part.IsForbidden(pawn) && pawn.CanReserve(part, 1, 1, null, forced));
        if (component == null)
        {
            JobFailReason.Is(BringComponent(thing) ? "Ordo_WorkbenchUpgrades_OnItsWay".Translate() : "NoComponentsToRepair".Translate());
            return null;
        }

        var job = JobMaker.MakeJob(UpgradeDefOf.Ordo_RepairAttachment, thing, component);
        job.count = 1;
        return job;
    }
}

public class JobDriver_RepairAttachment : JobDriver
{
    private const TargetIndex BenchIndex = TargetIndex.A;
    private const TargetIndex ComponentIndex = TargetIndex.B;

    private Thing Bench => job.GetTarget(BenchIndex).Thing;

    private CompUpgradeSlots Comp => Bench?.TryGetComp<CompUpgradeSlots>();

    public override bool TryMakePreToilReservations(
        bool errorOnFailed
    ) => pawn.Reserve(Bench.Position, job, 1, -1, UpgradeDefOf.Ordo_UpgradeWork, errorOnFailed)
         && pawn.Reserve(job.GetTarget(ComponentIndex), job, 1, 1, null, errorOnFailed);

    public override IEnumerable<Toil> MakeNewToils()
    {
        this.FailOnDespawnedNullOrForbidden(BenchIndex);
        this.FailOnBurningImmobile(BenchIndex);
        this.FailOn(() => Comp == null || UpgradeBreakdown.BrokenSlot(Comp) == null);
        yield return Toils_Goto.GotoThing(ComponentIndex, PathEndMode.ClosestTouch)
            .FailOnDespawnedNullOrForbidden(ComponentIndex)
            .FailOnSomeonePhysicallyInteracting(ComponentIndex);
        yield return Toils_Haul.StartCarryThing(ComponentIndex);
        yield return Toils_Goto.GotoThing(BenchIndex, PathEndMode.Touch);
        var work = Toils_General.Wait(UpgradeBreakdown.RepairTicks, BenchIndex)
            .WithProgressBarToilDelay(BenchIndex)
            .FailOnCannotTouch(BenchIndex, PathEndMode.Touch);
        work.activeSkill = () => SkillDefOf.Construction;
        yield return work;

        var repair = ToilMaker.MakeToil("RepairAttachment");
        repair.initAction = () =>
        {
            pawn.carryTracker.CarriedThing?.Destroy();
            var slot = UpgradeBreakdown.BrokenSlot(Comp);
            if (slot == null)
            {
                return;
            }

            if (Rand.Value > pawn.GetStatValue(StatDefOf.FixBrokenDownBuildingSuccessChance))
            {
                MoteMaker.ThrowText((pawn.DrawPos + Bench.DrawPos) / 2f, Map, "TextMote_FixBrokenDownBuildingFail".Translate(), 3.65f);
                return;
            }

            UpgradeBreakdown.Repair(Comp, slot);
        };
        repair.defaultCompleteMode = ToilCompleteMode.Instant;
        yield return repair;
    }
}

public class Alert_UpgradeBrokenDown : Alert
{
    private readonly List<Thing> culprits = new();

    public Alert_UpgradeBrokenDown()
    {
        defaultLabel = "Ordo_WorkbenchUpgrades_AlertBroken".Translate();
        defaultExplanation = "Ordo_WorkbenchUpgrades_AlertBrokenDesc".Translate();
        defaultPriority = AlertPriority.Medium;
    }

    public override AlertReport GetReport()
    {
        culprits.Clear();
        foreach (var map in Find.Maps)
        {
            if (UpgradeTracker.For(map) is not { } tracker)
            {
                continue;
            }

            foreach (var comp in tracker.Benches)
            {
                if (comp.parent.Faction == Faction.OfPlayer && UpgradeBreakdown.BrokenSlot(comp) != null)
                {
                    culprits.Add(comp.parent);
                }
            }
        }

        return AlertReport.CulpritsAre(culprits);
    }
}
