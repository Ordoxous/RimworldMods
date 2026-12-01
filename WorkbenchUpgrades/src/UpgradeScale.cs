using RimWorld;
using UnityEngine;
using Verse;

namespace Ordo.WorkbenchUpgrades;

/// <summary>How strongly a fitted upgrade works: quality × condition, or 0 while broken down or out of charges.</summary>
public static class UpgradeScale
{
    // By QualityCategory, Awful to Legendary
    private static readonly float[] BonusByQuality = { 0.5f, 0.75f, 1f, 1.25f, 1.5f, 1.75f, 2f };

    public static float QualityMultiplier(
        QualityCategory quality
    ) => BonusByQuality[(int)quality];

    // Full above half HP, then down in a straight line to half at no HP
    public static float ConditionMultiplier(
        Thing item
    )
    {
        if (!item.def.useHitPoints || item.MaxHitPoints <= 0)
        {
            return 1f;
        }

        var condition = (float)item.HitPoints / item.MaxHitPoints;
        return condition >= 0.5f ? 1f : 0.5f + Mathf.Max(condition, 0f);
    }

    public static float For(
        Thing item,
        WorkbenchUpgradeDef upgrade
    )
    {
        var comp = item.TryGetComp<CompUpgradeItem>();
        if (comp != null && (comp.broken || comp.OutOfCharges))
        {
            return 0f;
        }

        var scale = item.TryGetQuality(out var quality) ? QualityMultiplier(quality) : 1f;
        if (upgrade.durability.HasFlag(UpgradeDurability.Wear))
        {
            scale *= ConditionMultiplier(item);
        }

        return scale;
    }
}
