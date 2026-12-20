using HarmonyLib;
using RimWorld;
using Verse;

namespace Ordo.AnimalGrazing;

[StaticConstructorOnStartup]
public static class Patches
{
    static Patches()
    {
        var harmony = new Harmony(typeof(Patches).Namespace);

        // The game registers an animal with a hitching spot only for the caravan hitching spot's def
        harmony.TryPatch(
            AccessTools.Method(typeof(Pawn_RopeTracker), nameof(Pawn_RopeTracker.RopeToSpot)),
            "Pawn_RopeTracker.RopeToSpot",
            "animals tied to a grazing post aren't counted by it and are led straight back to their pen",
            postfix: new HarmonyMethod(RopeToSpot_Postfix)
        );

        // Every pen roping goes through here: the work givers, rebalancing and pen ropers picking up extra animals
        harmony.TryPatch(
            AccessTools.Method(typeof(AnimalPenUtility), nameof(AnimalPenUtility.GetPenAnimalShouldBeTakenTo)),
            "AnimalPenUtility.GetPenAnimalShouldBeTakenTo",
            "handlers lead grazing animals back to their pen at once",
            prefix: new HarmonyMethod(GetPenAnimalShouldBeTakenTo_Prefix)
        );
    }

    private static void RopeToSpot_Postfix(
        Pawn_RopeTracker __instance,
        IntVec3 spot
    )
    {
        if (__instance.hitchingSpotInt != null)
            return;
        var pawn = __instance.pawn;
        if (pawn?.Map == null)
            return;
        var edifice = spot.GetEdifice(pawn.Map);
        var post = edifice?.GetComp<CompGrazingPost>();
        if (post == null)
            return;
        __instance.hitchingSpotInt = edifice;
        post.AddPawn(pawn);
    }

    private static bool GetPenAnimalShouldBeTakenTo_Prefix(
        Pawn animal,
        ref string jobFailReason,
        ref CompAnimalPenMarker __result
    )
    {
        if (animal == null || !GrazingUtility.IsGrazing(animal))
            return true;
        jobFailReason = null;
        __result = null;
        return false;
    }
}
