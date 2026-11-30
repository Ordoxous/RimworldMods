using HarmonyLib;
using RimWorld;
using Verse;

namespace Ordo.IngredientStaging;

/// <summary>
/// Better Workbench Management (falconne.bwm), patched by name only when it's active, so the mod has no reference to it.
/// Its copy and paste makes a new bill and copies settings across with ExtendedBillDataStorage.MirrorBills rather than
/// Bill.Clone, and linked bills are kept alike through the same method, so "Pre-stage ingredients" goes with them there.
/// Its count for "Do until X" adds the other products its output filter allows, counted its own way, which never sees
/// staged items.
/// </summary>
public static class BetterWorkbenchManagement
{
    public const string PackageId = "falconne.bwm";

    public static void Patch(
        Harmony harmony
    )
    {
        if (!ModsConfig.IsActive(PackageId))
        {
            return;
        }

        harmony.TryPatch(
            AccessTools.Method("ImprovedWorkbenches.ExtendedBillDataStorage:MirrorBills"),
            "Better Workbench Management's ExtendedBillDataStorage.MirrorBills",
            "its bill paste and linked bills don't carry \"Pre-stage ingredients\"",
            postfix: new HarmonyMethod(typeof(BetterWorkbenchManagement), nameof(MirrorBills_Postfix))
        );
        harmony.TryPatch(
            AccessTools.Method("ImprovedWorkbenches.RecipeWorkerCounter_CountProducts_Detour:CountProducts"),
            "Better Workbench Management's RecipeWorkerCounter_CountProducts_Detour.CountProducts",
            "\"Do until X\" bills don't count staged items among the other products their output filter allows",
            postfix: new HarmonyMethod(typeof(BetterWorkbenchManagement), nameof(CountProducts_Postfix))
        );
    }

    // Pasting a bill, or changing one of a linked set, makes the other bill's flag match, cleared as well as set
    private static void MirrorBills_Postfix(
        Bill_Production sourceBill,
        Bill_Production destinationBill
    )
    {
        if (sourceBill == null || destinationBill == null)
        {
            return;
        }

        var flagged = BillStaging.IsFlagged(sourceBill);
        if (BillStaging.IsFlagged(destinationBill) != flagged)
        {
            BillStaging.SetFlagged(destinationBill, flagged);
        }
    }

    // Only for the other products: the recipe's own product goes through RecipeWorkerCounter.CountProducts, which has its
    // own postfix
    private static void CountProducts_Postfix(
        ThingDef productThingDef,
        Bill_Production bill,
        RecipeWorkerCounter recipeWorkerCounter,
        bool defaultProduct,
        ref int __result
    )
    {
        if (!defaultProduct)
        {
            __result = ResourceCounts.AddStagedProducts(recipeWorkerCounter, bill, productThingDef, __result);
        }
    }
}
