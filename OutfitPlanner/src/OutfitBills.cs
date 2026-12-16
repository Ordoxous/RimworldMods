using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace Ordo.OutfitPlanner;

// Turns an outfit into production bills: one per item, at the item's recipe, with its repeat mode and count, what
// counts towards that count, and limited to its material and quality when they're chosen.
public static class OutfitBills
{
    public static Bill_Production Make(
        OutfitItem item
    ) => Make(item, item.Recipe);

    // With the recipe passed in, for the scenarios' made-up recipes
    public static Bill_Production Make(
        OutfitItem item,
        RecipeDef recipe
    )
    {
        if (recipe == null || recipe.MakeNewBill() is not Bill_Production bill)
        {
            return null;
        }

        Apply(item, bill);
        return bill;
    }

    // Sets a bill to match an item: a new one, or one already on a bench when the outfit's bills are updated
    public static void Apply(
        OutfitItem item,
        Bill_Production bill
    )
    {
        var recipe = bill.recipe;
        var mode = item.RepeatMode;
        bill.repeatMode = mode;
        if (mode == BillRepeatModeDefOf.RepeatCount)
        {
            bill.repeatCount = item.count;
        }
        else
        {
            bill.targetCount = item.count;
        }

        // What counts towards X. Vanilla bills don't count worn apparel unless asked, and Everybody Gets One only counts
        // it when they do, so without this "one per person" makes a spare for everyone already dressed.
        bill.includeEquipped = item.countWorn;
        bill.hpRange = new FloatRange(item.minHp, 1f);
        bill.qualityRange = new QualityRange(item.minQuality, QualityCategory.Legendary);

        bill.ingredientFilter.CopyAllowancesFrom(recipe.defaultIngredientFilter ?? recipe.fixedIngredientFilter);
        var stuff = item.Stuff;
        var narrowed = stuff != null && recipe.fixedIngredientFilter?.Allows(stuff) != false;
        if (narrowed)
        {
            // Only the ingredient the material comes from is narrowed. Fixed extras keep every def they name, even
            // one that's stuff too, such as the steel some modded recipes add on top of the cloth.
            var fixedExtras = recipe.ingredients.Where(i => i.IsFixedIngredient).Select(i => i.FixedIngredient).ToHashSet();
            foreach (var ingredient in recipe.ingredients.Where(i => !i.IsFixedIngredient && i.filter.Allows(stuff)))
            {
                foreach (var def in ingredient.filter.AllowedThingDefs)
                {
                    if (def != stuff && !fixedExtras.Contains(def))
                    {
                        bill.ingredientFilter.SetAllow(def, false);
                    }
                }
            }

            bill.ingredientFilter.SetAllow(stuff, true);
        }

        // Count only pieces of the chosen material, or cloth shirts in stock would satisfy a devilstrand shirt bill
        bill.limitToAllowedStuff = narrowed;
    }

    public static List<Bill_Production> MakeAll(
        Outfit outfit
    ) => outfit.UsableItems.Select(Make).Where(b => b != null).ToList();

    // The bench def that can make the most of the outfit: the icon of its exported template
    public static ThingDef MainBench(
        Outfit outfit
    ) => outfit.UsableItems
        .Select(i => i.Recipe?.AllRecipeUsers.FirstOrDefault())
        .Where(b => b != null)
        .GroupBy(b => b)
        .OrderByDescending(g => g.Count())
        .Select(g => g.Key)
        .FirstOrDefault();

    public static bool CanMake(
        Building_WorkTable bench,
        RecipeDef recipe
    ) => recipe != null && bench.def.AllRecipes.Contains(recipe) && recipe.AvailableNow && recipe.AvailableOnNow(bench);

    // The items a bench can make whose recipe has no bill there yet
    public static List<OutfitItem> MissingAt(
        Outfit outfit,
        Building_WorkTable bench
    ) => outfit.UsableItems
        .Where(i => CanMake(bench, i.Recipe) && bench.BillStack.Bills.All(b => b.recipe != i.Recipe))
        .ToList();

    // Adds a bill for each item the bench can make and has no bill for, and returns how many it added
    public static int AddTo(
        Outfit outfit,
        Building_WorkTable bench
    )
    {
        var added = 0;
        foreach (var item in MissingAt(outfit, bench))
        {
            if (Make(item) is { } bill)
            {
                bench.BillStack.AddBill(bill);
                added++;
            }
        }

        RememberRecipes(outfit);
        return added;
    }

    // Notes the outfit's current recipes, the ones its bills on benches are for
    public static void RememberRecipes(
        Outfit outfit
    )
    {
        outfit.billRecipes = outfit.UsableItems.Select(i => i.Recipe.defName).Distinct().ToList();
    }

    // Every production bill on the benches of the map and its other levels, by recipe
    public static Dictionary<RecipeDef, List<(Building_WorkTable bench, Bill_Production bill)>> BillsOnMap(
        Map map
    )
    {
        var bills = new Dictionary<RecipeDef, List<(Building_WorkTable, Bill_Production)>>();
        foreach (var bench in MultiFloorsLevels.WithLevels(map).SelectMany(m => m.listerBuildings.allBuildingsColonist).OfType<Building_WorkTable>())
        {
            foreach (var bill in bench.BillStack.Bills.OfType<Bill_Production>())
            {
                if (!bills.TryGetValue(bill.recipe, out var list))
                {
                    bills[bill.recipe] = list = new List<(Building_WorkTable, Bill_Production)>();
                }

                list.Add((bench, bill));
            }
        }

        return bills;
    }

    // What updating the outfit's bills would do: the bills to set to match an item, and the bills of items since taken
    // out (recipes it put on benches before that neither it nor another outfit has now)
    public static (List<(OutfitItem item, Bill_Production bill)> update, List<(Building_WorkTable bench, Bill_Production bill)> remove) PlanUpdate(
        Outfit outfit,
        IEnumerable<Outfit> all,
        Map map
    )
    {
        var onMap = BillsOnMap(map);
        var update = new List<(OutfitItem, Bill_Production)>();
        foreach (var item in outfit.UsableItems)
        {
            if (onMap.TryGetValue(item.Recipe, out var bills))
            {
                update.AddRange(bills.Select(b => (item, b.bill)));
            }
        }

        var current = outfit.UsableItems.Select(i => i.Recipe.defName).ToHashSet();
        var others = all.Where(o => o != outfit).SelectMany(o => o.UsableItems).Select(i => i.Recipe.defName).ToHashSet();
        var remove = new List<(Building_WorkTable, Bill_Production)>();
        foreach (var name in outfit.billRecipes.Where(r => !current.Contains(r) && !others.Contains(r)))
        {
            var recipe = DefDatabase<RecipeDef>.GetNamedSilentFail(name);
            if (recipe != null && onMap.TryGetValue(recipe, out var bills))
            {
                remove.AddRange(bills);
            }
        }

        return (update, remove);
    }

    public static void Update(
        Outfit outfit,
        List<(OutfitItem item, Bill_Production bill)> update,
        List<(Building_WorkTable bench, Bill_Production bill)> remove
    )
    {
        foreach (var (item, bill) in update)
        {
            Apply(item, bill);
        }

        foreach (var (bench, bill) in remove)
        {
            bench.BillStack.Delete(bill);
        }

        RememberRecipes(outfit);
    }
}
