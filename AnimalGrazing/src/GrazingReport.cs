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

    public bool Sustainable => RegrowthPerDay >= EatenPerDay;

    /// <summary>Days until the food in reach runs out, or infinity while regrowth keeps up or there's no herd.</summary>
    public float Days => Herd == 0 || Sustainable ? float.PositiveInfinity : StandingNutrition / (EatenPerDay - RegrowthPerDay);

    public static GrazingReport For(CompGrazingPost post)
    {
        var report = new GrazingReport();
        var building = post.parent;
        var map = building.Map;
        if (map == null)
            return report;

        PastureCalculator.Reset(map);
        var origin = building.Position;
        var traverse = TraverseParms.For(TraverseMode.PassDoors);
        foreach (var cell in GenRadial.RadialCellsAround(origin, Reach, true))
        {
            if (!cell.InBounds(map) || !cell.Walkable(map))
                continue;
            if (cell != origin && !map.reachability.CanReach(origin, cell, PathEndMode.OnCell, traverse))
                continue;
            report.Cells++;
            var edifice = cell.GetEdifice(map);
            if (edifice == null || edifice == building)
                report.RegrowthPerDay += PastureCalculator.GetAverageNutritionPerDayToday(cell.GetTerrain(map));
            var things = cell.GetThingList(map);
            for (var i = 0; i < things.Count; i++)
                report.StandingNutrition += NutritionOf(things[i]);
        }

        foreach (var animal in HerdOf(post))
        {
            report.Herd++;
            report.EatenPerDay += SimplifiedPastureNutritionSimulator.NutritionConsumedPerDay(animal);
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
}
