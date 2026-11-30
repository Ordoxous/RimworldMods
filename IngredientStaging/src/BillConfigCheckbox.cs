using RimWorld;
using UnityEngine;
using Verse;

namespace Ordo.IngredientStaging;

/// <summary>
/// The "Pre-stage ingredients" checkbox in a bill's details. The dialog has no free row in its columns, and Better Workbench
/// Management uses the icon row under the title and the foot of the left column, so it goes at the right of the title row,
/// clear of the bill's name and of Better Workbench Management's previous and next bill arrows at the far right.
/// </summary>
public static class BillConfigCheckbox
{
    private const float Width = 230f;
    private const float Height = 28f;

    // Room left at the right for Better Workbench Management's arrows and the window's close button
    private const float RightMargin = 56f;

    public static void Draw(
        Bill_Production bill,
        Rect inRect
    )
    {
        if (bill == null)
        {
            return;
        }

        var rect = new Rect(inRect.xMax - RightMargin - Width, 3f, Width, Height);
        var font = Text.Font;
        Text.Font = GameFont.Small;
        var was = BillStaging.IsFlagged(bill);
        var flagged = was;
        var can = BillStaging.CanStage(bill, out var reason);
        // Vanilla fades only the box of a disabled checkbox, not its label
        var color = GUI.color;
        if (!can)
        {
            GUI.color = Color.gray;
        }

        Widgets.CheckboxLabeled(rect, "Ordo_IngredientStaging_PreStage".Translate(), ref flagged, disabled: !can);
        GUI.color = color;
        if (flagged != was)
        {
            BillStaging.SetFlagged(bill, flagged);
        }

        var tip = "Ordo_IngredientStaging_PreStageDesc".Translate();
        TooltipHandler.TipRegion(rect, can ? tip : tip + "\n\n" + reason.Colorize(ColorLibrary.RedReadable));

        Text.Font = font;
    }
}
