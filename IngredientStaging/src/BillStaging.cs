using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using RimWorld;
using UnityEngine;
using Verse;

namespace Ordo.IngredientStaging;

/// <summary>
/// The per-bill "Pre-stage ingredients" flag, and which bills may have it. The flag lives beside the bill rather than in a
/// table keyed by bill, so it's saved inside the bill's own XML (a save without the mod just ignores the node), goes
/// wherever vanilla copies a bill through Bill.Clone, and is never left pointing at a deleted bill.
/// </summary>
public static class BillStaging
{
    private sealed class Flag
    {
        public bool PreStage;
    }

    private static readonly ConditionalWeakTable<Bill, Flag> Flags = new();

    // Why a recipe can't be staged, or null if it can, by recipe: it depends only on the recipe's ingredients
    private static readonly Dictionary<RecipeDef, string> RecipeReasons = new();

    public static bool IsFlagged(
        Bill bill
    ) => bill != null && Flags.TryGetValue(bill, out var flag) && flag.PreStage;

    public static void SetFlagged(
        Bill bill,
        bool preStage
    )
    {
        Flags.GetOrCreateValue(bill).PreStage = preStage;
        if (bill.billStack?.billGiver is Thing bench)
        {
            CompIngredientStaging.For(bench)?.RefreshStagedBill();
        }
    }

    // A flagged bill that can still be staged, worked and isn't suspended: what a bench stages for
    public static bool WantsStaging(
        Bill bill
    ) => IsFlagged(bill) && !bill.suspended && !bill.DeletedOrDereferenced && CanStage(bill, out _);

    /// <summary>
    /// Whether the bill could be flagged: a production bill at a bench with the staging comp, for a recipe whose every
    /// ingredient is counted in whole items. Staging holds exactly one batch, which only means something when the
    /// batch is a plain count of each thing; nutrition-measured recipes, such as cooking, take whatever mix of stacks adds up.
    /// </summary>
    public static bool CanStage(
        Bill bill,
        out string reason
    )
    {
        if (bill is not Bill_Production || bill is Bill_Autonomous)
        {
            reason = "Ordo_IngredientStaging_NotProduction".Translate();
            return false;
        }

        if (bill.billStack?.billGiver is not Thing bench || CompIngredientStaging.For(bench) == null)
        {
            reason = "Ordo_IngredientStaging_NoStagingBench".Translate();
            return false;
        }

        reason = ReasonFor(bill.recipe);
        return reason == null;
    }

    private static string ReasonFor(
        RecipeDef recipe
    )
    {
        if (RecipeReasons.TryGetValue(recipe, out var cached))
        {
            return cached;
        }

        string reason = null;
        if (recipe.ingredients.NullOrEmpty())
        {
            reason = "Ordo_IngredientStaging_NoIngredients".Translate();
        }
        else if (recipe.IngredientValueGetter is not IngredientValueGetter_Volume)
        {
            reason = "Ordo_IngredientStaging_NotCounted".Translate();
        }
        else if (recipe.ingredients.Any(ingredient => !CountsWholeItems(ingredient, recipe)))
        {
            reason = "Ordo_IngredientStaging_NotWholeItems".Translate();
        }

        RecipeReasons[recipe] = reason;
        return reason;
    }

    // Every thing the ingredient allows comes to a whole number of items: 25 silver for 2.5 volume, but not 1.5 of something
    private static bool CountsWholeItems(
        IngredientCount ingredient,
        RecipeDef recipe
    )
    {
        var count = ingredient.GetBaseCount();
        foreach (var def in ingredient.filter.AllowedThingDefs)
        {
            if (recipe.fixedIngredientFilter != null && !recipe.fixedIngredientFilter.Allows(def))
            {
                continue;
            }

            var perUnit = recipe.IngredientValueGetter.ValuePerUnitOf(def);
            if (perUnit <= 0f)
            {
                return false;
            }

            var items = count / perUnit;
            if (Mathf.Abs(items - Mathf.Round(items)) > 0.001f)
            {
                return false;
            }
        }

        return true;
    }

    // From a postfix on Bill.ExposeData, so the flag is saved inside the bill
    public static void ExposeFlag(
        Bill bill
    )
    {
        var preStage = IsFlagged(bill);
        Scribe_Values.Look(ref preStage, "ordo_preStageIngredients");
        if (Scribe.mode == LoadSaveMode.LoadingVars && preStage)
        {
            Flags.GetOrCreateValue(bill).PreStage = true;
        }
    }

    // From a postfix on Bill.Clone, which vanilla's bill copy and paste and "copy all bills" both go through
    public static void CopyFlag(
        Bill from,
        Bill to
    )
    {
        if (IsFlagged(from) && to != null)
        {
            Flags.GetOrCreateValue(to).PreStage = true;
        }
    }
}
