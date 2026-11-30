using RimWorld;
using Verse;

namespace Ordo.IngredientStaging;

/// <summary>
/// Staged items still count as the colony's. Vanilla's resource readout counts only what's in storage, and a "Do until X"
/// bill counts either that readout or the spawned things, carried things and storage containers on the map; a staged item
/// is none of those, so staging 30 steel would take 30 off the readout and could start a smelting bill again.
/// </summary>
public static class ResourceCounts
{
    // Postfix on ResourceCounter.UpdateResourceCounts, which counts storage from scratch: staged stacks are added on, with
    // the same rules for what counts (a resource, which every key is, fresh and not fogged)
    public static void AddStaged(
        ResourceCounter counter
    ) => StagingTracker.AddStagedTo(counter.map, counter.countedAmounts, counter.ShouldCount);

    // Postfix on RecipeWorkerCounter.CountProducts. When the bill reads the resource readout, the postfix above has already
    // counted staged stacks; when it counts a particular stockpile, staged stacks aren't in it. Otherwise vanilla counts
    // things on the map one by one, and the staged ones that meet the bill's limits are added.
    public static int AddStagedProducts(
        RecipeWorkerCounter worker,
        Bill_Production bill,
        int count
    )
    {
        if (worker?.recipe?.products.NullOrEmpty() != false)
        {
            return count;
        }

        return AddStagedProducts(worker, bill, worker.recipe.products[0].thingDef, count);
    }

    // The same for any product def, which Better Workbench Management's output filter counts beside the recipe's own.
    // Counted with vanilla's own CountValidThings, as it counts what storage containers hold.
    public static int AddStagedProducts(
        RecipeWorkerCounter worker,
        Bill_Production bill,
        ThingDef product,
        int count
    )
    {
        if (bill?.Map == null || product == null || bill.GetIncludeSlotGroup() != null || ReadsResourceCounter(bill, product))
        {
            return count;
        }

        var benches = StagingTracker.For(bill.Map)?.Benches;
        if (benches == null)
        {
            return count;
        }

        for (var i = 0; i < benches.Count; i++)
        {
            count += worker.CountValidThings(benches[i].Staged, bill, product);
        }

        return count;
    }

    // Vanilla's condition in CountProducts for reading the resource readout instead of counting things
    private static bool ReadsResourceCounter(
        Bill_Production bill,
        ThingDef product
    ) => product.CountAsResource
         && !bill.includeEquipped
         && (bill.includeTainted || !product.IsApparel || !product.apparel.careIfWornByCorpse)
         && bill.hpRange.min == 0f
         && bill.hpRange.max == 1f
         && bill.qualityRange.min == QualityCategory.Awful
         && bill.qualityRange.max == QualityCategory.Legendary
         && !bill.limitToAllowedStuff;
}
