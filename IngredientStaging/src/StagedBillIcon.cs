using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace Ordo.IngredientStaging;

/// <summary>
/// A hauling icon on flagged bills in the bills tab: full colour on the bill the bench stages for now, faded on a flagged
/// bill waiting its turn, with what's staged in the tooltip. Drawn on vanilla's bill rows, and on Nice Bill Tab's
/// (andromeda.nicebilltab), which draws its own rows when its toggle is on.
/// </summary>
[StaticConstructorOnStartup]
public static class StagedBillIcon
{
    public const string NiceBillTabId = "andromeda.nicebilltab";

    private static readonly Texture2D Icon = ContentFinder<Texture2D>.Get("UI/Designators/Haul");

    private static readonly Color Waiting = new(1f, 1f, 1f, 0.5f);

    // Vanilla's top row, right to left: delete, copy and suspend, 24 wide with 4 between delete and copy
    private const float VanillaButtonsWidth = 24f + 28f + 24f;

    private const float VanillaIconSize = 24f;

    private const float BadgeSize = 20f;

    // Nice Bill Tab's recipe icon square, by name, for placing the badge on its corner
    private static FieldInfo niceBillTabIconSize;

    public static void Patch(
        Harmony harmony
    )
    {
        harmony.TryPatch(
            AccessTools.Method(typeof(Bill), nameof(Bill.DoInterface)),
            "Bill.DoInterface",
            "the bills tab doesn't mark pre-staged bills",
            postfix: new HarmonyMethod(typeof(StagedBillIcon), nameof(DoInterface_Postfix))
        );

        if (!ModsConfig.IsActive(NiceBillTabId))
        {
            return;
        }

        niceBillTabIconSize = AccessTools.Field("NiceBillTab.TabBillsDrawer:PreviewIconSize");
        harmony.TryPatch(
            AccessTools.Method("NiceBillTab.TabBillsDrawer:DrawBillPreview"),
            "Nice Bill Tab's TabBillsDrawer.DrawBillPreview",
            "Nice Bill Tab's bill rows don't mark pre-staged bills",
            postfix: new HarmonyMethod(typeof(StagedBillIcon), nameof(DrawBillPreview_Postfix))
        );
    }

    // Left of the suspend button on the row's top line
    private static void DoInterface_Postfix(
        Bill __instance,
        Rect __result
    )
    {
        Draw(new Rect(__result.xMax - VanillaButtonsWidth - VanillaIconSize, __result.y, VanillaIconSize, VanillaIconSize), __instance);
    }

    // On the bottom right corner of the row's recipe icon. Nice Bill Tab contracts the row by 6 and sets its height before
    // drawing, into the same parameter, so the postfix sees the rect it drew in; the icon square is 4 in from it, centred
    // on its height, as it draws it.
    private static void DrawBillPreview_Postfix(
        Rect recipePreviewRect,
        Bill bill
    )
    {
        // The flag first: the size is read by reflection, and most rows aren't flagged
        if (!BillStaging.IsFlagged(bill) || niceBillTabIconSize?.GetValue(null) is not float size)
        {
            return;
        }

        var square = new Rect(recipePreviewRect.x + 4f, recipePreviewRect.center.y - size / 2f, size, size);
        Draw(new Rect(square.xMax - BadgeSize, square.yMax - BadgeSize, BadgeSize, BadgeSize), bill);
    }

    private static void Draw(
        Rect rect,
        Bill bill
    )
    {
        if (!BillStaging.IsFlagged(bill) || bill.billStack?.billGiver is not Thing bench)
        {
            return;
        }

        var comp = CompIngredientStaging.For(bench);
        if (comp == null)
        {
            return;
        }

        var current = comp.StagedFor == bill;
        var color = GUI.color;
        GUI.color = current ? Color.white : Waiting;
        GUI.DrawTexture(rect.ContractedBy(rect.width > BadgeSize ? 2f : 0f), Icon);
        GUI.color = color;

        if (Mouse.IsOver(rect))
        {
            TooltipHandler.TipRegion(rect, current
                ? "Ordo_IngredientStaging_BillStagingNow".Translate(comp.CompInspectStringExtra() ?? "")
                : comp.StagedFor != null
                    ? "Ordo_IngredientStaging_BillWaiting".Translate(comp.StagedFor.LabelCap)
                    : "Ordo_IngredientStaging_BillNotStaging".Translate());
        }
    }
}
