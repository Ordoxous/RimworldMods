using HarmonyLib;
using RimWorld;
using Verse;

namespace Ordo.Tweaks;

/// <summary>
/// Bills don't use ingredients in places the player hasn't discovered. Vanilla's search checks that an ingredient is allowed,
/// reservable and reachable, but not fogged (hauling does), so a worker opens a sealed room to fetch from it: a lifter with a
/// cremation bill went for the skeletons in an ancient one.
/// </summary>
[StaticConstructorOnStartup]
public static class FoggedIngredients
{
    static FoggedIngredients() =>
        new Harmony(typeof(FoggedIngredients).Namespace).TryPatch(
            AccessTools.Method(typeof(WorkGiver_DoBill), "IsUsableIngredient"),
            "WorkGiver_DoBill.IsUsableIngredient",
            "bills still use ingredients in undiscovered places",
            postfix: new HarmonyMethod(Postfix_IsUsableIngredient)
        );

    public static void Postfix_IsUsableIngredient(Thing t, ref bool __result)
    {
        // PositionHeld, as an ingredient may be inside a shelf or other container
        if (__result && t.MapHeld is { } map && t.PositionHeld.Fogged(map) && TweaksSettings.SkipFoggedIngredients)
            __result = false;
    }
}
