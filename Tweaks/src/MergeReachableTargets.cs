using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace Ordo.Tweaks;

/// <summary>
/// Vanilla's merge work giver (<c>WorkGiver_Merge</c>, Complex Jobs' <c>FSFHaulMerge</c>) tops up a part stack from another
/// stack anywhere in the same storage group, the first that qualifies, and never checks the pawn can reach it. Reported: a
/// lifter on a MultiFloors level, beside a crate linked to storage in a part of the level it can only get to by stairs,
/// picked up a stack, failed to path to the target (<c>ErroredPather</c>), dropped it and was given the job again, for good.
/// Putting things into storage already checks reachability (<c>StoreUtility</c>); this does the same for merging, and takes the
/// nearest target to the stack rather than the first in the group's list. The prefix is vanilla's method with those two
/// changes; with the setting off, vanilla's runs.
/// </summary>
[StaticConstructorOnStartup]
public static class MergeReachableTargets
{
    private static readonly List<Thing> Candidates = new();

    static MergeReachableTargets()
    {
        new Harmony(typeof(MergeReachableTargets).Namespace).TryPatch(
            AccessTools.Method(typeof(WorkGiver_Merge), nameof(WorkGiver_Merge.JobOnThing)),
            "WorkGiver_Merge.JobOnThing",
            "pawns keep trying to merge stacks into ones they can't reach",
            prefix: new HarmonyMethod(Prefix_JobOnThing)
        );
    }

    public static bool Prefix_JobOnThing(
        Pawn pawn,
        Thing t,
        bool forced,
        ref Job __result
    )
    {
        if (!TweaksSettings.MergeReachableTargets || t.GetSlotGroup() is not { } slotGroup)
            return true;

        __result = null;
        if (t.stackCount == t.def.stackLimit || !HaulAIUtility.PawnCanAutomaticallyHaul(pawn, t, forced))
            return false;
        if (!pawn.CanReserve(t.Position, 1, -1, null, forced))
            return false;

        ISlotGroup group = slotGroup;
        group = group.StorageGroup ?? group;
        Candidates.Clear();
        foreach (var held in group.HeldThings)
        {
            // Vanilla's checks, the cheap ones here
            if (held != t && held.CanStackWith(t) && (forced || held.stackCount >= t.stackCount) && held.stackCount < held.def.stackLimit
                && !held.IsForbidden(pawn.Faction) && held.Position.InAllowedArea(pawn))
                Candidates.Add(held);
        }

        Candidates.SortBy(held => held.Position.DistanceToSquared(t.Position));
        try
        {
            foreach (var held in Candidates)
            {
                if (!pawn.CanReserve(held.Position, 1, -1, null, forced) || !pawn.CanReserve(held)
                    || !held.Position.IsValidStorageFor(held.Map, t) || held.Position.ContainsStaticFire(held.Map)
                    || !pawn.CanReach(held.Position, PathEndMode.OnCell, Danger.Deadly))
                    continue;

                var job = JobMaker.MakeJob(JobDefOf.HaulToCell, t, held.Position);
                job.count = Mathf.Min(held.def.stackLimit - held.stackCount, t.stackCount);
                job.haulMode = HaulMode.ToCellStorage;
                __result = job;
                return false;
            }
        }
        finally
        {
            Candidates.Clear();
        }

        JobFailReason.Is("NoMergeTarget".Translate());
        return false;
    }
}
