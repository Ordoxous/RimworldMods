using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace Ordo.WorkbenchUpgrades;

[DefOf]
public static class UpgradeDefOf
{
    public static JobDef Ordo_FitUpgrade;

    public static JobDef Ordo_RemoveUpgrade;

    public static JobDef Ordo_RepairAttachment;

    public static JobDef Ordo_DeliverModificationMaterial;

    public static JobDef Ordo_BuildModification;

    public static JobDef Ordo_RemoveModification;

    public static ReservationLayerDef Ordo_UpgradeWork;

    static UpgradeDefOf()
    {
        DefOfHelper.EnsureInitializedInCtor(typeof(UpgradeDefOf));
    }
}

/// <summary>
/// Fits and takes out one kind of upgrade at benches whose slots aren't satisfied. Each job reserves the bench's cell on
/// its own reservation layer, so a bench has one upgrade job at a time without blocking its crafters.
/// </summary>
public abstract class WorkGiver_FitUpgrades : WorkGiver_Scanner
{
    protected abstract UpgradeKind Kind { get; }

    public override PathEndMode PathEndMode => PathEndMode.Touch;

    public override IEnumerable<Thing> PotentialWorkThingsGlobal(
        Pawn pawn
    )
    {
        var benches = UpgradeTracker.For(pawn.Map)?.Benches;
        if (benches == null)
        {
            yield break;
        }

        for (var i = 0; i < benches.Count; i++)
        {
            if (benches[i].SlotsOf(Kind).Any(slot => !slot.Satisfied))
            {
                yield return benches[i].parent;
            }
        }
    }

    public override bool ShouldSkip(
        Pawn pawn,
        bool forced = false
    ) => !PotentialWorkThingsGlobal(pawn).Any();

    public override Job JobOnThing(
        Pawn pawn,
        Thing thing,
        bool forced = false
    )
    {
        var comp = thing.TryGetComp<CompUpgradeSlots>();
        if (comp == null
            || thing.IsForbidden(pawn)
            || thing.IsBurning()
            || !pawn.CanReserve(thing.Position, 1, -1, UpgradeDefOf.Ordo_UpgradeWork, forced))
        {
            return null;
        }

        return Kind == UpgradeKind.Modification ? ModificationWork.JobFor(pawn, comp, forced) : UpgradeFitting.JobFor(pawn, comp, Kind, forced);
    }
}

// Tools are carried in and swapped by haulers
public class WorkGiver_FitTools : WorkGiver_FitUpgrades
{
    protected override UpgradeKind Kind => UpgradeKind.Tool;
}

// Attachments are mounted by constructors
public class WorkGiver_FitAttachments : WorkGiver_FitUpgrades
{
    protected override UpgradeKind Kind => UpgradeKind.Attachment;
}

public static class UpgradeWork
{
    // Ticks to fit or take out an upgrade: a tool is quick; an attachment takes its install work at the pawn's
    // construction speed, half of it to take out
    public static int TicksFor(
        Pawn pawn,
        WorkbenchUpgradeDef upgrade,
        bool removing
    )
    {
        if (upgrade == null || upgrade.kind == UpgradeKind.Tool)
        {
            return 90;
        }

        var work = Mathf.Max(upgrade.workToInstall, 60f) * (removing ? 0.5f : 1f);
        return Mathf.CeilToInt(work / Mathf.Max(pawn.GetStatValue(StatDefOf.ConstructionSpeed), 0.1f));
    }
}

/// <summary>Carries an item to a bench and fits it into the slot that wants it, swapping out whatever was there.</summary>
public class JobDriver_FitUpgrade : JobDriver
{
    private const TargetIndex BenchIndex = TargetIndex.A;
    private const TargetIndex ItemIndex = TargetIndex.B;

    private Thing Bench => job.GetTarget(BenchIndex).Thing;

    private CompUpgradeSlots Comp => Bench?.TryGetComp<CompUpgradeSlots>();

    public override bool TryMakePreToilReservations(
        bool errorOnFailed
    ) => pawn.Reserve(Bench.Position, job, 1, -1, UpgradeDefOf.Ordo_UpgradeWork, errorOnFailed)
         && pawn.Reserve(job.GetTarget(ItemIndex), job, 1, 1, null, errorOnFailed);

    public override IEnumerable<Toil> MakeNewToils()
    {
        this.FailOnDespawnedNullOrForbidden(BenchIndex);
        this.FailOnBurningImmobile(BenchIndex);
        this.FailOn(() => Comp == null || job.GetTarget(ItemIndex).Thing is not { } item || UpgradeFitting.SlotFor(Comp, item) == null);
        yield return Toils_Goto.GotoThing(ItemIndex, PathEndMode.ClosestTouch)
            .FailOnDespawnedNullOrForbidden(ItemIndex)
            .FailOnSomeonePhysicallyInteracting(ItemIndex);
        yield return Toils_Haul.StartCarryThing(ItemIndex);
        yield return Toils_Goto.GotoThing(BenchIndex, PathEndMode.Touch);

        var upgrade = job.GetTarget(ItemIndex).Thing?.TryGetComp<CompUpgradeItem>()?.Upgrade;
        yield return Toils_General.Wait(UpgradeWork.TicksFor(pawn, upgrade, false), BenchIndex)
            .WithProgressBarToilDelay(BenchIndex)
            .FailOnCannotTouch(BenchIndex, PathEndMode.Touch);

        var fit = ToilMaker.MakeToil("FitUpgrade");
        fit.initAction = () =>
        {
            var carried = pawn.carryTracker.CarriedThing;
            var comp = Comp;
            var slot = carried != null && comp != null ? UpgradeFitting.SlotFor(comp, carried) : null;
            if (slot != null)
            {
                comp.TryFit(carried, slot);
            }
        };
        fit.defaultCompleteMode = ToilCompleteMode.Instant;
        yield return fit;
    }
}

/// <summary>Takes out a fitted item the player no longer wants, leaving it beside the bench for haulers.</summary>
public class JobDriver_RemoveUpgrade : JobDriver
{
    private const TargetIndex BenchIndex = TargetIndex.A;

    private Thing Bench => job.GetTarget(BenchIndex).Thing;

    private CompUpgradeSlots Comp => Bench?.TryGetComp<CompUpgradeSlots>();

    private UpgradeSlot Slot => Comp == null
        ? null
        : CompUpgradeSlots.Kinds.Select(kind => UpgradeFitting.SlotToEmpty(Comp, kind)).FirstOrDefault(slot => slot != null);

    public override bool TryMakePreToilReservations(
        bool errorOnFailed
    ) => pawn.Reserve(Bench.Position, job, 1, -1, UpgradeDefOf.Ordo_UpgradeWork, errorOnFailed);

    public override IEnumerable<Toil> MakeNewToils()
    {
        this.FailOnDespawnedNullOrForbidden(BenchIndex);
        this.FailOnBurningImmobile(BenchIndex);
        this.FailOn(() => Slot == null);
        yield return Toils_Goto.GotoThing(BenchIndex, PathEndMode.Touch);
        yield return Toils_General.Wait(UpgradeWork.TicksFor(pawn, Slot?.Fitted, true), BenchIndex)
            .WithProgressBarToilDelay(BenchIndex)
            .FailOnCannotTouch(BenchIndex, PathEndMode.Touch);

        var remove = ToilMaker.MakeToil("RemoveUpgrade");
        remove.initAction = () =>
        {
            if (Slot is { item: { } item })
            {
                Comp.TryRemove(item, keepWanted: true);
            }
        };
        remove.defaultCompleteMode = ToilCompleteMode.Instant;
        yield return remove;
    }
}

/// <summary>A slot wants an upgrade that's nowhere on the map: nothing for colonists to fit until one is made.</summary>
public class Alert_UpgradeUnavailable : Alert
{
    private readonly List<Thing> culprits = new();

    public Alert_UpgradeUnavailable()
    {
        defaultLabel = "Ordo_WorkbenchUpgrades_AlertUnavailable".Translate();
        defaultPriority = AlertPriority.Medium;
    }

    private static IEnumerable<UpgradeSlot> Waiting(
        CompUpgradeSlots comp
    ) => comp.Slots.Where(slot => slot.kind != UpgradeKind.Modification && slot.item == null && slot.wanted != null && !slot.wantBest
                                  && UpgradeFitting.FindItemFor(comp, slot) == null);

    public override TaggedString GetExplanation()
    {
        var lines = Find.Maps.SelectMany(map => UpgradeTracker.For(map)?.Benches ?? new List<CompUpgradeSlots>())
            .SelectMany(comp => Waiting(comp).Select(slot =>
                $"  - {comp.parent.LabelCap}: {(slot.wantBest ? "Ordo_WorkbenchUpgrades_BestTool".Translate().Resolve() : slot.wanted.label)}"))
            .ToList();
        return "Ordo_WorkbenchUpgrades_AlertUnavailableDesc".Translate(string.Join("\n", lines));
    }

    public override AlertReport GetReport()
    {
        culprits.Clear();
        foreach (var map in Find.Maps)
        {
            if (UpgradeTracker.For(map) is not { } tracker)
            {
                continue;
            }

            foreach (var comp in tracker.Benches)
            {
                if (comp.parent.Faction == Faction.OfPlayer && Waiting(comp).Any())
                {
                    culprits.Add(comp.parent);
                }
            }
        }

        return AlertReport.CulpritsAre(culprits);
    }
}
