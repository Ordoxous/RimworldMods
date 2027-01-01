using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI;

namespace Ordo.AnimalGrazing;

/// <summary>Handlers lead livestock that a grazing post wants to that post, as vanilla leads them to a pen.</summary>
public class WorkGiver_TakeToGrazingPost : WorkGiver_InteractAnimal
{
    public WorkGiver_TakeToGrazingPost()
    {
        canInteractWhileSleeping = true;
    }

    public override bool ShouldSkip(
        Pawn pawn,
        bool forced = false
    ) => !GrazingUtility.AnyGrazingPost(pawn.Map);

    public override IEnumerable<Thing> PotentialWorkThingsGlobal(Pawn pawn) => pawn.Map.mapPawns.SpawnedPawnsInFaction(pawn.Faction);

    public override Job JobOnThing(
        Pawn pawn,
        Thing t,
        bool forced = false
    )
    {
        if (t is not Pawn animal || animal == pawn || animal.Faction != pawn.Faction || !GrazingUtility.IsGrazer(animal))
            return null;
        if (GrazingUtility.IsGrazing(animal) || GrazingUtility.BusyElsewhere(animal) || MountCompat.LeftForRider(pawn, animal))
            return null;
        if (animal.InMentalState && animal.MentalStateDef != MentalStateDefOf.Roaming)
            return null;
        if (!forced && animal.roping.IsRopedByPawn && animal.roping.RopedByPawn != pawn)
            return null;
        if (animal.Position.IsForbidden(pawn))
            return null;
        if (AnimalPenUtility.RopeAttachmentInteractionCell(pawn, animal) == IntVec3.Invalid)
        {
            JobFailReason.Is("CantRopeAnimalCantTouch".Translate());
            return null;
        }
        if (!forced && !pawn.CanReserve(animal))
            return null;
        if (!CanInteractWithAnimal(pawn, animal, out var reason, forced, canInteractWhileSleeping: true, ignoreSkillRequirements: true, canInteractWhileRoaming: true))
        {
            if (reason != null)
                JobFailReason.Is(reason);
            return null;
        }

        var post = GrazingUtility.BestPostFor(pawn, animal);
        if (post == null)
        {
            if (forced)
                JobFailReason.Is("Ordo_AnimalGrazing_NoRoom".Translate());
            return null;
        }
        return JobMaker.MakeJob(GrazingDefOf.Ordo_RopeToGrazingPost, animal, post);
    }
}
