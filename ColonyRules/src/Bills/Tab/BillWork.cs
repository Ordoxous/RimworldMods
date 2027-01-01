using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace Ordo.BillThings;

// The one of a bill's items that's been started: who's at it, or the unfinished item left lying and who started it.
// The game lets only the colonist who started an item finish it, unless No Job Authors is there (Shared).
public class BillWork
{
    private readonly Bill bill;
    // Working on the bill now, or null
    public readonly Pawn Worker;
    // Null for recipes that leave no unfinished item, such as meals
    public readonly UnfinishedThing Item;

    private BillWork(
        Bill bill,
        Pawn worker,
        UnfinishedThing item
    )
    {
        this.bill = bill;
        Worker = worker;
        Item = item;
    }

    // Null when nothing is started
    public static BillWork Of(
        Bill bill,
        Building_WorkTable bench,
        List<Pawn> pawns
    )
    {
        var worker = pawns.FirstOrDefault(pawn => pawn.CurJob?.bill == bill);
        // On the way to the bench the item is carried, and only the job knows it
        var item = worker != null ? worker.carryTracker?.CarriedThing as UnfinishedThing ?? worker.CurJob.targetB.Thing as UnfinishedThing : null;
        if (item == null && bill is Bill_ProductionWithUft production)
        {
            // This unbinds an item whose colonist can't finish it for now, so it goes before BoundUft
            _ = production.BoundWorker;
            // A worker without an item is still fetching what a new one needs
            item = production.BoundUft ?? (worker == null ? Unbound(production, bench) : null);
        }

        return worker == null && item is not { Destroyed: false } ? null : new BillWork(bill, worker, item);
    }

    // An item no bill holds goes to the first bill for it that its colonist comes to
    private static UnfinishedThing Unbound(
        Bill_ProductionWithUft bill,
        Building_WorkTable bench
    )
    {
        if (bill.recipe.unfinishedThingDef is not { } def || bill.suspended)
            return null;
        var shared = SharedAuthors.For(bill.recipe);
        if (shared && !SharedAuthors.TakeUpUnbound)
            return null;
        UnfinishedThing best = null;
        foreach (var level in MultiFloorsStack.WithLevels(bench.Map))
        {
            foreach (var thing in level.listerThings.ThingsOfDef(def))
            {
                if (thing is UnfinishedThing { Initialized: true, BoundBill: null } item
                    && (shared || item.Creator is { Dead: false, Destroyed: false } creator && creator.Faction == Faction.OfPlayer) && item.Recipe == bill.recipe && !item.IsForbidden(Faction.OfPlayer)
                    && (best == null || item.workLeft < best.workLeft) && Accepts(bill, item))
                    best = item;
            }
        }

        return best != null && bench.BillStack.Bills.First(other => other is Bill_ProductionWithUft { suspended: false, BoundUft: null } same
            && same.recipe == bill.recipe && Accepts(same, best)) == bill ? best : null;
    }

    private static bool Accepts(
        Bill bill,
        UnfinishedThing item
    ) => item.ingredients.TrueForAll(ingredient => bill.IsFixedOrAllowedIngredient(ingredient.def));

    public bool Bound => Item?.BoundBill == bill;

    // Anyone the bill allows can finish the item, and who started it isn't known
    public bool Shared => Item != null && SharedAuthors.For(bill.recipe);

    public string StarterName => Item.Creator?.LabelShortCap ?? Item.creatorName;

    // Read when drawn, so the bar moves with the work. Null before the work itself has begun
    public float? Done
    {
        get
        {
            float left;
            Thing thing;
            if (Item != null)
            {
                if (Item.Destroyed || !Item.Initialized)
                    return null;
                left = Item.workLeft;
                thing = Item;
            }
            else
            {
                // It's 0 until the work starts
                if (Worker?.CurJob?.bill != bill || Worker.jobs.curDriver is not JobDriver_DoBill { workLeft: > 0f } driver)
                    return null;
                left = driver.workLeft;
                thing = Worker.CurJob.targetB.Thing;
            }

            var total = bill.GetWorkAmount(thing);
            return total > 0f ? Mathf.Clamp01(1f - left / total) : null;
        }
    }

    public string Tip()
    {
        var done = Done?.ToStringPercent();
        if (Item == null)
            return done == null ? null : "Ordo_BillThings_WorkerTip".Translate(Worker.LabelShortCap, done).ToString();
        if (done != null && Shared)
            return "Ordo_BillThings_AnyoneTip".Translate(Item.LabelCap, done, Item.workLeft.ToStringWorkAmount()).ToString();
        return done == null ? null : "Ordo_BillThings_UnfinishedTip".Translate(Item.LabelCap, StarterName, done, Item.workLeft.ToStringWorkAmount()).ToString();
    }
}
