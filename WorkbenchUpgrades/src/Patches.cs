using System;
using System.Linq;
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

        // Bill_Production overrides the empty Bill.Notify_IterationCompleted, and Bill_ProductionWithUft calls it
        Harmony.TryPatch(
            AccessTools.Method(typeof(Bill_Production), nameof(Bill_Production.Notify_IterationCompleted)),
            "Bill_Production.Notify_IterationCompleted",
            "tools don't wear and consumables don't run out at benches",
            postfix: new HarmonyMethod(typeof(Patches), nameof(IterationCompleted_Postfix))
        );
        if (Harmony.TryPatch(
                AccessTools.Method(typeof(GenRecipe), "PostProcessProduct"),
                "GenRecipe.PostProcessProduct",
                "upgrades don't raise the quality of what's made",
                prefix: new HarmonyMethod(typeof(ProductEffectPatches), nameof(ProductEffectPatches.PostProcessProduct_Prefix)),
                finalizer: new HarmonyMethod(typeof(ProductEffectPatches), nameof(ProductEffectPatches.PostProcessProduct_Finalizer))
            ))
        {
            Harmony.TryPatch(
                AccessTools.Method(typeof(QualityUtility), nameof(QualityUtility.GenerateQualityCreatedByPawn),
                    new[] { typeof(Pawn), typeof(SkillDef), typeof(bool) }),
                "QualityUtility.GenerateQualityCreatedByPawn",
                "upgrades don't raise the quality of what's made",
                postfix: new HarmonyMethod(typeof(ProductEffectPatches), nameof(ProductEffectPatches.GenerateQuality_Postfix))
            );
        }

        Harmony.TryPatch(
            AccessTools.Method(typeof(GenRecipe), nameof(GenRecipe.MakeRecipeProducts)),
            "GenRecipe.MakeRecipeProducts",
            "upgrades don't raise yields or hold off butchery's filth",
            // First, so it wraps vanilla's own enumeration: other mods' postfixes may turn the products into a list, which runs
            // the butchery (and makes its blood) inside their postfix, before a later wrapper could hold the filth off
            postfix: new HarmonyMethod(typeof(ProductEffectPatches), nameof(ProductEffectPatches.MakeRecipeProducts_Postfix)) { priority = Priority.First }
        );
        Harmony.TryPatch(
            AccessTools.Method(typeof(CompFoodPoisonable), nameof(CompFoodPoisonable.Notify_RecipeProduced)),
            "CompFoodPoisonable.Notify_RecipeProduced",
            "kitchen upgrades don't lower food poisoning",
            postfix: new HarmonyMethod(typeof(ProductEffectPatches), nameof(ProductEffectPatches.FoodPoison_Postfix))
        );
        Harmony.TryPatch(
            AccessTools.Method(typeof(CompRefuelable), nameof(CompRefuelable.ConsumeFuel)),
            "CompRefuelable.ConsumeFuel",
            "upgrades don't change how much fuel a bench burns",
            prefix: new HarmonyMethod(typeof(RunningEffectPatches), nameof(RunningEffectPatches.ConsumeFuel_Prefix))
        );
        Harmony.TryPatch(
            AccessTools.PropertySetter(typeof(CompPowerTrader), nameof(CompPowerTrader.PowerOutput)),
            "CompPowerTrader.PowerOutput",
            "upgrades don't change how much power a bench draws",
            prefix: new HarmonyMethod(typeof(RunningEffectPatches), nameof(RunningEffectPatches.SetPowerOutput_Prefix))
        );
        foreach (var method in AccessTools.GetDeclaredMethods(typeof(FilthMaker)).Where(m => m.Name == nameof(FilthMaker.TryMakeFilth)))
        {
            Harmony.TryPatch(method, "FilthMaker.TryMakeFilth", "upgrades don't stop bills making filth",
                prefix: new HarmonyMethod(typeof(RunningEffectPatches), nameof(RunningEffectPatches.TryMakeFilth_Prefix)));
        }

        if (Harmony.TryPatch(
                AccessTools.Method(typeof(WorkGiver_DoBill), "StartOrResumeBillJob"),
                "WorkGiver_DoBill.StartOrResumeBillJob",
                "upgrades don't lower skill requirements",
                prefix: new HarmonyMethod(typeof(BillEffectPatches), nameof(BillEffectPatches.StartOrResumeBillJob_Prefix)),
                finalizer: new HarmonyMethod(typeof(BillEffectPatches), nameof(BillEffectPatches.StartOrResumeBillJob_Finalizer))
            ))
        {
            Harmony.TryPatch(
                AccessTools.Method(typeof(RecipeDef), nameof(RecipeDef.FirstSkillRequirementPawnDoesntSatisfy)),
                "RecipeDef.FirstSkillRequirementPawnDoesntSatisfy",
                "upgrades don't lower skill requirements",
                postfix: new HarmonyMethod(typeof(BillEffectPatches), nameof(BillEffectPatches.FirstSkillRequirement_Postfix))
            );
        }

        Harmony.TryPatch(
            AccessTools.Method(typeof(RecipeWorker), nameof(RecipeWorker.GetIngredientCount)),
            "RecipeWorker.GetIngredientCount",
            "upgrades don't lower ingredient costs",
            postfix: new HarmonyMethod(typeof(BillEffectPatches), nameof(BillEffectPatches.GetIngredientCount_Postfix))
        );
        Harmony.TryPatch(
            AccessTools.PropertyGetter(typeof(Bill_Mech), nameof(Bill_Mech.WorkSpeedMultiplier)),
            "Bill_Mech.WorkSpeedMultiplier",
            "upgrades don't speed up mech gestation",
            postfix: new HarmonyMethod(typeof(BillEffectPatches), nameof(BillEffectPatches.WorkSpeedMultiplier_Postfix))
        );
        Harmony.TryPatch(
            AccessTools.Method(typeof(ResearchManager), nameof(ResearchManager.ResearchPerformed)),
            "ResearchManager.ResearchPerformed",
            "research benches' tools don't wear",
            postfix: new HarmonyMethod(typeof(Patches), nameof(ResearchPerformed_Postfix))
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

    // A finished bill wears the bench's tools by its work amount and uses a charge from each consumable
    private static void IterationCompleted_Postfix(
        Bill_Production __instance
    )
    {
        if ((__instance.billStack?.billGiver as Thing)?.TryGetComp<CompUpgradeSlots>() is not { } comp)
        {
            return;
        }

        float work;
        try
        {
            work = __instance.recipe.WorkAmountTotal(null);
        }
        catch (Exception)
        {
            work = __instance.recipe.workAmount;
        }

        UpgradeWear.Notify_WorkDone(comp, work, 1);
    }

    // Called each tick of research with the work done, which already includes the bench's speed; the bench is the
    // researcher's job target
    private static void ResearchPerformed_Postfix(
        float amount,
        Pawn researcher
    )
    {
        if (researcher?.CurJob?.targetA.Thing?.TryGetComp<CompUpgradeSlots>() is { } comp)
        {
            comp.Notify_ResearchWork(amount);
        }
    }
}
