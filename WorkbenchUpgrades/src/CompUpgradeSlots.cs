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
/// A bench's upgrade slots (<see cref="UpgradeSlot"/>): what's fitted in each and what the player wants there. Fitted
/// tools and attachments are held in an <see cref="UpgradeContainer"/>; the effects of everything fitted are cached.
/// </summary>
public class CompUpgradeSlots : ThingComp
{
    public static readonly UpgradeKind[] Kinds = { UpgradeKind.Tool, UpgradeKind.Attachment, UpgradeKind.Modification };

    private UpgradeContainer container;

    private List<UpgradeSlot> slots = new();

    // Each fitted upgrade's effects with its current scale; null when something changed since it was worked out
    private List<(WorkbenchUpgradeDef upgrade, UpgradeEffect effect, float scale)> active;

    public CompProperties_UpgradeSlots Props => (CompProperties_UpgradeSlots)props;

    public int Tier => Props.tier;

    public UpgradeContainer Container => container ??= new UpgradeContainer(parent);

    public IReadOnlyList<Thing> FittedItems => Container.things.InnerListForReading;

    public List<UpgradeSlot> Slots
    {
        get
        {
            EnsureSlots();
            return slots;
        }
    }

    public IEnumerable<UpgradeSlot> SlotsOf(
        UpgradeKind kind
    ) => Slots.Where(slot => slot.kind == kind);

    public IEnumerable<WorkbenchUpgradeDef> Modifications => SlotsOf(UpgradeKind.Modification).Where(slot => slot.built != null).Select(slot => slot.built);

    public IEnumerable<WorkbenchUpgradeDef> AllFitted => Slots.Select(slot => slot.Fitted).Where(upgrade => upgrade != null);

    // The tier's count, plus tool slots from fitted attachments such as a tool rack. Read from the slot list's field, not
    // Slots, which calls this to size itself.
    public int SlotsFor(
        UpgradeKind kind
    )
    {
        var count = Props.SlotsFor(kind);
        if (kind == UpgradeKind.Tool)
        {
            foreach (var slot in slots)
            {
                if (slot.kind == UpgradeKind.Attachment && slot.Fitted is { } upgrade)
                {
                    count += upgrade.effects.Sum(effect => effect.ExtraToolSlots);
                }
            }
        }

        return count;
    }

    public int UsedSlots(
        UpgradeKind kind
    ) => SlotsOf(kind).Count(slot => !slot.IsEmpty);

    public bool Fits(
        WorkbenchUpgradeDef upgrade
    ) => upgrade.Fits(parent.def, Tier);

    public bool AllSatisfied => Slots.All(slot => slot.Satisfied);

    // Matches the slot list to the bench's slot counts. A slot that's gone gives back what it held.
    private void EnsureSlots()
    {
        foreach (var kind in Kinds)
        {
            var have = slots.Count(slot => slot.kind == kind);
            var want = SlotsFor(kind);
            for (; have < want; have++)
            {
                slots.Add(new UpgradeSlot(kind));
            }

            for (; have > want; have--)
            {
                var extra = slots.Last(slot => slot.kind == kind);
                if (extra.item != null && parent.Spawned)
                {
                    Container.things.TryDrop(extra.item, parent.InteractionCell, parent.Map, ThingPlaceMode.Near, out _);
                }

                slots.Remove(extra);
                active = null;
            }
        }
    }

    // Upgrades in the bench's other slots, fitted or wanted
    private IEnumerable<WorkbenchUpgradeDef> InOtherSlots(
        UpgradeSlot except
    ) => Slots.Where(slot => slot != except).SelectMany(slot => new[] { slot.Fitted, slot.wanted }).Where(upgrade => upgrade != null);

    /// <summary>
    /// Whether upgrade can be fitted now, into the given slot or any free one; if not, reason says why, for the player.
    /// Fitting into a slot that holds something else swaps it.
    /// </summary>
    public bool CanFit(
        WorkbenchUpgradeDef upgrade,
        out string reason,
        UpgradeSlot into = null
    )
    {
        reason = null;
        if (!Fits(upgrade))
        {
            reason = "Ordo_WorkbenchUpgrades_DoesntFit".Translate(upgrade.label, parent.LabelShort);
            return false;
        }

        if (into != null && into.kind != upgrade.kind)
        {
            reason = "Ordo_WorkbenchUpgrades_WrongSlot".Translate(KindLabel(upgrade.kind));
            return false;
        }

        if (into == null && UsedSlots(upgrade.kind) >= SlotsFor(upgrade.kind))
        {
            reason = "Ordo_WorkbenchUpgrades_NoFreeSlot".Translate(KindLabel(upgrade.kind));
            return false;
        }

        var others = Slots.Where(slot => slot != into).Select(slot => slot.Fitted).Where(fitted => fitted != null).ToList();
        if (others.Contains(upgrade))
        {
            reason = "Ordo_WorkbenchUpgrades_AlreadyFitted".Translate(upgrade.label);
            return false;
        }

        if (upgrade.exclusionGroup != null && others.FirstOrDefault(other => other.exclusionGroup == upgrade.exclusionGroup) is { } clash)
        {
            reason = "Ordo_WorkbenchUpgrades_Excludes".Translate(clash.label);
            return false;
        }

        return true;
    }

    /// <summary>Whether the player can ask for upgrade in slot: it fits, and no other slot has it or clashes with it.</summary>
    public bool CanWant(
        UpgradeSlot slot,
        WorkbenchUpgradeDef upgrade,
        out string reason
    )
    {
        reason = null;
        if (!Fits(upgrade) || upgrade.kind != slot.kind)
        {
            reason = "Ordo_WorkbenchUpgrades_DoesntFit".Translate(upgrade.label, parent.LabelShort);
            return false;
        }

        var others = InOtherSlots(slot).ToList();
        if (others.Contains(upgrade))
        {
            reason = "Ordo_WorkbenchUpgrades_InAnotherSlot".Translate(upgrade.label);
            return false;
        }

        if (upgrade.exclusionGroup != null && others.FirstOrDefault(other => other.exclusionGroup == upgrade.exclusionGroup) is { } clash)
        {
            reason = "Ordo_WorkbenchUpgrades_Excludes".Translate(clash.label);
            return false;
        }

        return true;
    }

    // What fits this bench in a slot of this kind
    public IEnumerable<WorkbenchUpgradeDef> Candidates(
        UpgradeKind kind
    ) => DefDatabase<WorkbenchUpgradeDef>.AllDefsListForReading.Where(upgrade => upgrade.kind == kind && Fits(upgrade));

    public static string KindLabel(
        UpgradeKind kind
    ) => ("Ordo_WorkbenchUpgrades_Kind_" + kind).Translate();

    /// <summary>
    /// Puts a tool or attachment item into a slot, taking it off the map or out of whatever holds it. With no slot given,
    /// the first empty one of its kind. A slot that wanted nothing now wants what it got.
    /// </summary>
    public bool TryFit(
        Thing item,
        UpgradeSlot into = null
    )
    {
        var upgrade = item.TryGetComp<CompUpgradeItem>()?.Upgrade;
        if (upgrade == null || !CanFit(upgrade, out _, into))
        {
            return false;
        }

        into ??= SlotsOf(upgrade.kind).FirstOrDefault(slot => slot.IsEmpty);
        if (into == null)
        {
            return false;
        }

        if (into.item != null && !TryTakeOut(into))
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

        into.item = item;
        if (into.WantsEmpty)
        {
            into.wanted = upgrade;
        }

        Notify_Changed();
        return true;
    }

    /// <summary>Takes a fitted item out and drops it beside the bench. Unless keepWanted, its slot then wants nothing.</summary>
    public bool TryRemove(
        Thing item,
        bool keepWanted = false
    )
    {
        var slot = Slots.FirstOrDefault(s => s.item == item);
        if (slot == null || !TryTakeOut(slot))
        {
            return false;
        }

        if (!keepWanted)
        {
            slot.wanted = null;
            slot.wantBest = false;
        }

        return true;
    }

    private bool TryTakeOut(
        UpgradeSlot slot
    )
    {
        if (!parent.Spawned || slot.item == null || !Container.things.Contains(slot.item))
        {
            return false;
        }

        var dropped = Container.things.TryDrop(slot.item, parent.InteractionCell, parent.Map, ThingPlaceMode.Near, out _);
        slot.item = null;
        Notify_Changed();
        return dropped;
    }

    public bool TryAddModification(
        WorkbenchUpgradeDef upgrade,
        UpgradeSlot into = null
    )
    {
        if (upgrade.IsItem || !CanFit(upgrade, out _, into))
        {
            return false;
        }

        into ??= SlotsOf(UpgradeKind.Modification).FirstOrDefault(slot => slot.IsEmpty);
        if (into == null)
        {
            return false;
        }

        into.built = upgrade;
        if (into.WantsEmpty)
        {
            into.wanted = upgrade;
        }

        Notify_Changed();
        return true;
    }

    public bool RemoveModification(
        WorkbenchUpgradeDef upgrade
    )
    {
        var slot = SlotsOf(UpgradeKind.Modification).FirstOrDefault(s => s.built == upgrade);
        if (slot == null)
        {
            return false;
        }

        slot.built = null;
        slot.wanted = null;
        Notify_Changed();
        return true;
    }

    // Anything that changes a fitted upgrade's scale calls this: fitting, removing, wear, charges, breaking, repairing
    public void Notify_Changed()
    {
        active = null;
        // Max HP is an immutable stat, cached per thing for good: clear it so a reinforced frame shows
        StatDefOf.MaxHitPoints.Worker.ClearCacheForThing(parent);
        StatDefOf.Flammability.Worker.ClearCacheForThing(parent);
        // The power draw is set when power vars are set up; redo it so a changed PowerFactor applies now
        if (parent.Spawned)
        {
            parent.TryGetComp<CompPowerTrader>()?.SetUpPowerVars();
        }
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
            foreach (var slot in Slots)
            {
                if (slot.item != null && slot.Fitted is { } upgrade)
                {
                    var scale = UpgradeScale.For(slot.item, upgrade);
                    active.AddRange(upgrade.effects.Select(effect => (upgrade, effect, scale)));
                }
                else if (slot.built != null)
                {
                    active.AddRange(slot.built.effects.Select(effect => (slot.built, effect, 1f)));
                }
            }

            return active;
        }
    }

    // The fitted effects working now: those with a room requirement only while it's met
    private IEnumerable<(WorkbenchUpgradeDef upgrade, UpgradeEffect effect, float scale)> Live
    {
        get
        {
            foreach (var entry in ActiveEffects)
            {
                if (entry.effect.ActiveAt(parent))
                {
                    yield return entry;
                }
            }
        }
    }

    public int SkillLevelsOffset => Live.Sum(entry => entry.effect.SkillLevelsValue);

    public float IngredientFactorFor(
        RecipeDef recipe
    )
    {
        var factor = 1f;
        foreach (var (_, effect, _) in Live)
        {
            factor *= effect.IngredientFactorFor(recipe);
        }

        return factor;
    }

    public float GestationSpeed => Live.Sum(entry => entry.effect.GestationSpeedValue * entry.scale);

    public float QualityBonusFor(
        ThingDef product
    )
    {
        var total = 0f;
        foreach (var (_, effect, scale) in Live)
        {
            total += effect.QualityFor(product) * scale;
        }

        return total;
    }

    public float YieldFor(
        RecipeDef recipe
    )
    {
        var total = 0f;
        foreach (var (_, effect, scale) in Live)
        {
            total += effect.YieldFor(recipe) * scale;
        }

        return total;
    }

    public float FuelFactor
    {
        get
        {
            var factor = 1f;
            foreach (var (_, effect, _) in Live)
            {
                factor *= effect.FuelFactorValue;
            }

            return factor;
        }
    }

    public float PowerFactor
    {
        get
        {
            var factor = 1f;
            foreach (var (_, effect, _) in Live)
            {
                factor *= effect.PowerFactorValue;
            }

            return factor;
        }
    }

    public bool SuppressFilth => Live.Any(entry => entry.effect.SuppressesFilth);

    // Reductions combine as chances: two 30% reductions make 51%
    public float FoodPoisonReduction
    {
        get
        {
            var kept = 1f;
            foreach (var (_, effect, scale) in Live)
            {
                kept *= 1f - Mathf.Clamp01(effect.FoodPoisonReductionValue * scale);
            }

            return 1f - kept;
        }
    }

    // How fast the bench's tools wear, from effects such as a tool rack's
    public float ToolWearFactor
    {
        get
        {
            var factor = 1f;
            foreach (var (_, effect, _) in Live)
            {
                factor *= effect.ToolWearFactor;
            }

            return factor;
        }
    }

    // Research work not yet applied as wear: research comes a little every tick, so it's applied in batches
    private float pendingResearchWork;

    private float researchChargeWork;

    public void Notify_ResearchWork(
        float work
    )
    {
        pendingResearchWork += work;
        if (pendingResearchWork < 250f)
        {
            return;
        }

        researchChargeWork += pendingResearchWork;
        var bills = Mathf.FloorToInt(researchChargeWork / UpgradeWear.ResearchWorkPerCharge);
        researchChargeWork -= bills * UpgradeWear.ResearchWorkPerCharge;
        UpgradeWear.Notify_WorkDone(this, pendingResearchWork, bills);
        pendingResearchWork = 0f;
    }

    public float OffsetFor(
        StatDef stat
    )
    {
        var total = 0f;
        foreach (var (_, effect, scale) in Live)
        {
            total += effect.OffsetFor(stat) * scale;
        }

        return total;
    }

    // The bench's total bonuses, one line each: stat offsets added up by stat, other effects as they describe themselves
    public List<string> SummaryLines()
    {
        var lines = new List<string>();
        foreach (var stat in ActiveEffects.Select(entry => entry.effect).OfType<StatOffset>().Select(effect => effect.stat).Distinct())
        {
            lines.Add($"{stat.LabelCap}: {OffsetFor(stat).ToStringByStyle(ToStringStyle.PercentZero, ToStringNumberSense.Offset)}");
        }

        lines.AddRange(ActiveEffects.Where(entry => entry.effect is not StatOffset).Select(entry => entry.effect.Describe(entry.scale)));
        return lines;
    }

    public override string CompInspectStringExtra()
    {
        var fitted = Slots.Where(slot => !slot.IsEmpty).Select(slot => slot.item?.LabelNoCount ?? slot.built.label).ToList();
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
        if (!AllSatisfied)
        {
            yield return new Command_Action
            {
                defaultLabel = "DEV: Fit wanted upgrades",
                action = DevSatisfyAll
            };
        }

        if (Slots.Any(slot => !slot.IsEmpty))
        {
            yield return new Command_Action
            {
                defaultLabel = "DEV: Remove upgrades",
                action = () =>
                {
                    foreach (var slot in Slots)
                    {
                        if (slot.item != null)
                        {
                            TryRemove(slot.item);
                        }
                        else if (slot.built != null)
                        {
                            RemoveModification(slot.built);
                        }
                    }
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

    /// <summary>
    /// Dev mode: makes every slot hold what's wanted, as the fitting jobs will. New items are made at the slot's minimum
    /// quality, or Normal if that's lower; a slot wanting the best gets the first upgrade that fits.
    /// </summary>
    public void DevSatisfyAll()
    {
        foreach (var slot in Slots.Where(slot => !slot.Satisfied))
        {
            if (slot.WantsEmpty)
            {
                if (slot.item != null)
                {
                    TryRemove(slot.item);
                }
                else if (slot.built != null)
                {
                    RemoveModification(slot.built);
                }

                continue;
            }

            if (slot.kind == UpgradeKind.Modification)
            {
                slot.built = slot.wanted;
                Notify_Changed();
                continue;
            }

            var upgrade = slot.wanted ?? Candidates(slot.kind).FirstOrDefault(candidate => CanWant(slot, candidate, out _));
            if (upgrade != null)
            {
                var quality = slot.minQuality > QualityCategory.Normal ? slot.minQuality : QualityCategory.Normal;
                TryFit(MakeItem(upgrade, quality), slot);
            }
        }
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

    public override void PostSpawnSetup(
        bool respawningAfterLoad
    )
    {
        base.PostSpawnSetup(respawningAfterLoad);
        EnsureSlots();
        UpgradeTracker.For(parent.Map)?.Register(this);
    }

    public override void PostDeSpawn(
        Map map,
        DestroyMode mode = DestroyMode.Vanish
    )
    {
        base.PostDeSpawn(map, mode);
        UpgradeTracker.For(map)?.Deregister(this);
    }

    public override void PostDestroy(
        DestroyMode mode,
        Map previousMap
    )
    {
        base.PostDestroy(mode, previousMap);
        foreach (var slot in slots)
        {
            slot.item = null;
        }

        // Deconstructed or cancelled: modifications refund half their cost, and undelivered materials come back whole
        if (previousMap != null && mode is not (DestroyMode.Vanish or DestroyMode.QuestLogic or DestroyMode.KillFinalize or DestroyMode.KillFinalizeLeavingsOnly))
        {
            foreach (var slot in slots.Where(slot => slot.kind == UpgradeKind.Modification))
            {
                ModificationWork.Remove(this, slot, previousMap, parent.Position);
                ModificationWork.RefundDeliveries(this, slot, previousMap, parent.Position);
            }
        }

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
        // The items first, so the slots' references to them resolve
        Scribe_Deep.Look(ref Container.things, "fitted", Container);
        Scribe_Collections.Look(ref slots, "slots", LookMode.Deep);
        Scribe_Values.Look(ref pendingResearchWork, "pendingResearchWork");
        Scribe_Values.Look(ref researchChargeWork, "researchChargeWork");
        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            Container.things ??= new ThingOwner<Thing>(Container);
            slots ??= new List<UpgradeSlot>();
            foreach (var slot in slots)
            {
                // A fitted item that didn't load leaves its slot empty; a removed def leaves nothing wanted
                if (slot.item != null && !Container.things.Contains(slot.item))
                {
                    slot.item = null;
                }
            }

            EnsureSlots();
            Notify_Changed();
        }
    }
}
