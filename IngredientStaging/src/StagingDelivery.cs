using System.Collections.Generic;
using RimWorld;
using Verse;

namespace Ordo.IngredientStaging;

/// <summary>
/// What to deliver to a bench, worked out from vanilla's own ingredient choice for its staged bill each time rather than
/// kept as a running count. The search a crafter would run, made by the hauler, already sees the staged items (through
/// the ingredient-search patch) and takes them first; whatever else it picks from the map is still missing. So the bench
/// gets exactly what the bill's filter, search radius and mixing rules would have a crafter fetch, and never more.
/// </summary>
public static class StagingDelivery
{
    private static readonly List<ThingCount> Chosen = new();
    private static readonly List<IngredientCount> Missing = new();

    /// <summary>
    /// Whether the bench's staged bill wants more delivered: it stages for a bill that still wants staging and doing now,
    /// and the bench could be used for it (not broken down, powered if it needs power).
    /// </summary>
    public static bool WantsDelivery(
        CompIngredientStaging comp
    )
    {
        var bill = comp.StagedFor;
        return comp.parent.Spawned
               && bill != null
               && BillStaging.WantsStaging(bill)
               && bill.ShouldDoNow()
               && comp.parent is Building_WorkTable table
               && table.UsableForBillsAfterFueling()
               && (table.CanWorkWithoutPower || table.powerComp is { PowerOn: true });
    }

    /// <summary>
    /// The next stack for the hauler to bring: the first thing on the map that vanilla's choice for the bill would fetch,
    /// with the count it would take. Things in other containers (haul sources) aren't delivered.
    /// </summary>
    public static bool TryFindDelivery(
        CompIngredientStaging comp,
        Pawn pawn,
        out Thing thing,
        out int count
    )
    {
        if (comp.TryGetPlan(pawn, out thing, out count))
        {
            return thing != null;
        }

        thing = null;
        count = 0;
        Choose(comp, pawn);
        foreach (var chosen in Chosen)
        {
            if (chosen.Thing.Spawned && chosen.Count > 0)
            {
                thing = chosen.Thing;
                count = chosen.Count;
                break;
            }
        }

        Chosen.Clear();
        comp.SetPlan(pawn, thing, count);
        return thing != null;
    }

    /// <summary>
    /// How much of the carried stack the bench takes: what vanilla's choice for the bill, made with the stack at the bench
    /// beside what's staged, would use of it. Between the job being given and the stack arriving, a crafter may have used
    /// the staged items, the bill may have changed, or other stacks may now be closer; this is the exact-count guard.
    /// </summary>
    public static int CountToStage(
        CompIngredientStaging comp,
        Pawn pawn,
        Thing carried
    )
    {
        if (!WantsDelivery(comp))
        {
            return 0;
        }

        comp.Incoming = carried;
        try
        {
            Choose(comp, pawn);
        }
        finally
        {
            comp.Incoming = null;
        }

        var count = ThingCountUtility.CountOf(Chosen, carried);
        Chosen.Clear();
        return count;
    }

    // With a list for missing ingredients, vanilla's choice keeps what it found for the ingredients it could find, so a
    // bench whose components aren't on the map still gets its steel
    private static void Choose(
        CompIngredientStaging comp,
        Pawn pawn
    )
    {
        Chosen.Clear();
        Missing.Clear();
        WorkGiver_DoBill.TryFindBestBillIngredients(comp.StagedFor, pawn, comp.parent, Chosen, Missing);
        Missing.Clear();
    }
}
