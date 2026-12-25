using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Ordo.Tweaks;

/// <summary>
/// With MultiFloors, each level of a base is its own map, and the health tab's "Add bill" menu only looks for a surgery's
/// ingredients on the patient's level: medicine or a part stored on another level counted as missing, so part installs
/// were hidden and other surgeries read "no herbal medicine". Doctors fetch from every level, so here only what no level
/// has is missing. A postfix on <c>RecipeDef.PotentiallyMissingIngredients</c> applies only while one of these menus is
/// built: vanilla's (inside <c>HealthCardUtility.DrawMedOperationsTab</c>, whose button builds the menu at once) and Dubs
/// Mint Menus' replacement (<c>DubsMintMenus.Patch_HealthCardUtility.recipeOptionsMaker</c>, patched by name). The Numbers
/// injuries column calls <see cref="MissingIngredients"/> itself. Nothing is patched without MultiFloors.
/// </summary>
[StaticConstructorOnStartup]
public static class SurgeryIngredientsAcrossLevels
{
    // Set while a surgery menu is being built
    private static bool inMenu;
    // Set while MissingIngredients asks each level, so the postfix leaves those calls alone
    private static bool computing;

    static SurgeryIngredientsAcrossLevels()
    {
        if (!ToolsLevels.Active)
        {
            return;
        }

        var harmony = new Harmony(typeof(SurgeryIngredientsAcrossLevels).Namespace + ".SurgeryIngredientsAcrossLevels");
        var enter = new HarmonyMethod(typeof(SurgeryIngredientsAcrossLevels), nameof(Prefix_EnterMenu));
        var leave = new HarmonyMethod(typeof(SurgeryIngredientsAcrossLevels), nameof(Finalizer_LeaveMenu));
        harmony.TryPatch(
            AccessTools.Method(typeof(HealthCardUtility), "DrawMedOperationsTab"),
            "HealthCardUtility.DrawMedOperationsTab",
            "the health tab's Add bill menu only finds surgery ingredients on the patient's level",
            prefix: enter,
            finalizer: leave
        );
        var mintMenus = AccessTools.TypeByName("DubsMintMenus.Patch_HealthCardUtility");
        if (mintMenus != null)
        {
            harmony.TryPatch(
                AccessTools.Method(mintMenus, "recipeOptionsMaker"),
                "DubsMintMenus.Patch_HealthCardUtility.recipeOptionsMaker",
                "Dubs Mint Menus' Add bill menu only finds surgery ingredients on the patient's level",
                prefix: enter,
                finalizer: leave
            );
        }

        harmony.TryPatch(
            AccessTools.Method(typeof(RecipeDef), nameof(RecipeDef.PotentiallyMissingIngredients)),
            "RecipeDef.PotentiallyMissingIngredients",
            "the health tab's Add bill menu only finds surgery ingredients on the patient's level",
            postfix: new HarmonyMethod(typeof(SurgeryIngredientsAcrossLevels), nameof(Postfix_PotentiallyMissingIngredients))
        );
    }

    /// <summary>
    /// The ingredients a recipe lacks for a doctor on any level of the map's stack: what none of them has. Just the map's
    /// own check without MultiFloors or levels.
    /// </summary>
    public static List<ThingDef> MissingIngredients(RecipeDef recipe, Map map)
    {
        var wasComputing = computing;
        computing = true;
        try
        {
            var missing = recipe.PotentiallyMissingIngredients(null, map).ToList();
            if (missing.Count == 0 || map == null || !ToolsLevels.Active)
            {
                return missing;
            }

            foreach (var level in ToolsLevels.Stack(map).Skip(1))
            {
                var onLevel = recipe.PotentiallyMissingIngredients(null, level).ToHashSet();
                missing.RemoveAll(def => !onLevel.Contains(def));
                if (missing.Count == 0)
                {
                    break;
                }
            }

            return missing;
        }
        finally
        {
            computing = wasComputing;
        }
    }

    public static void Prefix_EnterMenu(out bool __state)
    {
        __state = inMenu;
        inMenu = true;
    }

    public static void Finalizer_LeaveMenu(bool __state) => inMenu = __state;

    public static void Postfix_PotentiallyMissingIngredients(RecipeDef __instance, Pawn billDoer, Map map,
        ref IEnumerable<ThingDef> __result)
    {
        if (!inMenu || computing || billDoer != null || map == null)
        {
            return;
        }

        __result = MissingIngredients(__instance, map);
    }
}
