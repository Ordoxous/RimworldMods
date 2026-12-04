using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using BiotechPatch;
using BiotechPatch.HemogenFarmAnyone;
using HarmonyLib;
using MultiFloors;
using RimWorld;
using Verse;

namespace Ordo.Tweaks;

[StaticConstructorOnStartup]
public class HemogenTilSet
{
    static HemogenTilSet()
    {
        if (!ModsConfig.IsActive("biotechpatch.1trickPwnyta"))
            return;

        Patch(new Harmony(typeof(HemogenTilSet).Namespace));
    }

    // Kept out of the static constructor so BiotechPatch types are only resolved when the mod is active. The prefix is
    // named, not passed as a delegate: C# caches a method group's delegate in a static field of its type
    // (Func<Comp_HemogenFarm, bool>), and dev mode's ReportProbablyMissingAttributes reads every static field's type.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Patch(Harmony harmony)
    {
        harmony.TryPatch(
            AccessTools.Method(typeof(Comp_HemogenFarm), nameof(Comp_HemogenFarm.CompTick)),
            "BiotechPatch's Comp_HemogenFarm.CompTick",
            "hemogen farming isn't capped at the pack limit set in Tweaks",
            prefix: new HarmonyMethod(typeof(HemogenTilSet), nameof(Prefix_Comp_HemogenFarm_CompTick))
        );
    }

    public static bool Prefix_Comp_HemogenFarm_CompTick(Comp_HemogenFarm __instance)
    {
        // Caravan and transport pod pawns still tick comps but have no map
        if (!__instance.Pawn.Spawned || !__instance.Pawn.IsHashIntervalTick(15000))
        {
            return false;
        }

        // Checked after the interval, since this runs every tick. The original only acts on this interval too
        if (!TweaksSettings.LimitHemogenFarming)
        {
            return true;
        }

        if (
            !BiotechPatchSettings.HemogenFarmAnyone
            || !__instance.HemogenFarmEnabled
            || __instance.Pawn.IsPrisoner
            || !SanguophageUtility.CanSafelyBeQueuedForHemogenExtraction(__instance.Pawn)
            || __instance.Pawn.BillStack.Bills.Any(b => b.recipe == RecipeDefOf.ExtractHemogenPack)
        )
        {
            return false;
        }

        var map = __instance.Pawn.Map;
        var packCount = PackCount(map);
        if (MultiFloorsActive)
        {
            packCount += OtherLevels(map).Sum(PackCount);
        }

        if (packCount >= TweaksSettings.HemogenPackCap)
        {
            return false;
        }

        HealthCardUtility.CreateSurgeryBill(__instance.Pawn, RecipeDefOf.ExtractHemogenPack, null, sendMessages: false);
        return false;
    }

    private static int PackCount(Map map) => map.listerThings.ThingsOfDef(ThingDefOf.HemogenPack).Sum(t => t.stackCount);

    private static readonly bool MultiFloorsActive = ModsConfig.IsActive("telardo.MultiFloors");

    // MultiFloors makes each level of a base its own map, so packs stored on another level aren't on the colonist's.
    // Its types are only touched here, which runs only when it's active.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static List<Map> OtherLevels(Map map) =>
        map.TryGetLevelControllerOnCurrentTile(out var controller) ? controller.GetAllLevelMaps(except: map).ToList() : [];
}
