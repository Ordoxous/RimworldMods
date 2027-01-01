using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using RimWorld;
using UnityEngine;
using Verse;

namespace Ordo.PolicyThings;

// The row over the filter in the apparel policy window: the policy itself, its exceptions, and a button to add one. The filter
// below is that of the one picked.
public static class ExceptionTabs
{
    private const float RowHeight = 26f;
    private const float Gap = 4f;
    private const float Padding = 10f;
    private const float MaxWidth = 170f;
    private const int MaxListed = 25;

    // The exception each open window shows, or null for the policy itself
    private static readonly ConditionalWeakTable<Dialog_ManageApparelPolicies, StrongBox<ApparelException>> picked = new();

    // The one shown by the window being drawn
    private static ApparelException shown;

    public static void Pick(
        Dialog_ManageApparelPolicies window,
        ApparelException exception
    ) => picked.GetValue(window, _ => new StrongBox<ApparelException>()).Value = exception;

    // A deleted exception, or another policy's, gives way to the policy itself
    public static void Show(
        Dialog_ManageApparelPolicies window
    ) => shown = picked.TryGetValue(window, out var box) && ApparelExceptions.Of(window.SelectedPolicy).Contains(box.Value) ? box.Value : null;

    public static ThingFilter FilterShown(
        ApparelPolicy policy
    ) => shown?.filter ?? policy.filter;

    public static ThingFilterUI.UIState StateShown(
        Dialog_ManageApparelPolicies window
    ) => shown?.state ?? window.thingFilterState;

    public static void DoContentsRect_Prefix(
        Dialog_ManageApparelPolicies __instance,
        ref Rect rect
    )
    {
        var policy = __instance.SelectedPolicy;
        var exceptions = ApparelExceptions.Of(policy);
        Show(__instance);

        var at = new Vector2(rect.x, rect.y);
        using (new TextBlock(GameFont.Small, TextAnchor.MiddleCenter, false))
        {
            if (exceptions.Count > 0)
            {
                if (Tab(rect, ref at, "Ordo_PolicyThings_Main".Translate(), "Ordo_PolicyThings_MainTip".Translate(), shown == null))
                    Pick(__instance, null);
                foreach (var exception in exceptions)
                {
                    if (Tab(rect, ref at, Label(exception), Tip(exception), shown == exception))
                        Pick(__instance, exception);
                }
            }

            if (Tab(rect, ref at, "Ordo_PolicyThings_AddException".Translate(), "Ordo_PolicyThings_AddExceptionTip".Translate(), false))
            {
                var added = ApparelException.From(policy.filter);
                exceptions.Add(added);
                Pick(__instance, added);
            }
        }

        rect.yMin = at.y + RowHeight + Gap;
        if (shown == null)
            return;

        var line = new Rect(rect.x, rect.y, rect.width, RowHeight);
        var delete = new Rect(line.xMax - RowHeight, line.y, RowHeight, RowHeight);
        line.xMax = delete.x - Gap;
        using (new TextBlock(GameFont.Small, TextAnchor.MiddleLeft, ColoredText.SubtleGrayColor))
            Widgets.LabelEllipses(line, (shown.filter.AllowedDefCount == 0 ? "Ordo_PolicyThings_ExceptionEmpty" : "Ordo_PolicyThings_ExceptionHint").Translate());
        TooltipHandler.TipRegion(line, "Ordo_PolicyThings_AddExceptionTip".Translate());
        TooltipHandler.TipRegion(delete, "Ordo_PolicyThings_DeleteException".Translate());
        if (Widgets.ButtonImage(delete.ContractedBy(2f), TexUI.DismissTex))
            exceptions.Remove(shown);
        rect.yMin += RowHeight + Gap;
    }

    // Goes on to the next line when the row is full
    private static bool Tab(
        Rect within,
        ref Vector2 at,
        string label,
        string tip,
        bool selected
    )
    {
        var width = Mathf.Min(Text.CalcSize(label).x + Padding * 2f, MaxWidth);
        if (at.x > within.x && at.x + width > within.xMax)
            at = new Vector2(within.x, at.y + RowHeight + Gap);
        var tab = new Rect(at.x, at.y, width, RowHeight);
        at.x += width + Gap;
        Widgets.DrawOptionBackground(tab, selected);
        Widgets.Label(tab, label.Truncate(width - Padding));
        TooltipHandler.TipRegion(tab, tip);
        return Widgets.ButtonInvisible(tab);
    }

    // The first item by name, and how many more
    public static string Label(
        ApparelException exception
    )
    {
        var count = exception.filter.AllowedDefCount;
        if (count == 0)
            return "Ordo_PolicyThings_NewException".Translate();
        var first = exception.filter.AllowedThingDefs.MinBy(def => def.label).LabelCap.ToString();
        return count == 1 ? first : "Ordo_PolicyThings_ExceptionMore".Translate(first, count - 1);
    }

    private static string Tip(
        ApparelException exception
    )
    {
        var filter = exception.filter;
        var lines = new List<string>
        {
            "Ordo_PolicyThings_ExceptionQuality".Translate(filter.AllowedQualityLevels.min.GetLabel(), filter.AllowedQualityLevels.max.GetLabel()),
            "Ordo_PolicyThings_ExceptionHitPoints".Translate(filter.AllowedHitPointsPercents.min.ToStringPercent(), filter.AllowedHitPointsPercents.max.ToStringPercent()),
            ""
        };
        lines.AddRange(filter.AllowedThingDefs.Select(def => def.LabelCap.ToString()).OrderBy(label => label).Take(MaxListed));
        if (filter.AllowedDefCount > MaxListed)
            lines.Add("Ordo_PolicyThings_ExceptionMore".Translate("...", filter.AllowedDefCount - MaxListed));
        return string.Join("\n", lines);
    }
}
