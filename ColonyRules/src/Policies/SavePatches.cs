using HarmonyLib;
using Ordo.DrugPolicyUi;
using RimWorld;

namespace Ordo.PolicyThings;

// What the mod adds to a saved policy. Applied when the mod is made, before the other patches: 1trickPwnyta's Defaults reads its
// default policies in a startup class that runs before ours, and writes them back at once, so what wasn't read was lost.
public static class SavePatches
{
    public static void Apply(
        Harmony harmony
    )
    {
        harmony.TryPatch(AccessTools.Method(typeof(ApparelPolicy), nameof(ApparelPolicy.ExposeData)), "ApparelPolicy.ExposeData",
            "apparel policy exceptions aren't saved", postfix: new HarmonyMethod(typeof(SavePatches), nameof(Apparel_Postfix)));
        harmony.TryPatch(AccessTools.Method(typeof(DrugPolicy), nameof(DrugPolicy.ExposeData)), "DrugPolicy.ExposeData",
            "group settings aren't saved", postfix: new HarmonyMethod(typeof(SavePatches), nameof(Drugs_Postfix)));
    }

    public static void Apparel_Postfix(
        ApparelPolicy __instance
    ) => ApparelExceptions.Expose(__instance);

    public static void Drugs_Postfix(
        DrugPolicy __instance
    ) => PolicyGroups.Expose(__instance);
}
