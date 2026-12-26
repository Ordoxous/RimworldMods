using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace Ordo.AllowedThings;

/// <summary>An item in the icon view.</summary>
public static class ItemTile
{
    public const float Size = 46f;
    public const float Gap = 4f;

    private static readonly Color AllowedColor = new(0.17f, 0.26f, 0.17f);
    private static readonly Color ForbiddenColor = new(0.17f, 0.13f, 0.13f);
    private static readonly Color AllowedOutline = new(0.36f, 0.58f, 0.36f);
    private static readonly Color ForbiddenOutline = new(0.35f, 0.25f, 0.25f);

    public static void Draw(
        Rect rect,
        ThingDef def,
        FilterContext context,
        FilterModel model
    )
    {
        var allowed = model.Filter.Allows(def);
        Background(rect, allowed);
        Widgets.DefIcon(rect.ContractedBy(6f), def, drawPlaceholder: true, alpha: allowed ? 1f : 0.35f);
        var count = StockCounter.Count(def, context.Map);
        var here = context.NotAllowedHere.GetValueOrDefault(def);
        if (count > 0 || here > 0)
            CountLabel(rect, here > 0 ? here : count, here > 0 ? ItemList.NotAllowedColor : Color.white);
        Mark(rect, allowed);

        if (Mouse.IsOver(rect))
        {
            Widgets.DrawHighlight(rect);
            var tip = $"{def.LabelCap}\n{(here > 0 ? ItemList.HereTip(here, count) : "Ordo_AllowedThings_OnMap".Translate(count))}\n\n{def.DescriptionDetailed}\n\n" +
                      "Ordo_AllowedThings_IconTip".Translate();
            TooltipHandler.TipRegion(rect, tip);
            if (Event.current.type == EventType.mouseDown && Event.current.button == 1)
            {
                Find.WindowStack.Add(new Dialog_InfoCard(def));
                Event.current.Use();
            }
        }

        Toggle(rect, new[] { def }, allowed, model);
    }

    public static void DrawUndiscovered(
        Rect rect,
        List<ThingDef> defs,
        FilterModel model
    )
    {
        var allowed = model.Filter.Allows(defs[0]);
        Background(rect, allowed);
        using (new TextBlock(GameFont.Medium, TextAnchor.MiddleCenter, Color.gray))
            Widgets.Label(rect, "?");
        Mark(rect, allowed);
        Widgets.DrawHighlightIfMouseover(rect);
        TooltipHandler.TipRegion(rect, "UndiscoveredItemLabel".Translate() + "\n\n" + "UndiscoveredItemDesc".Translate());
        Toggle(rect, defs, allowed, model);
    }

    private static void Background(
        Rect rect,
        bool allowed
    ) => Widgets.DrawBoxSolidWithOutline(rect, allowed ? AllowedColor : ForbiddenColor, allowed ? AllowedOutline : ForbiddenOutline);

    private static void Mark(
        Rect rect,
        bool allowed
    ) => GUI.DrawTexture(new Rect(rect.xMax - 15f, rect.y + 1f, 14f, 14f), Widgets.GetCheckboxTexture(allowed));

    // Short enough for a tile: 950, 12k
    private static void CountLabel(
        Rect rect,
        int count,
        Color color
    )
    {
        var text = count < 1000 ? count.ToStringCached() : count < 10000 ? $"{count / 1000f:0.#}k" : $"{count / 1000}k";
        using (new TextBlock(GameFont.Tiny, TextAnchor.LowerRight, color))
        {
            var size = Text.CalcSize(text);
            var label = new Rect(rect.xMax - size.x - 3f, rect.yMax - size.y, size.x + 2f, size.y - 1f);
            Widgets.DrawBoxSolid(label, new Color(0f, 0f, 0f, 0.55f));
            Widgets.Label(label, text);
        }
    }

    private static void Toggle(
        Rect rect,
        IReadOnlyCollection<ThingDef> defs,
        bool allowed,
        FilterModel model
    )
    {
        var now = allowed;
        Widgets.ToggleInvisibleDraggable(rect, ref now, doMouseoverSound: true, paintable: true);
        if (now != allowed && FilterEditor.SetItems(model.Filter, defs, now))
            model.MarkDirty();
    }
}
