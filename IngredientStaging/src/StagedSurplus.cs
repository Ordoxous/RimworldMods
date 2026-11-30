using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace Ordo.IngredientStaging;

/// <summary>
/// How a bench's staged things divide among its staged bill's ingredients: what the bench keeps, what it drops, and how
/// far along each ingredient is. Unlike vanilla's choice, which only takes an ingredient it can fill completely, this
/// keeps a part batch: a bench halfway through its deliveries holds 30 of 60 cloth, which the bill will use once the rest
/// arrives.
/// </summary>
public static class StagedSurplus
{
    private static readonly Dictionary<Thing, int> Kept = new();

    // One ingredient's progress, for the inspect line: "40/60 cloth"
    private static string Line(
        int have,
        int need,
        string label
    ) => $"{have}/{need} {label}";

    /// <summary>
    /// Fills surplus with each staged thing the bill can't use and how many of it, for the bench to drop. With no bill,
    /// everything is surplus. A thing is kept when the bill's filters allow it (which covers a changed filter, hit points
    /// and rot) for an ingredient that still needs it, up to one batch. For an ingredient that can't mix kinds, once one
    /// kind fills it the other kinds are surplus (30 cloth beside 60 leather); while none fills it, every kind is kept, so
    /// whichever the deliveries complete wins.
    /// </summary>
    public static void Find(
        Bill bill,
        ThingOwner<Thing> staged,
        List<ThingCount> surplus
    )
    {
        surplus.Clear();
        Allocate(bill, staged, null);
        foreach (var thing in staged)
        {
            var unkept = Unkept(thing);
            if (unkept > 0)
            {
                surplus.Add(new ThingCount(thing, unkept));
            }
        }
    }

    /// <summary>
    /// Each of the bill's ingredients with how much of it is staged and how much a batch needs, divided as Find divides
    /// them. For an ingredient that can't mix kinds, the kind counted is the one that fills it, or else the one furthest
    /// along; with none staged, the need is for the first kind the bill allows.
    /// </summary>
    public static void Progress(
        Bill bill,
        ThingOwner<Thing> staged,
        List<string> progress
    )
    {
        progress.Clear();
        Allocate(bill, staged, progress);
    }

    private static void Allocate(
        Bill bill,
        ThingOwner<Thing> staged,
        List<string> progress
    )
    {
        Kept.Clear();
        if (bill?.recipe == null)
        {
            return;
        }

        foreach (var ingredient in bill.recipe.ingredients)
        {
            var result = bill.recipe.allowMixingIngredients
                ? KeepMixed(bill, ingredient, staged)
                : KeepOneKind(bill, ingredient, staged);
            progress?.Add(result);
        }
    }

    private static int Unkept(
        Thing thing
    ) => thing.stackCount - (Kept.TryGetValue(thing, out var kept) ? kept : 0);

    private static void Keep(
        Thing thing,
        int count
    ) => Kept[thing] = (Kept.TryGetValue(thing, out var kept) ? kept : 0) + count;

    // What vanilla's choice would accept for this ingredient: its own filter, and the bill's filter unless it's fixed
    private static bool Fits(
        Bill bill,
        IngredientCount ingredient,
        Thing thing
    ) => ingredient.filter.Allows(thing)
         && (ingredient.IsFixedIngredient || bill.ingredientFilter.Allows(thing))
         && bill.IsFixedOrAllowedIngredient(thing);

    private static string KeepOneKind(
        Bill bill,
        IngredientCount ingredient,
        ThingOwner<Thing> staged
    )
    {
        var kinds = staged.Where(thing => Unkept(thing) > 0 && Fits(bill, ingredient, thing))
            .GroupBy(thing => thing.def)
            .Select(group => (Def: group.Key, Things: group.ToList(), Count: group.Sum(Unkept),
                Needed: ingredient.CountRequiredOfFor(group.Key, bill.recipe, bill)))
            .ToList();
        if (kinds.Count == 0)
        {
            var first = FirstAllowedKind(bill, ingredient);
            return Line(
                0,
                first == null ? Mathf.CeilToInt(ingredient.GetBaseCount()) : ingredient.CountRequiredOfFor(first, bill.recipe, bill),
                first?.label ?? ingredient.filter.Summary);
        }

        var complete = kinds.FirstOrDefault(kind => kind.Count >= kind.Needed);
        var furthest = complete.Def != null ? complete : kinds.OrderByDescending(kind => (float)kind.Count / kind.Needed).First();
        IEnumerable<(ThingDef Def, List<Thing> Things, int Count, int Needed)> keep = complete.Def != null ? new[] { complete } : kinds;
        foreach (var kind in keep)
        {
            var needed = kind.Needed;
            foreach (var thing in kind.Things)
            {
                var count = Mathf.Min(needed, Unkept(thing));
                if (count <= 0)
                {
                    break;
                }

                Keep(thing, count);
                needed -= count;
            }
        }

        return Line(Mathf.Min(furthest.Count, furthest.Needed), furthest.Needed, furthest.Def.label);
    }

    // The kind a crafter would most likely use when nothing is staged yet: the fixed ingredient, or the first the bill allows
    private static ThingDef FirstAllowedKind(
        Bill bill,
        IngredientCount ingredient
    )
    {
        if (ingredient.IsFixedIngredient)
        {
            return ingredient.FixedIngredient;
        }

        return ingredient.filter.AllowedThingDefs.FirstOrDefault(def => bill.ingredientFilter.Allows(def) && bill.IsFixedOrAllowedIngredient(def));
    }

    // Mixing recipes count value rather than items, so progress is in the ingredient's own units
    private static string KeepMixed(
        Bill bill,
        IngredientCount ingredient,
        ThingOwner<Thing> staged
    )
    {
        var total = ingredient.GetBaseCount();
        var needed = total;
        foreach (var thing in staged)
        {
            if (needed <= 0.0001f)
            {
                break;
            }

            if (Unkept(thing) <= 0 || !Fits(bill, ingredient, thing))
            {
                continue;
            }

            var perUnit = bill.recipe.IngredientValueGetter.ValuePerUnitOf(thing.def);
            if (perUnit <= 0f)
            {
                continue;
            }

            var count = Mathf.Min(Unkept(thing), Mathf.CeilToInt(needed / perUnit));
            Keep(thing, count);
            needed -= count * perUnit;
        }

        return Line(Mathf.RoundToInt(Mathf.Min(total, total - needed)), Mathf.RoundToInt(total), ingredient.filter.Summary);
    }
}
