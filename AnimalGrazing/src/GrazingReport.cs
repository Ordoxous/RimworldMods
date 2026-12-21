using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI;

namespace Ordo.AnimalGrazing;

/// <summary>
/// How much food is within reach of a post, how fast it regrows, and how long it lasts the animals
/// there. Estimates in the pen food tab's terms: regrowth from <see cref="MapPastureNutritionCalculator" />
/// for each cell's terrain, consumption from <see cref="SimplifiedPastureNutritionSimulator" />.
/// </summary>
public class GrazingReport
{
    /// <summary>A tied animal eats within this distance of its post (<c>FoodUtility</c>'s roped-animal check).</summary>
    public const float Reach = Pawn_RopeTracker.RopeLength;

    private static readonly MapPastureNutritionCalculator PastureCalculator = new();

    /// <summary>Nutrition edible now: grown plants and loose animal feed such as hay.</summary>
    public float StandingNutrition;

    /// <summary>Nutrition the cells in reach grow back per day, on average for this season.</summary>
    public float RegrowthPerDay;

    /// <summary>Nutrition the herd eats per day: the animals tied here and those on their way.</summary>
    public float EatenPerDay;

    public int Herd;

    public int Cells;

    /// <summary>Whether anything in reach can be eaten now.</summary>
    public bool HasFood => StandingNutrition > 0f;

    public bool Sustainable => RegrowthPerDay >= EatenPerDay;

    /// <summary>Days until the food in reach runs out, or infinity while regrowth keeps up or there's no herd.</summary>
    public float Days => Herd == 0 ? float.PositiveInfinity : DaysFor(EatenPerDay);

    /// <summary>Days the food in reach lasts animals eating <paramref name="eatenPerDay" />.</summary>
    public float DaysFor(float eatenPerDay)
    {
        if (RegrowthPerDay >= eatenPerDay)
            return float.PositiveInfinity;
        return StandingNutrition / (eatenPerDay - RegrowthPerDay);
    }

    /// <summary>
    /// Whether the food in reach can feed animals eating <paramref name="eatenPerDay" />: there must be
    /// something to eat now, lasting at least <paramref name="minDays" /> unless regrowth keeps up.
    /// </summary>
    public bool CanFeed(
        float eatenPerDay,
        float minDays
    ) => HasFood && DaysFor(eatenPerDay) >= minDays;

    public static GrazingReport For(CompGrazingPost post)
    {
        var report = ForFood(post.parent.Map, post.parent.Position, post.parent);
        foreach (var animal in HerdOf(post))
        {
            report.Herd++;
            report.EatenPerDay += SimplifiedPastureNutritionSimulator.NutritionConsumedPerDay(animal);
        }
        return report;
    }

    /// <summary>
    /// The food within reach of <paramref name="origin" />, with no herd. Also used while placing a post,
    /// when <paramref name="post" /> is null.
    /// </summary>
    public static GrazingReport ForFood(
        Map map,
        IntVec3 origin,
        Thing post
    )
    {
        var report = new GrazingReport();
        if (map == null || !origin.InBounds(map))
            return report;

        PastureCalculator.Reset(map);
        var traverse = TraverseParms.For(TraverseMode.PassDoors);
        foreach (var cell in GenRadial.RadialCellsAround(origin, Reach, true))
        {
            if (!cell.InBounds(map) || !cell.Walkable(map))
                continue;
            if (cell != origin && !map.reachability.CanReach(origin, cell, PathEndMode.OnCell, traverse))
                continue;
            report.Cells++;
            var edifice = cell.GetEdifice(map);
            if (edifice == null || edifice == post)
                report.RegrowthPerDay += PastureCalculator.GetAverageNutritionPerDayToday(cell.GetTerrain(map));
            var things = cell.GetThingList(map);
            for (var i = 0; i < things.Count; i++)
                report.StandingNutrition += NutritionOf(things[i]);
        }
        return report;
    }

    private static float NutritionOf(Thing thing)
    {
        if (!MapPlantGrowthRateCalculator.IsEdibleByPastureAnimals(thing.def) || !thing.IngestibleNow)
            return 0f;
        // What eating it gives, as Plant.IngestedCalculateAmounts works it out
        if (thing is Plant plant)
            return plant.Growth * plant.GetStatValue(StatDefOf.Nutrition);
        return thing.def.category == ThingCategory.Item ? thing.GetStatValue(StatDefOf.Nutrition) * thing.stackCount : 0f;
    }

    /// <summary>The animals the post keeps, and those being led to it.</summary>
    public static IEnumerable<Pawn> HerdOf(CompGrazingPost post)
    {
        foreach (var animal in post.TiedAnimals)
            if (post.Keeps(animal))
                yield return animal;
        foreach (var animal in GrazingUtility.AnimalsBeingLedTo(post.parent))
            yield return animal;
    }

    /// <summary>
    /// What the herd eats per day without <paramref name="except" />, worked out fresh rather than from
    /// the cached report, so animals sent in the same scan are counted.
    /// </summary>
    public static float HerdEatenPerDay(
        CompGrazingPost post,
        Pawn except
    )
    {
        var eaten = 0f;
        foreach (var animal in HerdOf(post))
            if (animal != except)
                eaten += SimplifiedPastureNutritionSimulator.NutritionConsumedPerDay(animal);
        return eaten;
    }
}
