using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace Ordo.OutfitPlanner;

// The apparel the colony can make, and how pieces of it share the body. Clashes are vanilla's own rule
// (ApparelUtility.CanWearTogether on the human body): two pieces clash when they share a layer and either covers a
// body part group the other's parts touch. Belt-layer items (packs, shield belts, utility slots) are apparel like any
// other, so they're planned the same way.
public static class ApparelCatalog
{
    private static Dictionary<ThingDef, List<RecipeDef>> recipesByThing;
    private static readonly Dictionary<ThingDef, BodyPartGroupDef[]> InterferingCache = new();

    // Looked up by name, not through BodyDefOf: after a def hot reload BodyDefOf.Human is still the old def, whose
    // parts belong to the old body part groups, so no reloaded apparel would cover anything
    private static BodyDef body;
    public static BodyDef Body => body ??= DefDatabase<BodyDef>.GetNamed("Human");

    // Every apparel a recipe makes that a human can wear, with its recipes. Built once: recipes don't change after
    // startup, except by a def hot reload, which calls Reset (see OutfitPlannerStartup).
    public static Dictionary<ThingDef, List<RecipeDef>> RecipesByThing
    {
        get
        {
            if (recipesByThing != null)
            {
                return recipesByThing;
            }

            recipesByThing = new Dictionary<ThingDef, List<RecipeDef>>();
            foreach (var recipe in DefDatabase<RecipeDef>.AllDefsListForReading)
            {
                var thing = Produces(recipe);
                if (thing?.apparel == null || recipe.AllRecipeUsers.EnumerableNullOrEmpty() || !HumanCanWear(thing))
                {
                    continue;
                }

                if (!recipesByThing.TryGetValue(thing, out var list))
                {
                    recipesByThing[thing] = list = new List<RecipeDef>();
                }

                list.Add(recipe);
            }

            return recipesByThing;
        }
    }

    // Apparel for other bodies, such as Animal Apparel's armor, covers no part of the human body. Animal Apparel also
    // tags pieces only animals or named races may wear.
    private static bool HumanCanWear(
        ThingDef thing
    )
    {
        if (thing.apparel.layers.NullOrEmpty() || thing.apparel.GetInterferingBodyPartGroups(Body).Length == 0)
        {
            return false;
        }

        var tags = thing.apparel.tags;
        return tags == null || !tags.Any(t => t == "AnimalOnly" || t.StartsWith("defName"));
    }

    // What a recipe makes, when it makes one kind of thing. Not ProducedThingDef, which wants exactly one product: a
    // def hot reload regenerates implied recipes with their product listed twice.
    public static ThingDef Produces(
        RecipeDef recipe
    )
    {
        var products = recipe.products;
        if (products.NullOrEmpty())
        {
            return null;
        }

        var thing = products[0].thingDef;
        for (var i = 1; i < products.Count; i++)
        {
            if (products[i].thingDef != thing)
            {
                return null;
            }
        }

        return thing;
    }

    public static void Reset()
    {
        recipesByThing = null;
        body = null;
        InterferingCache.Clear();
    }

    public static bool Researched(
        ThingDef thing
    ) => RecipesByThing.TryGetValue(thing, out var recipes) && recipes.Any(r => r.AvailableNow);

    public static bool FitsStage(
        ThingDef thing,
        bool forChildren
    )
    {
        var filter = thing.apparel.developmentalStageFilter;
        return forChildren ? filter.Has(DevelopmentalStage.Child) : filter.Has(DevelopmentalStage.Adult);
    }

    // The apparel listed for picking, sorted by label
    public static List<ThingDef> Craftable(
        bool forChildren,
        bool includeUnresearched
    ) => RecipesByThing.Keys
        .Where(t => FitsStage(t, forChildren) && (includeUnresearched || Researched(t)))
        .OrderBy(t => t.label)
        .ToList();

    // A researched recipe at a bench that's on the current map, else any researched recipe, else any
    public static RecipeDef DefaultRecipe(
        ThingDef thing
    )
    {
        if (thing == null || !RecipesByThing.TryGetValue(thing, out var recipes))
        {
            return null;
        }

        var map = Find.CurrentMap;
        return recipes.FirstOrDefault(r => r.AvailableNow && map != null && r.AllRecipeUsers.Any(u => map.listerThings.ThingsOfDef(u).Any()))
            ?? recipes.FirstOrDefault(r => r.AvailableNow)
            ?? recipes.FirstOrDefault();
    }

    public static IReadOnlyList<RecipeDef> RecipesFor(
        ThingDef thing
    ) => thing != null && RecipesByThing.TryGetValue(thing, out var recipes) ? recipes : new List<RecipeDef>();

    // Every body part group any part the apparel covers belongs to: a full helmet covers the head, which is in the
    // upper head group too, so it fills both rows of the grid.
    public static BodyPartGroupDef[] Interfering(
        ThingDef thing
    )
    {
        if (!InterferingCache.TryGetValue(thing, out var groups))
        {
            InterferingCache[thing] = groups = thing.apparel.GetInterferingBodyPartGroups(Body);
        }

        return groups;
    }

    public static bool Clash(
        ThingDef a,
        ThingDef b
    ) => a != b && !ApparelUtility.CanWearTogether(a, b, Body);

    // The outfit's items that couldn't be worn with thing
    public static List<OutfitItem> ClashesWith(
        Outfit outfit,
        ThingDef thing
    ) => outfit.WearableItems.Where(i => Clash(i.Thing, thing)).ToList();

    public static bool Covers(
        ThingDef thing,
        BodyPartGroupDef group,
        ApparelLayerDef layer
    ) => thing.apparel.layers.Contains(layer) && Interfering(thing).Contains(group);

    // The grid's columns: layers some listed apparel uses, from skin outwards
    public static List<ApparelLayerDef> Layers(
        IEnumerable<ThingDef> things
    ) => things.SelectMany(t => t.apparel.layers).Distinct().OrderBy(l => l.drawOrder).ToList();

    // The grid's rows: body part groups some listed apparel names, top of the body first. Only named ones, as
    // Interfering also brings in groups such as LeftHand and MiddleFingers that no apparel is made for.
    public static List<BodyPartGroupDef> Groups(
        IEnumerable<ThingDef> things
    ) => things.SelectMany(t => t.apparel.bodyPartGroups).Distinct().OrderByDescending(g => g.listOrder).ToList();

    // The materials a recipe can use for thing
    public static List<ThingDef> Stuffs(
        ThingDef thing,
        RecipeDef recipe
    )
    {
        if (!thing.MadeFromStuff)
        {
            return new List<ThingDef>();
        }

        return GenStuff.AllowedStuffsFor(thing)
            .Where(s => recipe == null || recipe.fixedIngredientFilter == null || recipe.fixedIngredientFilter.Allows(s))
            .OrderBy(s => s.label)
            .ToList();
    }

    public static string LayersLabel(
        ThingDef thing
    ) => thing.apparel.layers.Select(l => l.label).ToCommaList().CapitalizeFirst();

    // The first bench a recipe is made at, and how many more share it (the hand and electric tailoring benches share
    // their recipes)
    public static string BenchLabel(
        RecipeDef recipe
    )
    {
        var users = recipe?.AllRecipeUsers.ToList();
        if (users.NullOrEmpty())
        {
            return "?";
        }

        return users.Count == 1 ? users[0].LabelCap.ToString() : $"{users[0].LabelCap} +{users.Count - 1}";
    }

    public static string BenchesList(
        RecipeDef recipe
    ) => recipe?.AllRecipeUsers.Select(u => u.LabelCap.ToString()).ToLineList("  - ") ?? "";
}
