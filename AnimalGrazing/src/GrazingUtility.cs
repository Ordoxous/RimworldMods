using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace Ordo.AnimalGrazing;

public static class GrazingUtility
{
    /// <summary>The post an animal is tied to, if it's a grazing post.</summary>
    public static CompGrazingPost PostTiedTo(Pawn animal) => animal.roping?.RopedToHitchingSpot?.GetComp<CompGrazingPost>();

    /// <summary>
    /// Whether the animal is grazing at a post that keeps it. The game's pen roping leaves these
    /// animals alone; every other animal, recalled ones included, is roped to a pen as usual.
    /// </summary>
    public static bool IsGrazing(Pawn animal)
    {
        var post = PostTiedTo(animal);
        return post != null && post.Keeps(animal);
    }

    /// <summary>Whether an animal is the kind that grazing posts take: penned livestock of the roper's faction.</summary>
    public static bool IsGrazer(Pawn animal) =>
        animal.IsAnimal && animal.Roamer && AnimalPenUtility.IsRopeManagedAnimalDef(animal.def);

    /// <summary>Animals being led to <paramref name="post" /> by any pawn: those roped, and the one each roper is on its way to fetch.</summary>
    public static IEnumerable<Pawn> AnimalsBeingLedTo(Thing post)
    {
        var pawns = post.Map.mapPawns.SpawnedPawnsInFaction(post.Faction ?? Faction.OfPlayer);
        for (var i = 0; i < pawns.Count; i++)
        {
            var job = pawns[i].CurJob;
            if (job == null || job.def != GrazingDefOf.Ordo_RopeToGrazingPost || job.targetB.Thing != post)
                continue;
            var ropees = pawns[i].roping?.Ropees;
            if (ropees != null)
                for (var j = 0; j < ropees.Count; j++)
                    yield return ropees[j];
            if (job.targetA.Thing is Pawn next && ropees?.Contains(next) != true)
                yield return next;
        }
    }

    /// <summary>Animals being led to <paramref name="post" />, other than <paramref name="except" />.</summary>
    public static int CountBeingLedTo(
        Thing post,
        Pawn except
    )
    {
        var count = 0;
        foreach (var animal in AnimalsBeingLedTo(post))
            if (animal != except)
                count++;
        return count;
    }

    /// <summary>Whether <paramref name="post" /> has room for <paramref name="animal" />, counting animals on their way.</summary>
    public static bool HasRoomFor(
        CompGrazingPost post,
        Pawn animal
    ) => post.KeptCount(animal) + CountBeingLedTo(post.parent, animal) < post.Capacity;

    /// <summary>
    /// Whether the food in reach of <paramref name="post" /> can feed <paramref name="animal" /> on top of
    /// the herd already there: something to eat now, lasting at least the grazed-out threshold (when that
    /// recall is on). Without it a post would fill up and then recall everyone at its next check.
    /// </summary>
    public static bool HasFoodFor(
        CompGrazingPost post,
        Pawn animal
    )
    {
        var settings = AnimalGrazingMod.Settings;
        var minDays = settings.recallWhenGrazedOut ? settings.grazedOutDays : 0f;
        var eaten = GrazingReport.HerdEatenPerDay(post, animal) + SimplifiedPastureNutritionSimulator.NutritionConsumedPerDay(animal);
        return post.Report.CanFeed(eaten, minDays);
    }

    /// <summary>
    /// The nearest grazing post that's grazing, accepts the animal, has room and food for it, and that
    /// both the roper and the led animal can reach.
    /// </summary>
    public static Building BestPostFor(
        Pawn roper,
        Pawn animal
    )
    {
        var map = animal.Map;
        Building best = null;
        var bestDistance = int.MaxValue;
        var posts = map.listerBuildings.AllBuildingsColonistOfDef(GrazingDefOf.Ordo_GrazingPost);
        for (var i = 0; i < posts.Count; i++)
        {
            var building = posts[i];
            var post = building.GetComp<CompGrazingPost>();
            if (post == null || !post.Grazing || !post.Accepts(animal))
                continue;
            var distance = (animal.Position - building.Position).LengthManhattan;
            if (distance >= bestDistance)
                continue;
            if (!HasRoomFor(post, animal) || building.IsForbidden(roper) || !HasFoodFor(post, animal))
                continue;
            if (!roper.CanReach(building, PathEndMode.Touch, Danger.Deadly))
                continue;
            if (!map.reachability.CanReach(animal.Position, building, PathEndMode.Touch, TraverseParms.For(roper).WithFenceblockedOf(animal)))
                continue;
            best = building;
            bestDistance = distance;
        }
        return best;
    }

    /// <summary>Whether any post on the map is grazing, so the work giver can skip the map at once.</summary>
    public static bool AnyGrazingPost(Map map)
    {
        var posts = map.listerBuildings.AllBuildingsColonistOfDef(GrazingDefOf.Ordo_GrazingPost);
        for (var i = 0; i < posts.Count; i++)
            if (posts[i].GetComp<CompGrazingPost>() is { Grazing: true })
                return true;
        return false;
    }

    public static void RecallAll(Map map)
    {
        foreach (var building in map.listerBuildings.AllBuildingsColonistOfDef(GrazingDefOf.Ordo_GrazingPost))
            if (building.GetComp<CompGrazingPost>() is { } post)
                post.Grazing = false;
    }

    /// <summary>Animals the work giver mustn't take: in a caravan or ritual, or being released.</summary>
    public static bool BusyElsewhere(Pawn animal) =>
        animal.GetLord() != null
        || animal.Map.designationManager.DesignationOn(animal, DesignationDefOf.ReleaseAnimalToWild) != null;
}

[DefOf]
public static class GrazingDefOf
{
    public static ThingDef Ordo_GrazingPost;
    public static JobDef Ordo_RopeToGrazingPost;

    static GrazingDefOf() => DefOfHelper.EnsureInitializedInCtor(typeof(GrazingDefOf));
}
