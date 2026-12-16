using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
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

    // A researched recipe at a bench that's on the current map or another of its levels, else any researched recipe, else any
    public static RecipeDef DefaultRecipe(
        ThingDef thing
    )
    {
        if (thing == null || !RecipesByThing.TryGetValue(thing, out var recipes))
        {
            return null;
        }

        var levels = MultiFloorsLevels.WithLevels(Find.CurrentMap).ToList();
        return recipes.FirstOrDefault(r => r.AvailableNow && r.AllRecipeUsers.Any(u => levels.Any(m => m.listerThings.ThingsOfDef(u).Any())))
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

    // Mod layers that share another layer's column, so the grid stays narrow: the first of the targets that's loaded.
    // Only the column: clashes are still the game's rule, so a cell can hold two pieces that fit together.
    // Built on first use rather than in the static constructor, so a hot reload of it takes effect
    private static Dictionary<string, string[]> layerMerges;
    private static Dictionary<string, string[]> LayerMerges() => layerMerges ??= new()
    {
        // "attachment" layers: House Sanguin's, Medieval Overhaul's and a Vanilla Quests Expanded one's
        ["DevDesigner_ShellAttachment"] = new[] { "Shell" },
        ["DankPyon_ShellAttachment"] = new[] { "Shell" },
        ["VQEMH_Attachment"] = new[] { "Shell" },
        // RJW Menstruation's "genital" layer, for pads and tampons
        ["Absorber"] = new[] { "Accessories" },
        // RJW's chains and binders, "outer" layers drawn just over Vanilla Factions Expanded's "on top"
        ["LegsOuterBondage"] = new[] { "VFEC_OuterShell", "Shell" },
        ["ArmsOuterBondage"] = new[] { "VFEC_OuterShell", "Shell" },
    };

    // The grid column a layer shows in: itself, or the layer it's merged into
    public static ApparelLayerDef Column(
        ApparelLayerDef layer
    )
    {
        if (!LayerMerges().TryGetValue(layer.defName, out var targets))
        {
            return layer;
        }

        foreach (var target in targets)
        {
            if (DefDatabase<ApparelLayerDef>.GetNamedSilentFail(target) is { } def)
            {
                return def;
            }
        }

        return layer;
    }

    // The layers that show in a column besides its own
    public static IEnumerable<ApparelLayerDef> MergedInto(
        ApparelLayerDef column
    )
    {
        var merged = new List<ApparelLayerDef>();
        foreach (var name in LayerMerges().Keys)
        {
            var layer = DefDatabase<ApparelLayerDef>.GetNamedSilentFail(name);
            if (layer != null && layer != column && Column(layer) == column)
            {
                merged.Add(layer);
            }
        }

        return merged;
    }

    // Whether the apparel covers the group in the layer's column; a null group or layer is any
    public static bool Covers(
        ThingDef thing,
        BodyPartGroupDef group,
        ApparelLayerDef layer
    ) => (layer == null || thing.apparel.layers.Any(l => Column(l) == layer)) && (group == null || Interfering(thing).Contains(group));

    // The grid's columns: layers some listed apparel uses, with merged ones in their column, from skin outwards
    public static List<ApparelLayerDef> Layers(
        IEnumerable<ThingDef> things
    ) => things.SelectMany(t => t.apparel.layers).Select(Column).Distinct().OrderBy(l => l.drawOrder).ToList();

    // A layer's column label: its label, or, where another listed layer has the same label (mods add layers called
    // "outer" too), its defName
    public static string LayerLabel(
        ApparelLayerDef layer,
        List<ApparelLayerDef> layers
    ) => layers.Any(l => l != layer && l.label == layer.label) ? layer.defName : layer.LabelCap.ToString();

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
    // their recipes), the name cut to fit the width, if given, but never the count
    public static string BenchLabel(
        RecipeDef recipe,
        float width = float.MaxValue
    )
    {
        var users = recipe?.AllRecipeUsers.ToList();
        if (users.NullOrEmpty())
        {
            return "?";
        }

        // Too long, it drops its last word ("Electric tailoring bench" to "Electric tailoring") before it's cut short
        var more = users.Count > 1 ? $" +{users.Count - 1}" : "";
        var room = width - Text.CalcSize(more).x;
        var label = users[0].LabelCap.ToString();
        var space = label.LastIndexOf(' ');
        if (Text.CalcSize(label).x > room && space > 0)
        {
            label = label.Substring(0, space);
        }

        return label.Truncate(room) + more;
    }

    public static string BenchesList(
        RecipeDef recipe
    ) => recipe?.AllRecipeUsers.Select(u => u.LabelCap.ToString()).ToLineList("  - ") ?? "";
}

// What the catalog is sorted by: its label, a stat at the default material (best first), the work to make (least
// first), or a stat the apparel changes for its wearer (Offset, the stat in the settings' sortStat; best first)
public enum CatalogSort
{
    Name,
    Sharp,
    Blunt,
    Heat,
    InsulationCold,
    InsulationHeat,
    Work,
    Value,
    Offset,
}

public static class CatalogSorting
{
    public static readonly CatalogSort[] Armor = { CatalogSort.Sharp, CatalogSort.Blunt, CatalogSort.Heat };

    // The stat the Offset sort is by, or null
    public static StatDef OffsetStat => DefDatabase<StatDef>.GetNamedSilentFail(OutfitPlannerMod.Settings.sortStat ?? "");

    public static string Label(
        CatalogSort sort
    ) => sort == CatalogSort.Offset
        ? OffsetStat is { } stat ? "Ordo.OutfitPlanner.Sort.Offset".Translate(stat.LabelCap) : Label(CatalogSort.Name)
        : ("Ordo.OutfitPlanner.Sort." + sort).Translate();

    // The stats some craftable apparel changes for its wearer, which it can be sorted by
    public static List<StatDef> OffsetStats() => ApparelCatalog.RecipesByThing.Keys
        .SelectMany(t => t.equippedStatOffsets ?? new List<StatModifier>())
        .Select(m => m.stat)
        .Distinct()
        .OrderBy(s => s.label)
        .ToList();

    private static StatDef Stat(
        CatalogSort sort
    ) => sort switch
    {
        CatalogSort.Sharp => StatDefOf.ArmorRating_Sharp,
        CatalogSort.Blunt => StatDefOf.ArmorRating_Blunt,
        CatalogSort.Heat => StatDefOf.ArmorRating_Heat,
        CatalogSort.InsulationCold => StatDefOf.Insulation_Cold,
        CatalogSort.InsulationHeat => StatDefOf.Insulation_Heat,
        CatalogSort.Value => StatDefOf.MarketValue,
        CatalogSort.Offset => OffsetStat,
        _ => null,
    };

    // Worn stats where less is better, and ones that are a matter of taste: the game doesn't say, so they're named.
    // Anything else is better higher.
    private static readonly HashSet<string> LowerIsBetterStats = new()
    {
        "Flammability", "MentalBreakThreshold", "FilthRate", "FoodPoisonChance", "HungerRateMultiplier", "RestFallRateFactor",
        "EquipDelay", "AimingDelayFactor", "PawnTrapSpringChance", "ToxicEnvironmentResistanceFactor",
    };

    private static readonly HashSet<string> NeutralStats = new() { "PsychicSensitivity", "MeditationFocusGain" };

    // Whether a change to a worn stat is for the better (1), the worse (-1), or neither (0)
    public static int Judge(
        StatDef stat,
        float delta
    )
    {
        if (Mathf.Abs(delta) < 0.0001f || NeutralStats.Contains(stat.defName))
        {
            return 0;
        }

        var lower = LowerIsBetterStats.Contains(stat.defName) || stat.defName.Contains("Delay");
        return (delta > 0f) != lower ? 1 : -1;
    }

    // Less is better only for work
    public static bool LowerIsBetter(
        CatalogSort sort
    ) => sort == CatalogSort.Work;

    // The value at the default material, for sorting
    public static float Value(
        ThingDef thing,
        CatalogSort sort
    ) => Value(thing, sort, thing.MadeFromStuff ? GenStuff.DefaultStuffFor(thing) : null, null);

    // The value at a material and, if given, a quality
    public static float Value(
        ThingDef thing,
        CatalogSort sort,
        ThingDef stuff,
        QualityCategory? quality
    )
    {
        if (sort == CatalogSort.Work)
        {
            return ApparelCatalog.DefaultRecipe(thing)?.WorkAmountTotal(null) ?? 0f;
        }

        var stat = Stat(sort);
        if (stat == null)
        {
            return 0f;
        }

        if (sort == CatalogSort.Offset)
        {
            return thing.equippedStatOffsets?.GetStatOffsetFromList(stat) ?? 0f;
        }

        return quality == null ? thing.GetStatValueAbstract(stat, stuff) : stat.Worker.GetValue(StatRequest.For(thing, stuff, quality.Value));
    }

    public static string ValueText(
        ThingDef thing,
        CatalogSort sort
    ) => ValueToString(sort, Value(thing, sort), false);

    // A value, or a difference between two, as text
    public static string ValueToString(
        CatalogSort sort,
        float value,
        bool difference
    )
    {
        if (sort == CatalogSort.Work)
        {
            var work = Mathf.Abs(value).ToStringWorkAmount();
            return difference ? (value < 0f ? "-" : "+") + work : work;
        }

        return Stat(sort)?.ValueToString(value, difference || sort == CatalogSort.Offset ? ToStringNumberSense.Offset : ToStringNumberSense.Absolute) ?? "";
    }

    // What the value is of, short, for comparisons ("sharp", "work")
    public static string ShortLabel(
        CatalogSort sort
    ) => sort == CatalogSort.Offset ? OffsetStat?.label ?? "" : ("Ordo.OutfitPlanner.Short." + sort).Translate().ToString();

    public static List<ThingDef> Sorted(
        List<ThingDef> things,
        CatalogSort sort
    )
    {
        if (sort == CatalogSort.Name || Stat(sort) == null && sort != CatalogSort.Work)
        {
            return things;
        }

        var values = things.ToDictionary(t => t, t => Value(t, sort));
        return LowerIsBetter(sort)
            ? things.OrderBy(t => values[t]).ThenBy(t => t.label).ToList()
            : things.OrderByDescending(t => values[t]).ThenBy(t => t.label).ToList();
    }

    // "men"/"women" for apparel only one gender can wear, else null
    public static string GenderLabel(
        ThingDef thing
    ) => thing.apparel.gender switch
    {
        Gender.Male => "Ordo.OutfitPlanner.ForMen".Translate(),
        Gender.Female => "Ordo.OutfitPlanner.ForWomen".Translate(),
        _ => null,
    };
}
