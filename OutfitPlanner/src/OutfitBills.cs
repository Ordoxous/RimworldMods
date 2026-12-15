using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace Ordo.OutfitPlanner;

// Turns an outfit into production bills: one per item, at the item's recipe, with its repeat mode and count, and
// limited to its material when one is chosen.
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

        var stuff = item.Stuff;
        if (stuff != null && recipe.fixedIngredientFilter?.Allows(stuff) != false)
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

        return bill;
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

        return added;
    }
}
