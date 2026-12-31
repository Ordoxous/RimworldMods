using HarmonyLib;
using RimWorld;
using Verse;

namespace Ordo.Tweaks;

/// <summary>
/// Buildings that fly with a gravship keep their owners when those are away. As it lands, vanilla's
/// <c>CompAssignableToPawn.PostSwapMap</c> unassigns every owner who isn't on a map at that moment. It's meant for those
/// left behind, but also takes colonists out in a shuttle, transport pod or caravan, lent to a quest or staffing an
/// outpost. With MultiFloors, the ground deck lands before the upper decks, so even owners aboard, upstairs, lost theirs.
///
/// A prefix does the same check, but keeps an owner who is alive, still the colony's and only away. It covers every
/// building whose comp derives from <c>CompAssignableToPawn</c>: beds, thrones, meditation spots, deathrest caskets, and
/// other mods', such as Neural Supercharger Ownership's (which also gives one to Biotech for Gravship's floor supercharger).
/// </summary>
[StaticConstructorOnStartup]
public static class GravshipAssignments
{
    static GravshipAssignments()
    {
        if (!ModsConfig.OdysseyActive)
            return;

        new Harmony(typeof(GravshipAssignments).Namespace).TryPatch(
            AccessTools.Method(typeof(CompAssignableToPawn), nameof(CompAssignableToPawn.PostSwapMap)),
            "CompAssignableToPawn.PostSwapMap",
            "colonists who are away when a gravship lands lose their assigned beds and other buildings",
            prefix: new HarmonyMethod(typeof(GravshipAssignments), nameof(Prefix_PostSwapMap))
        );
    }

    public static bool Prefix_PostSwapMap(CompAssignableToPawn __instance)
    {
        if (!TweaksSettings.GravshipKeepsAssignments)
            return true;

        var owners = __instance.AssignedPawnsForReading;
        for (var i = owners.Count - 1; i >= 0; i--)
        {
            var owner = owners[i];
            if (owner.DestroyedOrNull() || (!owner.SpawnedOrAnyParentSpawned && !AwayPawns.IsAway(owner)))
                __instance.TryUnassignPawn(owner);
        }
        return false;
    }
}
