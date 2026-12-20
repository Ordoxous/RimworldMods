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
    public override bool ShouldOpportunisticallyRopeAnimal(Pawn animal)
    {
        if (animal == job.targetA.Thing || animal.roping.RopedByPawn == pawn || animal.Faction != pawn.Faction)
            return false;
        if (!GrazingUtility.IsGrazer(animal) || GrazingUtility.IsGrazing(animal) || GrazingUtility.BusyElsewhere(animal))
            return false;
        if (animal.roping.IsRopedByPawn || animal.InMentalState || !pawn.CanReserve(animal))
            return false;
        return GrazingUtility.BestPostFor(pawn, animal) == HitchingPost;
    }
}
