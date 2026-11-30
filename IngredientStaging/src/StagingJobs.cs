using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace Ordo.IngredientStaging;

/// <summary>
/// Haulers bring a bench's staged bill one stack at a time. Each delivery reserves the bench's cell on its own reservation
/// layer, so a bench has one delivery under way at most: the next is worked out once the last has arrived, from what the
/// bench then holds, and two haulers can't both bring the same missing steel.
/// </summary>
public class WorkGiver_StageIngredients : WorkGiver_Scanner
{
    public override PathEndMode PathEndMode => PathEndMode.Touch;

    public override IEnumerable<Thing> PotentialWorkThingsGlobal(
        Pawn pawn
    )
    {
        var benches = StagingTracker.For(pawn.Map)?.Benches;
        if (benches == null)
        {
            yield break;
        }

        // Only the cheap checks: JobOnThing makes the full one (WantsDelivery asks the bill's ShouldDoNow, which may count
        // products) for the benches the scan reaches
        for (var i = 0; i < benches.Count; i++)
        {
            if (benches[i].StagedFor != null && !benches[i].LookThrottled)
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
        var comp = CompIngredientStaging.For(thing);
        if (comp == null
            || (!forced && comp.LookThrottled)
            || !StagingDelivery.WantsDelivery(comp)
            || thing.IsForbidden(pawn)
            || thing.IsBurning()
            || !pawn.CanReserve(thing.Position, 1, -1, StagingDefOf.Ordo_StagingDelivery, forced))
        {
            return null;
        }

        if (!StagingDelivery.TryFindDelivery(comp, pawn, out var ingredient, out var count))
        {
            comp.ThrottleLooking();
            return null;
        }

        count = Mathf.Min(count, pawn.carryTracker.AvailableStackSpace(ingredient.def));
        if (count <= 0)
        {
            return null;
        }

        var job = JobMaker.MakeJob(StagingDefOf.Ordo_StageIngredient, ingredient, thing);
        job.count = count;
        return job;
    }
}

/// <summary>
/// Fetches one stack and puts what the bench's staged bill still wants of it into the bench. Whatever it doesn't want, if
/// things changed on the way, is dropped beside the bench when the job ends, and hauled back to storage as usual.
/// </summary>
public class JobDriver_StageIngredient : JobDriver
{
    private const TargetIndex IngredientIndex = TargetIndex.A;
    private const TargetIndex BenchIndex = TargetIndex.B;

    private Thing Bench => job.GetTarget(BenchIndex).Thing;

    private CompIngredientStaging Comp => CompIngredientStaging.For(Bench);

    public override bool TryMakePreToilReservations(
        bool errorOnFailed
    ) => pawn.Reserve(Bench.Position, job, 1, -1, StagingDefOf.Ordo_StagingDelivery, errorOnFailed)
         && pawn.Reserve(job.GetTarget(IngredientIndex), job, 1, job.count, null, errorOnFailed);

    public override IEnumerable<Toil> MakeNewToils()
    {
        this.FailOnDespawnedNullOrForbidden(BenchIndex);
        this.FailOnBurningImmobile(BenchIndex);
        this.FailOn(() => Comp == null || !StagingDelivery.WantsDelivery(Comp));
        yield return Toils_Goto.GotoThing(IngredientIndex, PathEndMode.ClosestTouch)
            .FailOnDespawnedNullOrForbidden(IngredientIndex)
            .FailOnSomeonePhysicallyInteracting(IngredientIndex);
        yield return Toils_Haul.StartCarryThing(IngredientIndex);
        yield return Toils_Goto.GotoThing(BenchIndex, PathEndMode.Touch);
        yield return StageCarried();
    }

    private Toil StageCarried()
    {
        var toil = ToilMaker.MakeToil("StageCarried");
        toil.initAction = () =>
        {
            var carried = pawn.carryTracker.CarriedThing;
            var comp = Comp;
            if (carried == null || comp == null)
            {
                return;
            }

            var count = Mathf.Min(StagingDelivery.CountToStage(comp, pawn, carried), carried.stackCount);
            if (count > 0)
            {
                comp.Stage(carried, count);
            }
        };
        toil.defaultCompleteMode = ToilCompleteMode.Instant;
        return toil;
    }
}
