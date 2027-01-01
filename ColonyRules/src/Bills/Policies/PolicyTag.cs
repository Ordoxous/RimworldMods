using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace Ordo.BillPolicies;

// The policy's name on a bill's row in the Bills tab, in small text. Clicking it opens the same menu as the bill
// window's policy button. Vanilla rows put it on the top line after the bill's name; Nice Bill Tab's cards on the
// bottom line, between the count and the +/- buttons, where its cards have room.
public static class PolicyTag
{
    private static readonly Color TagColor = new(0.62f, 0.76f, 0.9f);
    private static readonly Color WarningColor = new(1f, 0.7f, 0.3f);
    private static readonly List<(PolicyField field, string reason)> mismatches = new();
    private const float MinWidth = 28f;

    public static void Patch(
        Harmony harmony
    )
    {
        harmony.TryPatch(AccessTools.Method(typeof(Bill), nameof(Bill.DoInterface)), "Bill.DoInterface",
            "bill rows don't show their crafting policy", postfix: new HarmonyMethod(typeof(PolicyTag), nameof(DoInterface_Postfix)));
        if (Ordo.ColonyRules.Parts.NiceBillTab)
            NiceBillTabTag.Patch(harmony);
    }

    // Vanilla row: the label is drawn at x + 28 in the small font; the suspend, copy and delete icons take the last
    // 76 pixels, and Better Workbench Management's store, paste and link icons go up to 170
    public static void DoInterface_Postfix(
        Bill __instance,
        Rect __result
    )
    {
        if (__instance is not Bill_Production bill)
            return;
        var policy = CraftingPolicies.Instance?.PolicyOf(bill);
        if (policy == null)
            return;
        Text.Font = GameFont.Small;
        var left = __result.x + 28f + Text.CalcSize(bill.LabelCap).x + 8f;
        var right = __result.xMax - (BillSettings.BwmActive ? 170f : 80f);
        Draw(new Rect(left, __result.y + 3f, right - left, 18f), bill, policy, TextAnchor.UpperLeft);
        Text.Font = GameFont.Small;
    }

    public static void Draw(
        Rect area,
        Bill_Production bill,
        CraftingPolicy policy,
        TextAnchor anchor
    )
    {
        if (area.width < MinWidth)
            return;
        CraftingPolicies.Instance.Mismatches(bill, mismatches);
        var label = mismatches.Count > 0 ? policy.label + " (!)" : policy.label;
        Text.Font = GameFont.Tiny;
        // LabelEllipses shortens a label with less than 13 to spare
        var width = Mathf.Min(Text.CalcSize(label).x + 14f, area.width);
        var rect = anchor == TextAnchor.UpperRight || anchor == TextAnchor.MiddleRight
            ? new Rect(area.xMax - width, area.y, width, area.height)
            : new Rect(area.x, area.y, width, area.height);
        if (Mouse.IsOver(rect))
            Widgets.DrawHighlight(rect);
        var color = GUI.color;
        GUI.color = mismatches.Count > 0 ? WarningColor : TagColor;
        using (new TextBlock(TextAnchor.MiddleCenter))
            Widgets.LabelEllipses(rect, label);
        GUI.color = color;
        var tip = "Ordo_BillThings_TagTip".Translate(policy.label, policy.bills.Count - 1).ToString();
        if (mismatches.Count > 0)
            tip += "\n\n" + Dialog_ManageCraftingPolicies.MismatchTip(mismatches);
        TooltipHandler.TipRegion(rect, tip);
        if (Widgets.ButtonInvisible(rect))
            Find.WindowStack.Add(new FloatMenu(PolicyButton.Options(bill, CraftingPolicies.Instance, policy)));
        Text.Font = GameFont.Small;
    }
}

// Nice Bill Tab's bill cards (TabBillsDrawer.DrawBillPreview). Its body has already shrunk recipePreviewRect by 6 and
// set its height when the postfix runs, so the bottom line is that rect's last 24 pixels, as the mod draws it.
public static class NiceBillTabTag
{
    private static FieldInfo extraWideQueue;

    // Set by BillCards for each card it draws: the space it leaves for the tag. Null when Nice Bill Tab drew the card
    public static Rect? tagArea;

    public static void Patch(
        Harmony harmony
    )
    {
        var drawer = AccessTools.TypeByName("NiceBillTab.TabBillsDrawer");
        extraWideQueue = AccessTools.Field(AccessTools.TypeByName("NiceBillTab.Settings"), "ExtraWideQueue");
        harmony.TryPatch(drawer == null ? null : AccessTools.Method(drawer, "DrawBillPreview"), "NiceBillTab.TabBillsDrawer.DrawBillPreview",
            "Nice Bill Tab's bill cards don't show their crafting policy", postfix: new HarmonyMethod(typeof(NiceBillTabTag), nameof(Postfix)));
    }

    // From DrawBillPreview: the icon is 50 wide inside 4 of padding, the text starts 8 after it; the bottom line is
    // 20 high, ending 4 above the card's bottom. On the right: the repeat mode button (its label padded to 14, plus 16),
    // 6 of margin, the Details button (70 + 4) when the queue is extra wide, and +/- (about 40).
    public static void Postfix(
        Rect recipePreviewRect,
        Bill bill,
        bool drawButtons
    )
    {
        var area = tagArea;
        tagArea = null;
        if (bill is not Bill_Production production)
            return;
        var policy = CraftingPolicies.Instance?.PolicyOf(production);
        if (policy == null)
            return;
        if (area is { } given)
        {
            PolicyTag.Draw(given, production, policy, TextAnchor.UpperRight);
            return;
        }

        Text.Font = GameFont.Small;
        var textX = recipePreviewRect.x + 4f + 50f + 8f;
        var y = recipePreviewRect.yMax - 24f;
        var left = textX + Text.CalcSize(production.RepeatInfoText).x + 8f;
        float right;
        if (production.suspended)
            right = recipePreviewRect.xMax - 14f - Text.CalcSize("Suspended".Translate()).x - 8f;
        else if (!drawButtons)
            right = recipePreviewRect.xMax - 8f;
        else
        {
            var details = extraWideQueue?.GetValue(null) is true ? 74f : 0f;
            var mode = Text.CalcSize(production.repeatMode.LabelCap.Resolve().PadRight(14)).x + 16f;
            right = recipePreviewRect.xMax - 6f - details - mode - 44f;
        }

        PolicyTag.Draw(new Rect(left, y, right - left, 20f), production, policy, TextAnchor.UpperRight);
    }
}
