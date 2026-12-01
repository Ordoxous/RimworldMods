using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace Ordo.WorkbenchUpgrades;

/// <summary>
/// The bench's Upgrades tab: its total bonuses, then a row per slot with what's fitted, its condition and bonus, and what
/// the player wants there (an upgrade, the best available tool, or nothing) with the minimum quality and condition.
/// </summary>
public class ITab_Upgrades : ITab
{
    private const float RowHeight = 64f;

    private const float HeaderHeight = 28f;

    private const float ControlsWidth = 170f;

    private static readonly float[] ConditionSteps = { 0f, 0.25f, 0.5f, 0.75f };

    private Vector2 scroll;

    public ITab_Upgrades()
    {
        size = new Vector2(480f, 500f);
        labelKey = "Ordo_WorkbenchUpgrades_Tab";
    }

    private CompUpgradeSlots Comp => SelThing?.TryGetComp<CompUpgradeSlots>();

    public override bool IsVisible => Comp is { } comp && comp.Slots.Count > 0;

    // Public because the build publicizes Assembly-CSharp, where FillTab is protected
    public override void FillTab()
    {
        var comp = Comp;
        if (comp == null)
        {
            return;
        }

        var rect = new Rect(0f, 0f, size.x, size.y).ContractedBy(10f);
        Text.Font = GameFont.Medium;
        Widgets.Label(new Rect(rect.x, rect.y, rect.width, 32f), "Ordo_WorkbenchUpgrades_TabTitle".Translate(comp.parent.LabelCap));
        var y = rect.y + 34f;

        Text.Font = GameFont.Small;
        var summary = comp.SummaryLines();
        if (summary.Count == 0)
        {
            GUI.color = Color.gray;
            summary.Add("Ordo_WorkbenchUpgrades_NoBonuses".Translate());
        }

        foreach (var line in summary)
        {
            Widgets.Label(new Rect(rect.x, y, rect.width, 22f), line);
            y += 22f;
        }

        GUI.color = Color.white;
        y += 6f;
        Widgets.DrawLineHorizontal(rect.x, y, rect.width);
        y += 6f;

        var outRect = new Rect(rect.x, y, rect.width, rect.yMax - y);
        var kinds = CompUpgradeSlots.Kinds.Where(kind => comp.SlotsFor(kind) > 0).ToList();
        var viewHeight = kinds.Sum(kind => HeaderHeight + comp.SlotsFor(kind) * RowHeight);
        var viewRect = new Rect(0f, 0f, outRect.width - 16f, viewHeight);
        Widgets.BeginScrollView(outRect, ref scroll, viewRect);
        var rowY = 0f;
        foreach (var kind in kinds)
        {
            Text.Font = GameFont.Small;
            Widgets.Label(new Rect(0f, rowY + 4f, viewRect.width, 24f),
                "Ordo_WorkbenchUpgrades_SlotHeader".Translate(("Ordo_WorkbenchUpgrades_Kinds_" + kind).Translate(), comp.UsedSlots(kind), comp.SlotsFor(kind)));
            rowY += HeaderHeight;
            var index = 0;
            foreach (var slot in comp.SlotsOf(kind).ToList())
            {
                var row = new Rect(0f, rowY, viewRect.width, RowHeight - 4f);
                if (index++ % 2 == 1)
                {
                    Widgets.DrawLightHighlight(row);
                }

                DrawSlot(row, comp, slot);
                rowY += RowHeight;
            }
        }

        Widgets.EndScrollView();
        Text.Font = GameFont.Small;
        Text.Anchor = TextAnchor.UpperLeft;
        GUI.color = Color.white;
    }

    private static void DrawSlot(
        Rect row,
        CompUpgradeSlots comp,
        UpgradeSlot slot
    )
    {
        var icon = new Rect(row.x + 4f, row.y + (row.height - 40f) / 2f, 40f, 40f);
        if (slot.item != null)
        {
            Widgets.ThingIcon(icon, slot.item);
        }
        else
        {
            GUI.color = new Color(1f, 1f, 1f, 0.3f);
            Widgets.DrawBox(icon);
            GUI.color = Color.white;
        }

        var text = new Rect(icon.xMax + 8f, row.y + 2f, row.width - icon.width - 20f - ControlsWidth, row.height - 4f);
        Text.Font = GameFont.Small;
        var name = slot.item?.LabelCap ?? slot.built?.LabelCap.Resolve();
        if (name == null)
        {
            GUI.color = Color.gray;
            name = "Ordo_WorkbenchUpgrades_Empty".Translate();
        }

        Widgets.Label(new Rect(text.x, text.y, text.width, 22f), name.Truncate(text.width));
        GUI.color = Color.white;

        Text.Font = GameFont.Tiny;
        var status = StatusLine(comp, slot);
        if (!status.NullOrEmpty())
        {
            Widgets.Label(new Rect(text.x, text.y + 22f, text.width, 18f), status.Truncate(text.width));
        }

        if (!slot.Satisfied)
        {
            GUI.color = ColorLibrary.Yellow;
            Widgets.Label(new Rect(text.x, text.y + 40f, text.width, 18f), WaitingLine(slot).Truncate(text.width));
            GUI.color = Color.white;
        }

        Text.Font = GameFont.Small;
        if (slot.Fitted is { } fitted && Mouse.IsOver(text))
        {
            TooltipHandler.TipRegion(text, fitted.description);
        }

        DrawControls(new Rect(row.xMax - ControlsWidth, row.y + 4f, ControlsWidth - 4f, row.height - 8f), comp, slot);
    }

    // Condition, charges, broken down, and what the fitted upgrade gives at its current scale
    private static string StatusLine(
        CompUpgradeSlots comp,
        UpgradeSlot slot
    )
    {
        var parts = new List<string>();
        if (slot.item is { } item && slot.Fitted is { } upgrade)
        {
            var itemComp = item.TryGetComp<CompUpgradeItem>();
            if (itemComp?.broken == true)
            {
                parts.Add("BrokenDown".Translate().CapitalizeFirst());
            }

            if (upgrade.durability.HasFlag(UpgradeDurability.Wear) && item.def.useHitPoints)
            {
                parts.Add("Ordo_WorkbenchUpgrades_Condition".Translate(((float)item.HitPoints / item.MaxHitPoints).ToStringPercent()));
            }

            if (upgrade.durability.HasFlag(UpgradeDurability.Charges) && itemComp != null)
            {
                parts.Add("Ordo_WorkbenchUpgrades_Charges".Translate(itemComp.Charges, itemComp.MaxCharges));
            }

            var scale = UpgradeScale.For(item, upgrade);
            parts.AddRange(upgrade.effects.Select(effect => effect.Describe(scale)));
        }
        else if (slot.built != null)
        {
            parts.AddRange(slot.built.effects.Select(effect => effect.Describe(1f)));
        }
        else if (slot.wanted is { kind: UpgradeKind.Modification } wanted && slot.deliveredFor == wanted)
        {
            var progress = wanted.costList.Select(entry =>
                $"{(slot.delivered.TryGetValue(entry.thingDef, out var have) ? have : 0)}/{entry.count} {entry.thingDef.label}");
            parts.Add("Ordo_WorkbenchUpgrades_Materials".Translate(string.Join(", ", progress)));
        }

        return string.Join(", ", parts);
    }

    private static string WaitingLine(
        UpgradeSlot slot
    )
    {
        if (slot.WantsEmpty)
        {
            return "Ordo_WorkbenchUpgrades_WaitingRemove".Translate();
        }

        // A fitted item the player still wants, but that's fallen below the slot's minimums
        if (slot.item != null && (slot.wantBest || slot.Fitted == slot.wanted))
        {
            return slot.item.TryGetQuality(out var quality) && quality < slot.minQuality
                ? "Ordo_WorkbenchUpgrades_WaitingBetterQuality".Translate()
                : "Ordo_WorkbenchUpgrades_WaitingBetterCondition".Translate();
        }

        var what = slot.wantBest ? "Ordo_WorkbenchUpgrades_BestTool".Translate().Resolve() : slot.wanted.label;
        return slot.kind == UpgradeKind.Modification
            ? "Ordo_WorkbenchUpgrades_WaitingBuild".Translate(what)
            : "Ordo_WorkbenchUpgrades_WaitingFit".Translate(what);
    }

    private static string WantedLabel(
        UpgradeSlot slot
    ) => slot.wantBest ? "Ordo_WorkbenchUpgrades_BestTool".Translate().Resolve()
        : slot.wanted != null ? slot.wanted.LabelCap.Resolve()
        : "Ordo_WorkbenchUpgrades_KeepEmpty".Translate().Resolve();

    private static void DrawControls(
        Rect rect,
        CompUpgradeSlots comp,
        UpgradeSlot slot
    )
    {
        var wantedRect = new Rect(rect.x, rect.y, rect.width, 24f);
        if (Widgets.ButtonText(wantedRect, WantedLabel(slot).Truncate(wantedRect.width - 8f)))
        {
            Find.WindowStack.Add(new FloatMenu(WantedOptions(comp, slot)));
        }

        TooltipHandler.TipRegion(wantedRect, "Ordo_WorkbenchUpgrades_WantedTip".Translate());
        if (slot.kind == UpgradeKind.Modification)
        {
            return;
        }

        var half = (rect.width - 4f) / 2f;
        var qualityRect = new Rect(rect.x, rect.y + 28f, slot.kind == UpgradeKind.Tool ? half : rect.width, 24f);
        if (Widgets.ButtonText(qualityRect, "Ordo_WorkbenchUpgrades_MinQuality".Translate(slot.minQuality.GetLabel())))
        {
            Find.WindowStack.Add(new FloatMenu(QualityUtility.AllQualityCategories
                .Select(quality => new FloatMenuOption(quality.GetLabel().CapitalizeFirst(), () => slot.minQuality = quality))
                .ToList()));
        }

        TooltipHandler.TipRegion(qualityRect, "Ordo_WorkbenchUpgrades_MinQualityTip".Translate());
        if (slot.kind != UpgradeKind.Tool)
        {
            return;
        }

        var conditionRect = new Rect(qualityRect.xMax + 4f, qualityRect.y, half, 24f);
        if (Widgets.ButtonText(conditionRect, "Ordo_WorkbenchUpgrades_MinCondition".Translate(slot.minCondition.ToStringPercent())))
        {
            Find.WindowStack.Add(new FloatMenu(ConditionSteps
                .Select(step => new FloatMenuOption(step.ToStringPercent(), () => slot.minCondition = step))
                .ToList()));
        }

        TooltipHandler.TipRegion(conditionRect, "Ordo_WorkbenchUpgrades_MinConditionTip".Translate());
    }

    private static List<FloatMenuOption> WantedOptions(
        CompUpgradeSlots comp,
        UpgradeSlot slot
    )
    {
        var options = new List<FloatMenuOption>
        {
            new("Ordo_WorkbenchUpgrades_KeepEmpty".Translate(), () => SetWanted(comp, slot, null, false))
        };
        if (slot.kind == UpgradeKind.Tool)
        {
            options.Add(new FloatMenuOption("Ordo_WorkbenchUpgrades_BestTool".Translate(), () => SetWanted(comp, slot, null, true)));
        }

        foreach (var upgrade in comp.Candidates(slot.kind))
        {
            options.Add(comp.CanWant(slot, upgrade, out var reason)
                ? new FloatMenuOption(upgrade.LabelCap, () => SetWanted(comp, slot, upgrade, false), upgrade.thing)
                : new FloatMenuOption($"{upgrade.LabelCap} ({reason})", null, upgrade.thing));
        }

        return options;
    }

    private static void SetWanted(
        CompUpgradeSlots comp,
        UpgradeSlot slot,
        WorkbenchUpgradeDef upgrade,
        bool best
    )
    {
        slot.wanted = upgrade;
        slot.wantBest = best;
        comp.Notify_Changed();
    }
}
