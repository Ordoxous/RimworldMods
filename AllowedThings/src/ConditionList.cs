using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace Ordo.AllowedThings;

/// <summary>
/// The sliders and toggles under the items. The sliders are vanilla's own methods, so a slider another mod adds to them
/// (Perishable Spoil Time Filter's follows the hit points one) is drawn too.
/// </summary>
public sealed class ConditionList
{
    private const float ChipHeight = 24f;
    private const float Gap = 4f;

    private const float ColumnGap = 16f;
    private const float MinSliderWidth = 230f;

    private delegate void SliderMethod(
        ref float y,
        float width,
        ThingFilter filter
    );

    private static readonly Color OnColor = new(0.19f, 0.29f, 0.18f);
    private static readonly Color MixedColor = new(0.32f, 0.28f, 0.15f);
    private static readonly Color OffColor = new(0.33f, 0.17f, 0.16f);
    private static readonly Color Outline = new(0.45f, 0.45f, 0.45f);

    private Vector2 scroll;
    private bool hitPoints;
    private bool quality;
    private bool mentalBreak;

    // As drawn last, since the sliders of other mods can't be measured first
    public float Height { get; private set; }

    public void Draw(
        Rect rect,
        FilterContext context,
        FilterModel model,
        CategoryNode node,
        bool all
    )
    {
        var scrolls = Height > rect.height + 0.5f;
        var view = new Rect(0f, 0f, rect.width - (scrolls ? 22f : 0f), Height);
        Widgets.BeginScrollView(rect, ref scroll, view, scrolls);
        try
        {
            var y = 0f;
            DrawSliders(ref y, view.width, context, all);
            DrawToggles(ref y, view.width, model, node, all);
            if (Event.current.type == EventType.layout)
                Height = y;
        }
        finally
        {
            Widgets.EndScrollView();
        }
    }

    private void DrawSliders(
        ref float y,
        float width,
        FilterContext context,
        bool all
    )
    {
        var filter = context.Filter;
        // While the mouse is down the sliders stay, or one dragged to its full range would go from under it
        if (!Input.GetMouseButton(0))
        {
            hitPoints = context.HitPoints &&
                        (all || filter.AllowedHitPointsPercents != FloatRange.ZeroToOne || Compat.SpoilTime.IsLimited(filter));
            quality = context.Quality && (all || filter.AllowedQualityLevels != QualityRange.All);
            mentalBreak = context.MentalBreak && (all || filter.AllowedMentalBreakChance != FloatRange.ZeroToOne);
        }

        var count = (hitPoints ? 1 : 0) + (quality ? 1 : 0) + (mentalBreak ? 1 : 0);
        if (count == 0)
            return;

        // Side by side where each has room, in a group of its own as the sliders start at its left edge
        var columns = Mathf.Clamp(Mathf.FloorToInt((width + ColumnGap) / (MinSliderWidth + ColumnGap)), 1, count);
        var column = new Rect(0f, y, (width - ColumnGap * (columns - 1)) / columns, 1000f);
        var used = 0;
        var tallest = 0f;
        if (hitPoints)
            Slider(Compat.SpoilTime.SliderThrows ? DrawHitPoints : ThingFilterUI.DrawHitPointsFilterConfig, ref y);
        if (quality)
            Slider(ThingFilterUI.DrawQualityFilterConfig, ref y);
        if (mentalBreak)
            Slider(ThingFilterUI.DrawMentalBreakFilterConfig, ref y);
        if (used > 0)
            y += tallest;
        return;

        void Slider(
            SliderMethod draw,
            ref float top
        )
        {
            var height = 0f;
            Widgets.BeginGroup(new Rect(used * (column.width + ColumnGap), top, column.width, column.height));
            try
            {
                draw(ref height, column.width, filter);
            }
            finally
            {
                Widgets.EndGroup();
            }

            tallest = Mathf.Max(tallest, height);
            if (++used < columns)
                return;
            top += tallest;
            used = 0;
            tallest = 0f;
        }
    }

    // As vanilla's, without other mods' patches
    private static void DrawHitPoints(
        ref float y,
        float width,
        ThingFilter filter
    )
    {
        var range = filter.AllowedHitPointsPercents;
        Widgets.FloatRange(new Rect(20f, y, width - 20f, 32f), 1, ref range, 0f, 1f, "HitPoints", ToStringStyle.PercentZero, 0f, GameFont.Small, null, 0.01f);
        filter.AllowedHitPointsPercents = range;
        y += 37f;
    }

    private static void DrawToggles(
        ref float y,
        float width,
        FilterModel model,
        CategoryNode node,
        bool all
    )
    {
        var left = model.ConditionsFor(node).ToList();
        var x = 0f;
        var labelBefore = "";
        foreach (var group in ConditionRules.Groups)
        {
            var members = group.members.Select(member => (Label: member.label.CapitalizeFirst(), Defs: member.Defs.Where(left.Contains).ToList()))
                .Where(member => member.Defs.Count > 0).ToList();
            left.RemoveAll(def => members.Any(member => member.Defs.Contains(def)));
            if (members.Count == 0 || !all && members.All(member => member.Defs.All(model.Filter.Allows)))
                continue;

            var label = group.LabelCap.ToString();
            var labelWidth = Mathf.Min(Text.CalcSize(label).x + 6f, width / 2f);
            // On the line of the group before when all of it fits there
            var groupWidth = labelWidth + members.Sum(member => ChipWidth(member.Label) + Gap);
            if (x > 0f && x + groupWidth > width)
                NextLine(ref x, ref y);
            // Once for groups of the same name beside each other
            if (x == 0f || label != labelBefore)
            {
                using (new TextBlock(TextAnchor.MiddleLeft, Color.gray))
                    Widgets.Label(new Rect(x, y, labelWidth, ChipHeight), label.Truncate(labelWidth));
                x += labelWidth;
            }

            labelBefore = label;
            foreach (var member in members)
                Chip(ref x, ref y, width, member.Defs, member.Label, model);
            x += ColumnGap - Gap;
        }

        if (x > 0f)
            NextLine(ref x, ref y);

        foreach (var def in left.Where(def => all || !model.Filter.Allows(def)))
            Chip(ref x, ref y, width, new List<SpecialThingFilterDef> { def }, def.LabelCap, model);
        if (x > 0f)
            NextLine(ref x, ref y);
    }

    private static void NextLine(
        ref float x,
        ref float y
    )
    {
        x = 0f;
        y += ChipHeight + Gap;
    }

    private static float ChipWidth(
        string label
    ) => Text.CalcSize(label).x + 28f;

    // Moves to the next line when it doesn't fit on this one. Of several that differ, a click turns all on.
    private static void Chip(
        ref float x,
        ref float y,
        float width,
        List<SpecialThingFilterDef> defs,
        string label,
        FilterModel model
    )
    {
        var chipWidth = Mathf.Min(ChipWidth(label), width);
        if (x > 0f && x + chipWidth > width)
            NextLine(ref x, ref y);

        var rect = new Rect(x, y, chipWidth, ChipHeight);
        x += chipWidth + Gap;

        var on = defs.All(model.Filter.Allows);
        var mixed = !on && defs.Any(model.Filter.Allows);
        Widgets.DrawBoxSolidWithOutline(rect, on ? OnColor : mixed ? MixedColor : OffColor, Outline);
        Widgets.DrawHighlightIfMouseover(rect);
        GUI.DrawTexture(new Rect(rect.x + 4f, rect.y + 4f, 16f, 16f), mixed ? Widgets.CheckboxPartialTex : Widgets.GetCheckboxTexture(on));
        using (new TextBlock(TextAnchor.MiddleLeft, Color.white))
            Widgets.Label(new Rect(rect.x + 23f, rect.y, rect.width - 23f, rect.height), label.Truncate(rect.width - 23f));
        if (Mouse.IsOver(rect))
            TooltipHandler.TipRegion(rect, Tip(defs, model));

        var now = on;
        Widgets.ToggleInvisibleDraggable(rect, ref now, doMouseoverSound: true, paintable: true);
        if (now == on)
            return;
        FilterEditor.Batch(model.Filter, () =>
        {
            foreach (var def in defs)
                model.Filter.SetAllow(def, now);
            return true;
        });
        model.MarkDirty();
    }

    private static string Tip(
        List<SpecialThingFilterDef> defs,
        FilterModel model
    )
    {
        if (defs.Count == 1)
            return defs[0].description ?? "";
        var states = defs.Select(def => $"{def.LabelCap}: {(model.Filter.Allows(def) ? "On" : "Off").Translate()}");
        return string.Join("\n", states) + "\n\n" + "Ordo_AllowedThings_MergedTip".Translate();
    }
}
