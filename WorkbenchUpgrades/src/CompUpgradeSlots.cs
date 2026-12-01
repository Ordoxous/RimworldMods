using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace Ordo.WorkbenchUpgrades;

public class CompProperties_UpgradeSlots : CompProperties
{
    // 0 spot, 1 manual, 2 powered, 3 spacer
    public int tier;

    // Overrides of the tier's slot counts; -1 keeps the tier's
    public int toolSlots = -1;

    public int attachmentSlots = -1;

    public int modificationSlots = -1;

    // By tier, T0 to T3
    private static readonly int[] ToolsByTier = { 1, 2, 3, 3 };

    private static readonly int[] AttachmentsByTier = { 0, 1, 2, 3 };

    private static readonly int[] ModificationsByTier = { 0, 1, 2, 2 };

    public CompProperties_UpgradeSlots()
    {
        compClass = typeof(CompUpgradeSlots);
    }

    public int SlotsFor(
        UpgradeKind kind
    )
    {
        var byTier = Mathf.Clamp(tier, 0, 3);
        return kind switch
        {
            UpgradeKind.Tool => toolSlots >= 0 ? toolSlots : ToolsByTier[byTier],
            UpgradeKind.Attachment => attachmentSlots >= 0 ? attachmentSlots : AttachmentsByTier[byTier],
            _ => modificationSlots >= 0 ? modificationSlots : ModificationsByTier[byTier]
        };
    }

    public override IEnumerable<string> ConfigErrors(
        ThingDef parentDef
    )
    {
        foreach (var error in base.ConfigErrors(parentDef))
        {
            yield return error;
        }

        if (tier is < 0 or > 3)
        {
            yield return $"tier {tier} isn't 0 to 3";
        }
    }
}

/// <summary>
/// A bench's upgrade slots: the fitted tools and attachments (in an <see cref="UpgradeContainer"/>), the built
/// modifications, and the cached effects of all of them.
/// </summary>
public class CompUpgradeSlots : ThingComp
{
    private UpgradeContainer container;

    private List<WorkbenchUpgradeDef> modifications = new();

    // Each fitted upgrade's effects with its current scale; null when something changed since it was worked out
    private List<(WorkbenchUpgradeDef upgrade, UpgradeEffect effect, float scale)> active;

    public CompProperties_UpgradeSlots Props => (CompProperties_UpgradeSlots)props;

    public int Tier => Props.tier;

    public UpgradeContainer Container => container ??= new UpgradeContainer(parent);

    public IReadOnlyList<Thing> FittedItems => Container.things.InnerListForReading;

    public IReadOnlyList<WorkbenchUpgradeDef> Modifications => modifications;

    public IEnumerable<WorkbenchUpgradeDef> AllFitted =>
        FittedItems.Select(item => item.TryGetComp<CompUpgradeItem>()?.Upgrade).Where(upgrade => upgrade != null).Concat(modifications);

    public int SlotsFor(
        UpgradeKind kind
    ) => Props.SlotsFor(kind);

    public int UsedSlots(
        UpgradeKind kind
    ) => AllFitted.Count(upgrade => upgrade.kind == kind);

    public bool Fits(
        WorkbenchUpgradeDef upgrade
    ) => upgrade.Fits(parent.def, Tier);

    /// <summary>Whether upgrade can be fitted now; if not, reason says why, for the player.</summary>
    public bool CanFit(
        WorkbenchUpgradeDef upgrade,
        out string reason
    )
    {
        reason = null;
        if (!Fits(upgrade))
        {
            reason = "Ordo_WorkbenchUpgrades_DoesntFit".Translate(upgrade.label, parent.LabelShort);
            return false;
        }

        if (UsedSlots(upgrade.kind) >= SlotsFor(upgrade.kind))
        {
            reason = "Ordo_WorkbenchUpgrades_NoFreeSlot".Translate(KindLabel(upgrade.kind));
            return false;
        }

        if (AllFitted.Contains(upgrade))
        {
            reason = "Ordo_WorkbenchUpgrades_AlreadyFitted".Translate(upgrade.label);
            return false;
        }

        if (upgrade.exclusionGroup != null && AllFitted.FirstOrDefault(other => other.exclusionGroup == upgrade.exclusionGroup) is { } clash)
        {
            reason = "Ordo_WorkbenchUpgrades_Excludes".Translate(clash.label);
            return false;
        }

        return true;
    }

    public static string KindLabel(
        UpgradeKind kind
    ) => ("Ordo_WorkbenchUpgrades_Kind_" + kind).Translate();

    /// <summary>Puts a tool or attachment item into its slot, taking it off the map or out of whatever holds it.</summary>
    public bool TryFit(
        Thing item
    )
    {
        var upgrade = item.TryGetComp<CompUpgradeItem>()?.Upgrade;
        if (upgrade == null || !CanFit(upgrade, out _))
        {
            return false;
        }

        if (item.Spawned)
        {
            item.DeSpawn();
        }

        item.holdingOwner?.Remove(item);
        if (!Container.things.TryAdd(item, canMergeWithExistingStacks: false))
        {
            return false;
        }

        Notify_Changed();
        return true;
    }

    /// <summary>Takes a fitted item out and drops it beside the bench.</summary>
    public bool TryRemove(
        Thing item
    )
    {
        if (!parent.Spawned || !Container.things.Contains(item))
        {
            return false;
        }

        var dropped = Container.things.TryDrop(item, parent.InteractionCell, parent.Map, ThingPlaceMode.Near, out _);
        Notify_Changed();
        return dropped;
    }

    public bool TryAddModification(
        WorkbenchUpgradeDef upgrade
    )
    {
        if (upgrade.IsItem || !CanFit(upgrade, out _))
        {
            return false;
        }

        modifications.Add(upgrade);
        Notify_Changed();
        return true;
    }

    public bool RemoveModification(
        WorkbenchUpgradeDef upgrade
    )
    {
        var removed = modifications.Remove(upgrade);
        Notify_Changed();
        return removed;
    }

    // Anything that changes a fitted upgrade's scale calls this: fitting, removing, wear, charges, breaking, repairing
    public void Notify_Changed()
    {
        active = null;
    }

    public List<(WorkbenchUpgradeDef upgrade, UpgradeEffect effect, float scale)> ActiveEffects
    {
        get
        {
            if (active != null)
            {
                return active;
            }

            active = new List<(WorkbenchUpgradeDef, UpgradeEffect, float)>();
            foreach (var item in FittedItems)
            {
                var upgrade = item.TryGetComp<CompUpgradeItem>()?.Upgrade;
                if (upgrade == null)
                {
                    continue;
                }

                var scale = UpgradeScale.For(item, upgrade);
                active.AddRange(upgrade.effects.Select(effect => (upgrade, effect, scale)));
            }

            foreach (var upgrade in modifications)
            {
                active.AddRange(upgrade.effects.Select(effect => (upgrade, effect, 1f)));
            }

            return active;
        }
    }

    public float OffsetFor(
        StatDef stat
    )
    {
        var total = 0f;
        foreach (var (_, effect, scale) in ActiveEffects)
        {
            total += effect.OffsetFor(stat) * scale;
        }

        return total;
    }

    public override string CompInspectStringExtra()
    {
        var fitted = FittedItems.Select(item => item.LabelNoCount).Concat(modifications.Select(upgrade => upgrade.label)).ToList();
        return fitted.Count == 0 ? null : "Ordo_WorkbenchUpgrades_Fitted".Translate(fitted.ToCommaList()).Resolve();
    }

    public override IEnumerable<Gizmo> CompGetGizmosExtra()
    {
        if (!DebugSettings.ShowDevGizmos)
        {
            yield break;
        }

        yield return new Command_Action
        {
            defaultLabel = "DEV: Fit upgrade",
            action = () => Find.WindowStack.Add(new FloatMenu(DevFitOptions()))
        };
        if (FittedItems.Count > 0 || modifications.Count > 0)
        {
            yield return new Command_Action
            {
                defaultLabel = "DEV: Remove upgrades",
                action = () =>
                {
                    foreach (var item in FittedItems.ToList())
                    {
                        TryRemove(item);
                    }

                    modifications.Clear();
                    Notify_Changed();
                }
            };
        }
    }

    // Every upgrade that fits, made at the chosen quality; ones that can't be fitted now say why
    private List<FloatMenuOption> DevFitOptions()
    {
        var options = new List<FloatMenuOption>();
        foreach (var upgrade in DefDatabase<WorkbenchUpgradeDef>.AllDefsListForReading.Where(Fits))
        {
            if (!CanFit(upgrade, out var reason))
            {
                options.Add(new FloatMenuOption($"{upgrade.LabelCap}: {reason}", null));
                continue;
            }

            if (!upgrade.IsItem)
            {
                options.Add(new FloatMenuOption(upgrade.LabelCap, () => TryAddModification(upgrade)));
                continue;
            }

            foreach (var quality in QualityUtility.AllQualityCategories)
            {
                options.Add(new FloatMenuOption($"{upgrade.LabelCap} ({quality.GetLabel()})", () => TryFit(MakeItem(upgrade, quality))));
            }
        }

        return options;
    }

    public static Thing MakeItem(
        WorkbenchUpgradeDef upgrade,
        QualityCategory quality
    )
    {
        var item = ThingMaker.MakeThing(upgrade.thing, upgrade.thing.MadeFromStuff ? GenStuff.DefaultStuffFor(upgrade.thing) : null);
        item.TryGetComp<CompQuality>()?.SetQuality(quality, ArtGenerationContext.Colony);
        return item;
    }

    public override void PostDestroy(
        DestroyMode mode,
        Map previousMap
    )
    {
        base.PostDestroy(mode, previousMap);
        var things = Container.things;
        if (things.Count == 0)
        {
            return;
        }

        switch (mode)
        {
            case DestroyMode.Vanish:
            case DestroyMode.QuestLogic:
                things.ClearAndDestroyContents();
                break;
            case DestroyMode.KillFinalize:
            case DestroyMode.KillFinalizeLeavingsOnly:
                // Each fitted item has an even chance to survive, damaged
                foreach (var item in things.ToList())
                {
                    if (Rand.Chance(0.5f) || previousMap == null)
                    {
                        things.Remove(item);
                        item.Destroy();
                        continue;
                    }

                    if (item.def.useHitPoints)
                    {
                        item.HitPoints = Mathf.Max(1, Mathf.RoundToInt(item.HitPoints * Rand.Range(0.25f, 0.75f)));
                    }

                    things.TryDrop(item, parent.Position, previousMap, ThingPlaceMode.Near, out _);
                }

                break;
            default:
                if (previousMap != null)
                {
                    things.TryDropAll(parent.Position, previousMap, ThingPlaceMode.Near);
                }
                else
                {
                    things.ClearAndDestroyContents();
                }

                break;
        }
    }

    public override void PostExposeData()
    {
        base.PostExposeData();
        Scribe_Deep.Look(ref Container.things, "fitted", Container);
        Scribe_Collections.Look(ref modifications, "modifications", LookMode.Def);
        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            Container.things ??= new ThingOwner<Thing>(Container);
            modifications ??= new List<WorkbenchUpgradeDef>();
            modifications.RemoveAll(upgrade => upgrade == null);
            Notify_Changed();
        }
    }
}
