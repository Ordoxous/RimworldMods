using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI;

namespace Ordo.AnimalGrazing;

/// <summary>
/// Vanilla's lead-to-hitching-spot job, aimed at a grazing post: the roper ropes the animal, picks
/// up others bound for the same post on the way, and ties each one up on arrival.
/// </summary>
public class JobDriver_RopeToGrazingPost : JobDriver_RopeRoamerToHitchingPost
{
    public override IEnumerable<Toil> MakeNewToils()
    {
        // Someone may mount the animal while the handler is on the way: roping it would end the ride
        this.FailOn(() => job.targetA.Thing is Pawn animal && animal.roping?.RopedByPawn != pawn && !GrazingUtility.IsGrazing(animal)
            && MountCompat.LeftForRider(pawn, animal));
        return base.MakeNewToils();
    }

    public override bool ShouldOpportunisticallyRopeAnimal(Pawn animal)
    {
        if (animal == job.targetA.Thing || animal.roping.RopedByPawn == pawn || animal.Faction != pawn.Faction)
            return false;
        if (!GrazingUtility.IsGrazer(animal) || GrazingUtility.IsGrazing(animal) || GrazingUtility.BusyElsewhere(animal) || MountCompat.LeftForRider(pawn, animal))
            return false;
        if (animal.roping.IsRopedByPawn || animal.InMentalState || !pawn.CanReserve(animal))
            return false;
        return GrazingUtility.BestPostFor(pawn, animal) == HitchingPost;
    }
}
