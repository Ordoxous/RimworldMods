using HarmonyLib;
using RimWorld;
using Verse;

namespace Ordo.WorkbenchUpgrades;

[StaticConstructorOnStartup]
public static class Patches
{
    public static readonly Harmony Harmony = new(typeof(Patches).Namespace);

    static Patches()
    {
        Harmony.TryPatch(
            AccessTools.Method(typeof(WealthWatcher), "CalculateWealthItems"),
            "WealthWatcher.CalculateWealthItems",
            "fitted tools and attachments aren't counted in colony wealth",
            postfix: new HarmonyMethod(typeof(Patches), nameof(CalculateWealthItems_Postfix))
        );
    }

    // Vanilla gathers items with ThingOwnerUtility.GetAllThingsRecursively(map, …), which can't reach a bench's
    // UpgradeContainer, so fitted items are added here. Benches in fog are skipped, as vanilla skips fogged items.
    private static void CalculateWealthItems_Postfix(
        WealthWatcher __instance,
        ref float __result
    )
    {
        var map = __instance.map;
        foreach (var building in map.listerBuildings.allBuildingsColonist)
        {
            if (building.TryGetComp<CompUpgradeSlots>() is not { } slots || slots.FittedItems.Count == 0 || building.Position.Fogged(map))
            {
                continue;
            }

            foreach (var item in slots.FittedItems)
            {
                __result += item.MarketValue * item.stackCount;
            }
        }
    }
}
