using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using ReSpliceCore;
using RimWorld;
using UnityEngine;
using Verse;

namespace Ordo.Tweaks;

public enum XenogermRepeat
{
    Count,
    Stock,
    Forever
}

/// <summary>What a xenogerm duplicator was told to make.</summary>
public class XenogermOrder : IExposable
{
    // What to copy, and what the copies are: the same, unless the archite genes are left out
    public XenogermKind original;
    public XenogermKind product;
    public XenogermRepeat repeat;
    public int target = 1;
    public int made;

    // For loading
    public XenogermOrder()
    {
    }

    public XenogermOrder(XenogermKind original, bool withoutArchites, XenogermRepeat repeat, int target)
    {
        this.original = original;
        this.repeat = repeat;
        this.target = Mathf.Max(target, 1);
        product = withoutArchites && original.ArchiteGenes > 0 ? WithoutArchites(original) : original;
    }

    public bool WithoutArchitesOn => product.genes.Count < original.genes.Count;

    // Under a name of its own, so it's never taken for the whole one
    private static XenogermKind WithoutArchites(XenogermKind kind) =>
        new(kind.name.NullOrEmpty() ? kind.name : "Ordo_Tweaks_XenogermWithoutArchites".Translate(kind.name), kind.icon, kind.genes.Where(gene => gene.biostatArc <= 0));

    public void ExposeData()
    {
        Scribe_Deep.Look(ref original, "original");
        Scribe_Deep.Look(ref product, "product");
        Scribe_Values.Look(ref repeat, "repeat");
        Scribe_Values.Look(ref target, "target", 1);
        Scribe_Values.Look(ref made, "made");
    }
}

/// <summary>
/// A xenogerm duplicator's order (see <see cref="XenogermDuplicators"/>, whose patches call this). The xenogerm to copy is
/// ReSplice's own <c>xenogermToDuplicate</c>, so its work giver brings it, and it stays inside until the order is done.
/// </summary>
public class CompXenogermDuplicatorOrder : ThingComp
{
    private const int CheckInterval = 60;

    private static readonly MethodInfo JobCleanup = AccessTools.Method("ReSpliceCore.Building_XenogermDuplicator:JobCleanup");

    public XenogermOrder order;

    // How many of the product there were at the last check, for "keep X in stock"
    private int stock;

    private Building_XenogermDuplicator Machine => (Building_XenogermDuplicator)parent;

    public bool Working => order != null && parent.Spawned && TweaksSettings.XenogermDuplicatorOrders;

    private bool Stocked => order.repeat == XenogermRepeat.Stock && stock >= order.target;

    // The capsules a copy takes; none while there's nothing to make
    public int CapsulesNeeded => Stocked && Machine.ticksDone == 0 ? 0 : order.product.ArchiteGenes;

    // A copy that was started is finished even if the stock was met meanwhile
    public bool CanWork => (Machine.ticksDone > 0 || !Stocked) && Machine.compRefuelable.Fuel >= order.product.ArchiteGenes;

    public void Place(XenogermOrder newOrder)
    {
        if (Machine.StoredXenogerm is { } stored && !newOrder.original.Matches(stored))
        {
            Drop(stored);
        }

        if (Machine.StoredXenogerm == null)
        {
            Reset();
        }

        order = newOrder;
        Check();
    }

    public void Cancel()
    {
        if (Machine.StoredXenogerm is { } stored)
        {
            Drop(stored);
        }

        Reset();
        order = null;
    }

    // Once ReSplice's own cleanup has run
    public void Clear() => order = null;

    // ReSplice's cleanup of the progress and the chosen xenogerm. It ends the order too, through our patch
    private void Reset() => JobCleanup.Invoke(Machine, null);

    public void FinishCopy()
    {
        var machine = Machine;
        var stored = machine.StoredXenogerm;
        var finishing = order;
        // Work only goes on with enough of them; ReSplice's debug command finishes regardless
        machine.compRefuelable.ConsumeFuel(Mathf.Min(finishing.product.ArchiteGenes, machine.compRefuelable.Fuel));
        var copy = finishing.product.Make();
        Drop(copy);
        finishing.made++;
        if (finishing.repeat == XenogermRepeat.Count && finishing.made >= finishing.target)
        {
            Drop(stored);
            Reset();
            Messages.Message("RS.FinishedXenogermDuplicationMessage".Translate(), new List<Thing> { stored, copy }, MessageTypeDefOf.PositiveEvent);
            return;
        }

        Reset();
        order = finishing;
        Check();
        Messages.Message("Ordo_Tweaks_XenogermCopied".Translate(finishing.product.LabelCap, Progress()), copy, MessageTypeDefOf.SilentInput, historical: false);
    }

    private void Drop(Xenogerm xenogerm) =>
        GenPlace.TryPlaceThing(xenogerm, parent.Position, parent.Map, ThingPlaceMode.Near, null, cell => cell.GetEdifice(parent.Map)?.def != parent.def);

    public override void CompTickInterval(int delta)
    {
        if (parent.IsHashIntervalTick(CheckInterval, delta) && Working)
        {
            Check();
        }
    }

    private void Check()
    {
        stock = order.repeat == XenogermRepeat.Stock ? CountStock() : 0;
        if (Machine.StoredXenogerm == null && !StillGood(Machine.xenogermToDuplicate))
        {
            Machine.xenogermToDuplicate = null;
            Machine.xenogermToDuplicate = FindOriginal();
        }
    }

    // One on its way in a pawn's hands is
    private bool StillGood(Xenogerm xenogerm) =>
        xenogerm is { Destroyed: false } && order.original.Matches(xenogerm)
        && (xenogerm.Spawned
            ? !xenogerm.IsForbidden(Faction.OfPlayer) && xenogerm.targetPawn == null && MultiFloorsStack.WithLevels(parent.Map).Contains(xenogerm.Map)
            : xenogerm.ParentHolder is Pawn_CarryTracker);

    // The nearest free one, on the machine's own level first
    private Xenogerm FindOriginal() =>
        XenogermDuplicators.InReach(parent.Map, ThingDefOf.Xenogerm).OfType<Xenogerm>()
            .Where(xenogerm => order.original.Matches(xenogerm) && XenogermGroup.IsFree(xenogerm))
            .OrderBy(xenogerm => xenogerm.Map == parent.Map ? 0 : 1)
            .ThenBy(xenogerm => xenogerm.Position.DistanceToSquared(parent.Position))
            .FirstOrDefault();

    // Those that are lying around or being carried, on every level, but not those that will be implanted or copied
    public int CountStock()
    {
        var count = 0;
        foreach (var level in MultiFloorsStack.WithLevels(parent.Map))
        {
            foreach (var thing in level.listerThings.ThingsOfDef(ThingDefOf.Xenogerm))
            {
                if (!thing.Position.Fogged(level) && IsStock(thing))
                {
                    count++;
                }
            }

            foreach (var pawn in level.mapPawns.SpawnedPawnsInFaction(Faction.OfPlayer))
            {
                if (pawn.carryTracker?.CarriedThing is Xenogerm carried && IsStock(carried))
                {
                    count++;
                }
            }
        }

        return count;
    }

    private bool IsStock(Thing thing) =>
        thing is Xenogerm { targetPawn: null } xenogerm && order.product.Matches(xenogerm) && !XenogermDuplicators.IsWanted(xenogerm);

    private string Progress() => order.repeat switch
    {
        XenogermRepeat.Stock => "Ordo_Tweaks_XenogermProgressStock".Translate(stock, order.target),
        XenogermRepeat.Forever => "Ordo_Tweaks_XenogermProgressForever".Translate(order.made),
        _ => "Ordo_Tweaks_XenogermProgressCount".Translate(order.made, order.target)
    };

    // What it's waiting for, or null
    public string Waiting()
    {
        // Also while the original is still on its way
        if (Machine.ticksDone == 0 && Stocked)
        {
            return "Ordo_Tweaks_XenogermStocked".Translate();
        }

        if (Machine.StoredXenogerm == null)
        {
            return Machine.xenogermToDuplicate == null
                ? "Ordo_Tweaks_XenogermNoOriginal".Translate(order.original.LabelCap)
                : "Ordo_Tweaks_XenogermAwaited".Translate(order.original.LabelCap);
        }

        var refuelable = Machine.compRefuelable;
        var missing = Mathf.CeilToInt(order.product.ArchiteGenes - refuelable.Fuel);
        if (missing <= 0)
        {
            return null;
        }

        var text = "Ordo_Tweaks_XenogermCapsules".Translate(missing);
        return refuelable.allowAutoRefuel ? text : text + " " + "Ordo_Tweaks_XenogermCapsulesOff".Translate();
    }

    public override string CompInspectStringExtra()
    {
        if (!Working)
        {
            return null;
        }

        var text = "Ordo_Tweaks_XenogermOrder".Translate(order.product.LabelCap, Progress()).ToString();
        return Waiting() is { } waiting ? text + "\n" + waiting : text;
    }

    public override void PostExposeData()
    {
        Scribe_Deep.Look(ref order, "ordoXenogermOrder");
        Scribe_Values.Look(ref stock, "ordoXenogermStock");
        if (Scribe.mode == LoadSaveMode.PostLoadInit && (order?.original == null || order.product == null))
        {
            order = null;
        }
    }
}
