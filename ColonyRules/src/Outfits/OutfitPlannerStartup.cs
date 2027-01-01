using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace Ordo.OutfitPlanner;

// The catalog caches apparel and recipe defs, which a def hot reload replaces, so it's rebuilt after one. A bench's bill
// tab gets a button to open the planner, drawn after the tab whether vanilla or Nice Bill Tab drew it.
[StaticConstructorOnStartup]
public static class OutfitPlannerStartup
{
    // The T-shirt's icon, which reads as "apparel" at button size
    public static readonly Texture2D ButtonIcon = DefDatabase<ThingDef>.GetNamedSilentFail("Apparel_BasicShirt")?.uiIcon
        ?? ContentFinder<Texture2D>.Get("UI/Commands/LoadTransporter", reportFailure: false)
        ?? BaseContent.BadTex;

    static OutfitPlannerStartup()
    {
        if (!Ordo.ColonyRules.Parts.Outfits)
            return;
        var harmony = new Harmony(Ordo.ColonyRules.ColonyRulesMod.HarmonyId);
        harmony.TryPatch(
            AccessTools.Method(typeof(PlayDataLoader), "HotReloadDefs"),
            "PlayDataLoader.HotReloadDefs",
            "the planner keeps listing the old defs after a def hot reload",
            postfix: new HarmonyMethod(typeof(OutfitPlannerStartup), nameof(HotReloadDefsPostfix)));
        harmony.TryPatch(
            AccessTools.Method(typeof(ITab_Bills), "FillTab"),
            "ITab_Bills.FillTab",
            "a bench's bill tab has no button to open the outfit planner",
            postfix: new HarmonyMethod(typeof(OutfitPlannerStartup), nameof(FillTabPostfix)));
    }

    // HotReloadDefs only queues the reload, so the reset is queued after it
    private static void HotReloadDefsPostfix() =>
        LongEventHandler.QueueLongEvent(ApparelCatalog.Reset, "LoadingLongEvent", false, null);

    // Top right, left of the icons vanilla (paste, 48 from the edge) and Nice Bill Tab (its switch, 48 or 72 from the
    // edge) put there, and clear of Nice Bill Tab's search box. Its dev mode button, at 96, can be covered.
    private static void FillTabPostfix(
        ITab_Bills __instance
    )
    {
        var button = new Rect(__instance.size.x - 100f, 3f, 24f, 24f);
        if (Widgets.ButtonImageFitted(button, ButtonIcon))
        {
            MainTabWindow_OutfitPlanner.Toggle();
        }

        TooltipHandler.TipRegion(button, "Ordo.OutfitPlanner.OpenTip".Translate());
    }
}
