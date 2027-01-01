using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace Ordo.BillThings;

public readonly struct MissingIngredient(IngredientCount ingredient, ThingDef onlyDef, float needed, float have, int elsewhere)
{
    public readonly IngredientCount Ingredient = ingredient;
    // The one thing that would do, or null when several would
    public readonly ThingDef OnlyDef = onlyDef;
    public readonly float Needed = needed;
    // On the bench's own level
    public readonly float Have = have;
    // Of everything that would do, on the base's other levels
    public readonly int Elsewhere = elsewhere;
}

// What's lying on a map and its other MultiFloors levels, or in shelves that hold things inside, for colonists to use:
// not forbidden and not under fog. Listed again every couple of seconds while the tab is open, so a frame's rows and
// cards share one pass over the map.
public class Stock
{
    private const float MaxAge = 2f;

    private static Stock current;

    private readonly Map map;
    private readonly float time = Time.realtimeSinceStartup;
    private readonly Dictionary<ThingDef, List<Thing>> things = new();
    private readonly Dictionary<ThingDef, int> counts = new();

    public static Stock Of(
        Map map
    )
    {
        if (current == null || current.map != map || Time.realtimeSinceStartup - current.time > MaxAge)
            current = new Stock(map);
        return current;
    }

    // For tests, which change the map within one frame
    public static void Forget() => current = null;

    private Stock(
        Map map
    )
    {
        this.map = map;
        var held = new List<Thing>();
        foreach (var level in MultiFloorsStack.WithLevels(map))
        {
            foreach (var thing in level.listerThings.ThingsInGroup(ThingRequestGroup.HaulableEver))
            {
                if (thing.Spawned && !thing.IsForbidden(Faction.OfPlayer) && !thing.Position.Fogged(level))
                    Add(thing);
            }

            foreach (var source in level.haulDestinationManager.AllHaulSourcesListForReading)
            {
                if (!source.HaulSourceEnabled || source is not Thing { Spawned: true } building || building.IsForbidden(Faction.OfPlayer))
                    continue;
                ThingOwnerUtility.GetAllThingsRecursively(source, held);
                foreach (var thing in held)
                {
                    if (!thing.IsForbidden(Faction.OfPlayer))
                        Add(thing);
                }
            }
        }
    }

    private void Add(
        Thing thing
    )
    {
        if (!things.TryGetValue(thing.def, out var list))
            things[thing.def] = list = new List<Thing>();
        list.Add(thing);
        // A crated building counts as the building
        var inner = thing.GetInnerIfMinified();
        counts[inner.def] = counts.GetValueOrDefault(inner.def) + (inner == thing ? thing.stackCount : thing.stackCount * inner.stackCount);
    }

    public int Count(
        ThingDef def
    ) => counts.GetValueOrDefault(def);

    public bool HasAny(
        ThingFilter filter
    ) => things.Any(pair => filter.Allows(pair.Key) && pair.Value.Any(thing => !thing.Destroyed));

    // The recipe's ingredients there isn't enough of, by the rules of WorkGiver_DoBill.TryFindBestBillIngredientsInSet.
    // Without a bill, by what a new bill for the recipe would allow. Paths and reservations aren't looked at.
    // Only the bench's own level counts: a worker looks for ingredients nowhere else, and MultiFloors brings them from
    // another level only to a bench set to listen to it.
    public List<MissingIngredient> Missing(
        RecipeDef recipe,
        Bill bill,
        Building_WorkTable bench
    )
    {
        var missing = new List<MissingIngredient>();
        var used = new Dictionary<ThingDef, float>();
        foreach (var ingredient in recipe.ingredients)
        {
            var found = false;
            var best = 0f;
            var mixed = 0f;
            var elsewhere = 0;
            foreach (var (def, list) in things)
            {
                if (!ingredient.filter.Allows(def))
                    continue;
                var available = -used.GetValueOrDefault(def);
                foreach (var thing in list)
                {
                    if (!Usable(thing, ingredient, recipe, bill, bench))
                        continue;
                    if (thing.MapHeld == bench.Map)
                        available += thing.stackCount;
                    else
                        elsewhere += thing.stackCount;
                }

                if (available <= 0f)
                    continue;
                best = Mathf.Max(best, available);
                if (recipe.allowMixingIngredients)
                {
                    var value = recipe.IngredientValueGetter.ValuePerUnitOf(def);
                    if (value <= 0f)
                        continue;
                    var take = Mathf.Min(available, Mathf.Ceil((ingredient.GetBaseCount() - mixed) / value));
                    mixed += take * value;
                    used[def] = used.GetValueOrDefault(def) + take;
                    found = mixed >= ingredient.GetBaseCount() - 0.0001f;
                }
                else
                {
                    var required = ingredient.CountRequiredOfFor(def, recipe, bill);
                    found = recipe.ignoreIngredientCountTakeEntireStacks || available >= required;
                    if (found)
                        used[def] = used.GetValueOrDefault(def) + required;
                }

                if (found)
                    break;
            }

            if (!found)
            {
                var only = OnlyDef(ingredient, recipe, bill);
                var needed = only == null ? ingredient.CountFor(recipe) : ingredient.CountRequiredOfFor(only, recipe, bill);
                missing.Add(new MissingIngredient(ingredient, only, needed, best, elsewhere));
            }
        }

        return missing;
    }

    private bool Usable(
        Thing thing,
        IngredientCount ingredient,
        RecipeDef recipe,
        Bill bill,
        Building_WorkTable bench
    )
    {
        if (thing.Destroyed || !ingredient.filter.Allows(thing))
            return false;
        if (!ingredient.IsFixedIngredient)
        {
            var allowed = bill != null ? bill.ingredientFilter : recipe.defaultIngredientFilter;
            if (!recipe.fixedIngredientFilter.Allows(thing) || allowed != null && !allowed.Allows(thing))
                return false;
        }

        // Only this level has a distance; 999 is no limit
        return bill == null || bill.ingredientSearchRadius >= 999f || thing.MapHeld != bench.Map
               || (thing.PositionHeld - bench.Position).LengthHorizontalSquared < bill.ingredientSearchRadius * bill.ingredientSearchRadius;
    }

    private static ThingDef OnlyDef(
        IngredientCount ingredient,
        RecipeDef recipe,
        Bill bill
    )
    {
        if (ingredient.IsFixedIngredient)
            return ingredient.FixedIngredient;
        var allowed = bill != null ? bill.ingredientFilter : recipe.defaultIngredientFilter;
        ThingDef only = null;
        foreach (var def in ingredient.filter.AllowedThingDefs)
        {
            if (!recipe.fixedIngredientFilter.Allows(def) || allowed != null && !allowed.Allows(def))
                continue;
            if (only != null)
                return null;
            only = def;
        }

        return only;
    }
}
