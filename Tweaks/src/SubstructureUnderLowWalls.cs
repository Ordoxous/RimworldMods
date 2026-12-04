using HarmonyLib;
using RimWorld;
using Verse;

namespace Ordo.Tweaks;

/// <summary>
/// Lets gravship substructure be placed under low walls, such as VFE Medieval 2's low castle wall.
/// Vanilla lets substructure go under a building only when <c>PlaceWorker_InSubstructureFootprint.ForceAllowPlaceOver</c>
/// says so, which it does for buildings that fill their cell (walls); a low wall fills part of it and gets "Space already
/// occupied". A postfix also allows buildings marked <c>building.isPlaceOverableWall</c>, the mark vanilla gives walls and
/// the barricade (which already passes, not covering the floor), and mods their own wall kinds.
/// </summary>
[StaticConstructorOnStartup]
public static class SubstructureUnderLowWalls
{
    static SubstructureUnderLowWalls()
    {
        if (!ModsConfig.OdysseyActive)
            return;

        new Harmony(typeof(SubstructureUnderLowWalls).Namespace).TryPatch(
            AccessTools.Method(typeof(PlaceWorker_InSubstructureFootprint), nameof(PlaceWorker.ForceAllowPlaceOver)),
            "PlaceWorker_InSubstructureFootprint.ForceAllowPlaceOver",
            "substructure can't be placed under low walls",
            postfix: new HarmonyMethod(typeof(SubstructureUnderLowWalls), nameof(Postfix_ForceAllowPlaceOver))
        );
    }

    public static void Postfix_ForceAllowPlaceOver(
        BuildableDef otherDef,
        ref bool __result
    )
    {
        if (!__result && otherDef is ThingDef { building.isPlaceOverableWall: true } && TweaksSettings.SubstructureUnderLowWalls)
            __result = true;
    }
}
