using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace Ordo.WorkbenchUpgrades;

/// <summary>
/// Wear and charges. Wear tools lose HP for the work done at their bench; consumables use a charge per bill. A tool worn
/// to nothing or a consumable used up is destroyed and leaves its slot empty but still wanted, so haulers fit another.
/// </summary>
public static class UpgradeWear
{
    // By QualityCategory, Awful to Legendary
    private static readonly float[] WearByQuality = { 1.5f, 1.25f, 1f, 0.9f, 0.8f, 0.65f, 0.5f };

    // Research uses a charge per this much research work, as a bench's bills use one per bill
    public const float ResearchWorkPerCharge = 2500f;

    public static float WearMultiplier(
        QualityCategory quality
    ) => WearByQuality[(int)quality];

    /// <summary>
    /// Wears the bench's tools for work done there, and uses a charge from each consumable per bill (or per
    /// <see cref="ResearchWorkPerCharge"/> of research). bills is how many bills this work completed.
    /// </summary>
    public static void Notify_WorkDone(
        CompUpgradeSlots comp,
        float work,
        int bills
    )
    {
        if (work <= 0f && bills <= 0)
        {
            return;
        }

        var toolWear = comp.ToolWearFactor;
        var changed = false;
        foreach (var slot in comp.Slots)
        {
            if (slot.item is not { } item || item.TryGetComp<CompUpgradeItem>() is not { } itemComp || itemComp.Upgrade is not { } upgrade)
            {
                continue;
            }

            if (upgrade.durability.HasFlag(UpgradeDurability.Wear) && item.def.useHitPoints)
            {
                var quality = item.TryGetQuality(out var q) ? q : QualityCategory.Normal;
                var factor = upgrade.kind == UpgradeKind.Tool ? toolWear : 1f;
                itemComp.wearDebt += upgrade.wearPerWork * work / 1000f * WearMultiplier(quality) * factor;
                var whole = Mathf.FloorToInt(itemComp.wearDebt);
                if (whole > 0)
                {
                    itemComp.wearDebt -= whole;
                    item.HitPoints -= whole;
                    changed = true;
                    if (item.HitPoints <= 0)
                    {
                        UsedUp(comp, slot, "Ordo_WorkbenchUpgrades_WornOut");
                        continue;
                    }
                }
            }

            if (upgrade.durability.HasFlag(UpgradeDurability.Charges) && bills > 0)
            {
                itemComp.UseCharges(bills);
                changed = true;
                if (itemComp.Charges <= 0)
                {
                    UsedUp(comp, slot, "Ordo_WorkbenchUpgrades_UsedUp");
                }
            }
        }

        if (changed)
        {
            comp.Notify_Changed();
        }
    }

    private static void UsedUp(
        CompUpgradeSlots comp,
        UpgradeSlot slot,
        string messageKey
    )
    {
        var item = slot.item;
        slot.item = null;
        comp.Container.things.Remove(item);
        if (comp.parent.Spawned && comp.parent.Faction == Faction.OfPlayer)
        {
            Messages.Message(messageKey.Translate(item.LabelNoCount, comp.parent.LabelShort), comp.parent, MessageTypeDefOf.NeutralEvent);
        }

        item.Destroy();
    }
}
