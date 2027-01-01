using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace Ordo.BillThings;

// What kind of thing a recipe makes, as a path of categories: apparel by its outer layer, weapons by how they fight,
// body parts by where they go. Anything else keeps the game's own categories.
// The kinds the game has no category for are ThingCategoryDefs made here and kept out of the DefDatabase, because Nice
// Bill Tab's tree takes nothing else. One of each is made, as the tree remembers what's collapsed by the def.
public static class RecipeTypes
{
    // Up to these ranges; a short bow reaches 23, an assault rifle 31, a sniper rifle 45
    private const float ShortRange = 26f;
    private const float MediumRange = 36f;

    private static readonly Dictionary<string, ThingCategoryDef> made = new();
    private static readonly Dictionary<ThingCategoryDef, int> orders = new();
    private static readonly Dictionary<RecipeDef, List<ThingCategoryDef>> paths = new();
    private static Dictionary<ThingDef, HashSet<BodyPartDef>> partsOf;

    // Outermost first; empty for a recipe that makes nothing, or something without a category
    public static List<ThingCategoryDef> PathOf(
        RecipeDef recipe
    ) => paths.TryGetValue(recipe, out var path) ? path : paths[recipe] = Find(recipe.products is { Count: > 0 } ? recipe.products[0].thingDef : null);

    // Made kinds in their own order, before the game's categories
    public static int Order(
        ThingCategoryDef category
    ) => orders.GetValueOrDefault(category, int.MaxValue);

    // "Apparel: outer" for a made kind, which says little alone
    public static string Label(
        List<ThingCategoryDef> path
    )
    {
        var last = path[path.Count - 1];
        return orders.ContainsKey(last) && path.Count > 1 ? path[path.Count - 2].LabelCap + ": " + last.label.UncapitalizeFirst() : last.LabelCap.ToString();
    }

    private static List<ThingCategoryDef> Find(
        ThingDef product
    )
    {
        if (product == null)
            return [];
        if (product.IsApparel && product.apparel.layers.Count > 0)
        {
            var layer = product.apparel.LastLayer;
            return [ThingCategoryDefOf.Apparel, Kind("Layer_" + layer.defName, layer.label, 1000 - layer.drawOrder)];
        }

        if (product.IsWeapon && !product.IsIngestible && !product.IsStuff)
            return [ThingCategoryDefOf.Weapons, WeaponKind(product)];
        if (product.isTechHediff)
            return [ThingCategoryDefOf.BodyParts, PartKind(product)];
        var deepest = product.thingCategories?.OrderByDescending(category => category.Parents.Count()).FirstOrDefault();
        if (deepest == null)
            return [];
        var path = deepest.Parents.Where(parent => parent != ThingCategoryDefOf.Root).Reverse().ToList();
        path.Add(deepest);
        return path;
    }

    private static ThingCategoryDef WeaponKind(
        ThingDef weapon
    )
    {
        if (weapon.IsMeleeWeapon)
        {
            var strongest = weapon.tools?.MaxByWithFallback(tool => tool.power);
            var blunt = strongest?.capacities.All(capacity => capacity.defName is "Blunt" or "Poke") ?? false;
            return blunt ? Kind("Blunt", 2001) : Kind("Sharp", 2000);
        }

        var verb = weapon.Verbs.FirstOrDefault(verb => verb.isPrimary) ?? weapon.Verbs.FirstOrDefault();
        if (verb == null)
            return Kind("Short", 2002);
        if (verb.defaultProjectile?.projectile is { explosionRadius: > 0f })
            return Kind("Thrown", 2005);
        return verb.range <= ShortRange ? Kind("Short", 2002) : verb.range <= MediumRange ? Kind("Medium", 2003) : Kind("Long", 2004);
    }

    // By the parts of a human that surgery puts it on
    private static ThingCategoryDef PartKind(
        ThingDef part
    )
    {
        partsOf ??= PartsByThing();
        var regions = partsOf.TryGetValue(part, out var parts) ? parts.Select(Region).Where(region => region != null).Distinct().ToList() : [];
        return regions.Count != 1 ? Kind("OtherParts", 3004) : regions[0] switch
        {
            "Head" => Kind("Head", 3000),
            "Torso" => Kind("Torso", 3001),
            "Arms" => Kind("Arms", 3002),
            _ => Kind("Legs", 3003),
        };
    }

    private static Dictionary<ThingDef, HashSet<BodyPartDef>> PartsByThing()
    {
        var result = new Dictionary<ThingDef, HashSet<BodyPartDef>>();
        foreach (var surgery in DefDatabase<RecipeDef>.AllDefs.Where(recipe => recipe.IsSurgery && !recipe.appliedOnFixedBodyParts.NullOrEmpty()))
        {
            foreach (var ingredient in surgery.ingredients.Where(ingredient => ingredient.IsFixedIngredient && ingredient.FixedIngredient.isTechHediff))
            {
                if (!result.TryGetValue(ingredient.FixedIngredient, out var parts))
                    result[ingredient.FixedIngredient] = parts = new HashSet<BodyPartDef>();
                parts.AddRange(surgery.appliedOnFixedBodyParts);
            }
        }

        return result;
    }

    // Null for a part humans don't have
    private static string Region(
        BodyPartDef part
    )
    {
        for (var record = BodyDefOf.Human.AllParts.FirstOrDefault(record => record.def == part); record != null; record = record.parent)
        {
            switch (record.def.defName)
            {
                case "Neck" or "Head": return "Head";
                case "Shoulder" or "Arm": return "Arms";
                case "Leg" or "Pelvis": return "Legs";
            }

            if (record.parent == null)
                return "Torso";
        }

        return null;
    }

    private static ThingCategoryDef Kind(
        string key,
        int order
    ) => Kind(key, ("Ordo_BillThings_Type_" + key).Translate(), order);

    private static ThingCategoryDef Kind(
        string key,
        string label,
        int order
    )
    {
        if (made.TryGetValue(key, out var category))
            return category;
        category = new ThingCategoryDef { defName = "Ordo_BillThings_" + key, label = label };
        orders[category] = order;
        return made[key] = category;
    }
}
