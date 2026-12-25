using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
using Verse.AI;

namespace Ordo.WorkbenchUpgrades;

/// <summary>
/// Works out what a colonist should do at a bench whose slots aren't satisfied: take out what's not wanted, or bring the
/// best acceptable item for a slot. A slot keeps what it holds until something better is found, so a worn tool goes on
/// working until there's a spare.
/// </summary>
public static class UpgradeFitting
{
    // How good an item is for a slot: its quality multiplier times its condition
    public static float Score(
        Thing item
    )
    {
        var quality = item.TryGetQuality(out var q) ? UpgradeScale.QualityMultiplier(q) : 1f;
        var condition = item.def.useHitPoints && item.MaxHitPoints > 0 ? (float)item.HitPoints / item.MaxHitPoints : 1f;
        return quality * condition;
    }

    // The upgrades a slot would take
    private static IEnumerable<WorkbenchUpgradeDef> WantedDefs(
        CompUpgradeSlots comp,
        UpgradeSlot slot
    )
    {
        if (slot.wantBest)
        {
            return comp.Candidates(slot.kind).Where(upgrade => upgrade == slot.Fitted || comp.CanWant(slot, upgrade, out _));
        }

        return slot.wanted != null ? new[] { slot.wanted } : Enumerable.Empty<WorkbenchUpgradeDef>();
    }

    // Whether item would improve on what the slot holds
    private static bool Improves(
        UpgradeSlot slot,
        Thing item
    )
    {
        if (slot.item == null || !slot.Acceptable(slot.item))
        {
            return true;
        }

        return !slot.wantBest && slot.Fitted != slot.wanted || Score(item) > Score(slot.item);
    }

    /// <summary>
    /// The best spawned item that would satisfy an unsatisfied slot, or null. With a pawn, only items it can reserve and
    /// reach; without one, any the colony hasn't forbidden.
    /// </summary>
    public static Thing FindItemFor(
        CompUpgradeSlots comp,
        UpgradeSlot slot,
        Pawn pawn = null,
        bool forced = false
    )
    {
        if (slot.Satisfied || slot.WantsEmpty || slot.kind == UpgradeKind.Modification)
        {
            return null;
        }

        return BestOn(comp.parent.Map, comp, slot, pawn, forced);
    }

    // The best item for the slot on the map, as FindItemFor
    private static Thing BestOn(
        Map map,
        CompUpgradeSlots comp,
        UpgradeSlot slot,
        Pawn pawn,
        bool forced
    )
    {
        Thing best = null;
        var bestScore = float.MinValue;
        foreach (var upgrade in WantedDefs(comp, slot))
        {
            foreach (var item in map.listerThings.ThingsOfDef(upgrade.thing))
            {
                if (!item.Spawned || !slot.Acceptable(item) || !Improves(slot, item))
                {
                    continue;
                }

                if (pawn == null ? item.IsForbidden(Faction.OfPlayer) : item.IsForbidden(pawn) || !pawn.CanReserveAndReach(item, PathEndMode.ClosestTouch, Danger.Deadly, 1, -1, null, forced))
                {
                    continue;
                }

                var score = Score(item);
                if (score > bestScore)
                {
                    best = item;
                    bestScore = score;
                }
            }
        }

        return best;
    }

    /// <summary>The unsatisfied slot an item brought to the bench should go into, or null if none wants it now.</summary>
    public static UpgradeSlot SlotFor(
        CompUpgradeSlots comp,
        Thing item
    )
    {
        var upgrade = item.TryGetComp<CompUpgradeItem>()?.Upgrade;
        if (upgrade == null)
        {
            return null;
        }

        return comp.SlotsOf(upgrade.kind).FirstOrDefault(slot => !slot.Satisfied && WantedDefs(comp, slot).Contains(upgrade)
                                                                 && slot.Acceptable(item) && Improves(slot, item));
    }

    // A slot holding something the player wants gone
    public static UpgradeSlot SlotToEmpty(
        CompUpgradeSlots comp,
        UpgradeKind kind
    ) => comp.SlotsOf(kind).FirstOrDefault(slot => slot.WantsEmpty && slot.item != null);

    /// <summary>The next job for a pawn at a bench, for slots of the given kind, or null.</summary>
    public static Job JobFor(
        Pawn pawn,
        CompUpgradeSlots comp,
        UpgradeKind kind,
        bool forced
    )
    {
        if (SlotToEmpty(comp, kind) != null)
        {
            return JobMaker.MakeJob(UpgradeDefOf.Ordo_RemoveUpgrade, comp.parent);
        }

        foreach (var slot in comp.SlotsOf(kind))
        {
            if (FindItemFor(comp, slot, pawn, forced) is { } item)
            {
                var job = JobMaker.MakeJob(UpgradeDefOf.Ordo_FitUpgrade, comp.parent, item);
                job.count = 1;
                return job;
            }

            if (BringFromOtherLevels(comp, slot))
            {
                JobFailReason.Is("Ordo_WorkbenchUpgrades_OnItsWay".Translate());
            }
        }

        return null;
    }

    // With nothing for the slot on the bench's level, the best item on another level is marked to be hauled to it
    // (MultiFloors). Whether one is on its way.
    private static bool BringFromOtherLevels(
        CompUpgradeSlots comp,
        UpgradeSlot slot
    )
    {
        if (slot.Satisfied || slot.WantsEmpty || slot.kind == UpgradeKind.Modification)
        {
            return false;
        }

        var bench = comp.parent;
        if (MultiFloorsLevels.OnItsWay(bench, thing => slot.Acceptable(thing) && Improves(slot, thing)))
        {
            return true;
        }

        var best = MultiFloorsLevels.OtherLevels(bench.Map)
            .Select(level => BestOn(level, comp, slot, null, false))
            .Where(item => item != null)
            .OrderByDescending(Score)
            .FirstOrDefault();
        return best != null && MultiFloorsLevels.BringTo(best, bench, 1);
    }
}
