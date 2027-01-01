using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Ordo.BillThings;
using RimWorld;
using UnityEngine;
using Verse;

namespace Ordo.BillPolicies;

[StaticConstructorOnStartup]
public static class PolicyPatches
{
    static PolicyPatches()
    {
        var harmony = new Harmony(BillThingsMod.HarmonyId);
        // Also with the part off, so that a copy keeps its crafting policy
        harmony.TryPatch(AccessTools.Method(typeof(Bill_Production), nameof(Bill_Production.Clone)),
            "Bill_Production.Clone", "a copied bill doesn't keep its crafting policy",
            postfix: new HarmonyMethod(typeof(PolicyPatches), nameof(Clone_Postfix)));
        harmony.TryPatch(AccessTools.Method(typeof(BillStack), nameof(BillStack.AddBill)),
            "BillStack.AddBill", "new bills don't get the default crafting policy, and pasted ones don't keep theirs",
            postfix: new HarmonyMethod(typeof(PolicyPatches), nameof(AddBill_Postfix)));
        if (!Ordo.ColonyRules.Parts.Bills)
            return;
        harmony.TryPatch(AccessTools.Method(typeof(Dialog_BillConfig), nameof(Dialog_BillConfig.DoWindowContents)),
            "Dialog_BillConfig.DoWindowContents", "bills have no crafting policy button",
            postfix: new HarmonyMethod(typeof(PolicyPatches), nameof(BillConfig_Postfix)));
        harmony.TryPatch(AccessTools.Method(typeof(Bill_Production), nameof(Bill_Production.Notify_IterationCompleted)),
            "Bill_Production.Notify_IterationCompleted",
            "finishing a bill with a shared repeat count lowers the count on every bill of its policy",
            postfix: new HarmonyMethod(typeof(PolicyPatches), nameof(IterationCompleted_Postfix)));
        if (BillSettings.BwmActive)
            harmony.TryPatch(BwmLinks.MirrorBills(), "ExtendedBillDataStorage.MirrorBills",
                "bills pasted with Better Workbench Management don't keep their crafting policy",
                postfix: new HarmonyMethod(typeof(PolicyPatches), nameof(MirrorBills_Postfix)));
        PolicyTag.Patch(harmony);
    }

    public static void BillConfig_Postfix(
        Dialog_BillConfig __instance,
        Rect inRect
    )
    {
        if (__instance.bill is Bill_Production bill)
            PolicyButton.Draw(bill, inRect);
    }

    public static void Clone_Postfix(
        Bill_Production __instance,
        Bill __result
    ) => CraftingPolicies.Notify_Cloned(__instance, __result as Bill_Production);

    public static void AddBill_Postfix(
        Bill bill
    )
    {
        if (bill is Bill_Production production)
            CraftingPolicies.Instance?.Notify_Added(production);
    }

    // Better Workbench Management pastes a new bill and copies the settings onto it, rather than cloning the copied one.
    // Not when it pastes settings into a bill already there (preserveTargetProduct), or keeps linked bills the same.
    public static void MirrorBills_Postfix(
        Bill_Production sourceBill,
        Bill_Production destinationBill,
        bool preserveTargetProduct,
        bool initialCopy
    )
    {
        var policies = CraftingPolicies.Instance;
        if (initialCopy && !preserveTargetProduct)
            policies?.Assign(destinationBill, policies.PolicyOf(sourceBill));
    }

    public static void IterationCompleted_Postfix(
        Bill_Production __instance
    ) => CraftingPolicies.Instance?.Notify_ChangedByGame(__instance);
}

// The "Policy: X" button at the bottom left of a production bill's window, beside Close
public static class PolicyButton
{
    public static void Draw(
        Bill_Production bill,
        Rect inRect
    )
    {
        var policies = CraftingPolicies.Instance;
        if (policies == null || bill.billStack == null)
            return;
        var width = (int)((inRect.width - 34f) / 3f);
        var rect = new Rect(inRect.x, inRect.yMax - Window.CloseButSize.y, width, Window.CloseButSize.y);
        var policy = policies.PolicyOf(bill);
        policies.Mismatches(bill, mismatches);
        var label = policy == null
            ? "Ordo_BillThings_NoPolicy".Translate().ToString()
            : "Ordo_BillThings_PolicyButton".Translate(policy.label).ToString() + (mismatches.Count > 0 ? " (!)" : "");
        if (Widgets.ButtonText(rect, label, true, true, mismatches.Count > 0 ? WarningColor : Color.white))
            Find.WindowStack.Add(new FloatMenu(Options(bill, policies, policy)));
        var tip = policy == null
            ? "Ordo_BillThings_NoPolicyTip".Translate().ToString()
            : "Ordo_BillThings_PolicyTip".Translate(policy.label, policy.bills.Count - 1).ToString();
        if (mismatches.Count > 0)
            tip += "\n\n" + Dialog_ManageCraftingPolicies.MismatchTip(mismatches);
        TooltipHandler.TipRegion(rect, tip);
    }

    private static readonly Color WarningColor = new(1f, 0.7f, 0.3f);
    private static readonly List<(PolicyField field, string reason)> mismatches = new();

    public static List<FloatMenuOption> Options(
        Bill_Production bill,
        CraftingPolicies policies,
        CraftingPolicy current
    )
    {
        var options = new List<FloatMenuOption>
        {
            new("Ordo_BillThings_NoPolicyOption".Translate(), () => policies.Assign(bill, null)),
        };
        foreach (var policy in policies.All.OrderBy(policy => policy.label))
        {
            options.Add(policy == current
                ? new FloatMenuOption(policy.label, () => { }, Widgets.CheckboxOnTex, Color.white)
                : new FloatMenuOption(policy.label, () => policies.Assign(bill, policy)));
        }

        options.Add(new FloatMenuOption("Ordo_BillThings_NewFromBill".Translate(), () =>
        {
            var policy = policies.MakeFromBill(bill);
            Find.WindowStack.Add(new Dialog_RenamePolicy(policy));
        }));
        options.Add(new FloatMenuOption("Ordo_BillThings_Manage".Translate(),
            () => Find.WindowStack.Add(new Dialog_ManageCraftingPolicies(current))));
        return options;
    }
}
