using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace Ordo.WorkbenchUpgrades;

public enum UpgradeKind
{
    Tool,
    Attachment,
    Modification
}

[Flags]
public enum UpgradeDurability
{
    None = 0,
    Wear = 1,
    Breakdown = 2,
    Charges = 4
}

/// <summary>
/// One upgrade a workbench can take. Tools and attachments are items (<see cref="thing"/>), each with a
/// <see cref="CompUpgradeItem"/>; modifications are built onto the bench and have no item.
/// </summary>
public class WorkbenchUpgradeDef : Def
{
    public UpgradeKind kind;

    // The item for a tool or an attachment
    public ThingDef thing;

    // The exact benches it fits. Empty for a generic upgrade, which fits every bench whose tier is in tiers.
    public List<ThingDef> benches = new();

    public IntRange tiers = new(-1, -1);

    public UpgradeDurability durability = UpgradeDurability.None;

    // HP lost per 1,000 work done at the bench, at Normal quality
    public float wearPerWork;

    // Charges at Normal quality
    public int baseCharges;

    // Two upgrades with the same group can't be fitted to one bench together
    public string exclusionGroup;

    // What a modification costs to build; tools and attachments cost what their item's recipe does
    public List<ThingDefCountClass> costList = new();

    public float workToInstall;

    public List<UpgradeEffect> effects = new();

    public bool IsItem => kind != UpgradeKind.Modification;

    public bool IsGeneric => benches.NullOrEmpty();

    public bool Fits(
        ThingDef bench,
        int tier
    ) => IsGeneric ? tiers.min >= 0 && tier >= tiers.min && tier <= tiers.max : benches.Contains(bench);

    public override void ResolveReferences()
    {
        base.ResolveReferences();
        // The item's comp finds its upgrade through this, so there's no lookup table to rebuild after a def reload
        if (thing?.GetCompProperties<CompProperties_UpgradeItem>() is { } props)
        {
            props.upgrade = this;
        }
    }

    public override IEnumerable<string> ConfigErrors()
    {
        foreach (var error in base.ConfigErrors())
        {
            yield return error;
        }

        if (IsItem && thing == null)
        {
            yield return $"a {kind} needs a thing";
        }

        if (IsItem && thing != null && thing.GetCompProperties<CompProperties_UpgradeItem>() == null)
        {
            yield return $"its thing {thing.defName} has no CompProperties_UpgradeItem";
        }

        if (!IsItem && thing != null)
        {
            yield return "a modification has no thing";
        }

        if (!IsItem && durability != UpgradeDurability.None)
        {
            yield return "a modification has no durability";
        }

        if (IsGeneric && tiers.min < 0)
        {
            yield return "needs benches, or tiers for a generic upgrade";
        }

        if (!IsGeneric && tiers.min >= 0)
        {
            yield return "has both benches and tiers; tiers is only for generic upgrades";
        }

        if (durability.HasFlag(UpgradeDurability.Wear) && wearPerWork <= 0f)
        {
            yield return "wears but has no wearPerWork";
        }

        if (durability.HasFlag(UpgradeDurability.Charges) && baseCharges <= 0)
        {
            yield return "uses charges but has no baseCharges";
        }

        foreach (var bench in benches.Where(bench => bench.GetCompProperties<CompProperties_UpgradeSlots>() == null))
        {
            yield return $"fits {bench.defName}, which has no upgrade slots";
        }

        if (costList.Any(entry => entry?.thingDef == null || entry.count <= 0))
        {
            yield return "costList has an entry with no thing or count; write it as <Steel>50</Steel>";
        }

        if (kind == UpgradeKind.Modification && costList.NullOrEmpty())
        {
            yield return "a modification needs a costList";
        }

        foreach (var error in effects.SelectMany(effect => effect.ConfigErrors()))
        {
            yield return error;
        }
    }
}
