using RimWorld;
using UnityEngine;
using Verse;

namespace Ordo.WorkbenchUpgrades;

public class CompProperties_UpgradeItem : CompProperties
{
    // Set by the WorkbenchUpgradeDef whose thing this is, so it isn't written in XML
    public WorkbenchUpgradeDef upgrade;

    public CompProperties_UpgradeItem()
    {
        compClass = typeof(CompUpgradeItem);
    }
}

/// <summary>On every tool and attachment item: which upgrade it is, its charges left and whether it's broken down.</summary>
public class CompUpgradeItem : ThingComp
{
    // -1 until a charge is used, so an item made before its quality is set still starts full
    private int charges = -1;

    public bool broken;

    // Wear not yet taken as whole HP
    public float wearDebt;

    public WorkbenchUpgradeDef Upgrade => ((CompProperties_UpgradeItem)props).upgrade;

    public int MaxCharges
    {
        get
        {
            var quality = parent.TryGetQuality(out var q) ? q : QualityCategory.Normal;
            return Mathf.Max(1, Mathf.RoundToInt(Upgrade.baseCharges * UpgradeScale.QualityMultiplier(quality)));
        }
    }

    public int Charges => charges < 0 ? MaxCharges : charges;

    public bool OutOfCharges => Upgrade.durability.HasFlag(UpgradeDurability.Charges) && Charges <= 0;

    public void UseCharges(
        int count
    )
    {
        charges = Mathf.Max(0, Charges - count);
    }

    public override string CompInspectStringExtra()
    {
        var upgrade = Upgrade;
        if (upgrade == null)
        {
            return null;
        }

        var text = upgrade.durability.HasFlag(UpgradeDurability.Charges)
            ? "Ordo_WorkbenchUpgrades_Charges".Translate(Charges, MaxCharges).Resolve()
            : null;
        if (broken)
        {
            text = text == null ? "BrokenDown".Translate().CapitalizeFirst().Resolve() : text + "\n" + "BrokenDown".Translate().CapitalizeFirst();
        }

        return text;
    }

    public override void PostExposeData()
    {
        base.PostExposeData();
        Scribe_Values.Look(ref charges, "charges", -1);
        Scribe_Values.Look(ref broken, "broken");
        Scribe_Values.Look(ref wearDebt, "wearDebt");
    }
}
