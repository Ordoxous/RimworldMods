using HarmonyLib;
using Verse;

namespace Ordo.OutfitPlanner;

// The catalog caches apparel and recipe defs, which a def hot reload replaces, so it's rebuilt after one
[StaticConstructorOnStartup]
public static class OutfitPlannerStartup
{
    static OutfitPlannerStartup()
    {
        new Harmony(typeof(OutfitPlannerStartup).Namespace).TryPatch(
            AccessTools.Method(typeof(PlayDataLoader), "HotReloadDefs"),
            "PlayDataLoader.HotReloadDefs",
            "the planner keeps listing the old defs after a def hot reload",
            postfix: new HarmonyMethod(typeof(OutfitPlannerStartup), nameof(HotReloadDefsPostfix)));
    }

    // HotReloadDefs only queues the reload, so the reset is queued after it
    private static void HotReloadDefsPostfix() =>
        LongEventHandler.QueueLongEvent(ApparelCatalog.Reset, "LoadingLongEvent", false, null);
}
