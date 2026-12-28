using System.Collections.Generic;
using System.Linq;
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
    /// The nearest grazing post that's grazing, takes the animal, has room and food for it, and that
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
            if (post == null || !post.Grazing || !post.Takes(animal))
                continue;
            var distance = (animal.Position - building.Position).LengthManhattan;
            if (distance >= bestDistance)
                continue;
            if (!HasRoomFor(post, animal) || building.IsForbidden(roper) || !GrazingHazards.SafeFor(post, animal) || !HasFoodFor(post, animal))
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

    /// <summary>Whether a post or animal stands on a gravship's substructure, the test GravshipUtility uses for what launches.</summary>
    public static bool IsOnGravship(Thing thing) =>
        thing.Map.terrainGrid.FoundationAt(thing.Position)?.IsSubstructure == true;

    /// <summary>
    /// Whether the animal is walking aboard a gravship, or waiting there, for a launch under way. The game sends it by
    /// itself and sends it again whenever something interrupts it, so a handler leading it elsewhere would only pull against that.
    /// </summary>
    public static bool IsBoardingGravship(Pawn animal)
    {
        if (!ModsConfig.OdysseyActive || animal.Map is not { } map)
            return false;
        var engines = map.listerThings.ThingsOfDef(ThingDefOf.GravEngine);
        for (var i = 0; i < engines.Count; i++)
            if (engines[i] is Building_GravEngine { pawnsToBoard: { } boarding } && boarding.Contains(animal))
                return true;
        return false;
    }

    /// <summary>
    /// Frees the animals that are to walk aboard a launching gravship: unties them from their grazing posts, and stops handlers
    /// who are leading or fetching them.
    /// </summary>
    public static void UntieBoarding(Map map)
    {
        foreach (var pawn in map.mapPawns.SpawnedPawnsInFaction(Faction.OfPlayer).ToList())
        {
            if (PostTiedTo(pawn) != null && IsBoardingGravship(pawn))
                Untie(pawn);
            // Handlers in the launch crew have dropped their ropes already; those in a lord, such as a caravan's, are left to it
            if (pawn.jobs?.curDriver is JobDriver_RopeToDestination && pawn.GetLord() == null
                && (pawn.roping.Ropees.Any(IsBoardingGravship) || pawn.CurJob.targetA.Thing is Pawn next && IsBoardingGravship(next)))
                pawn.jobs.EndCurrentJob(JobCondition.InterruptForced);
        }
    }

    /// <summary>Unties an animal from its post, also when the game has dropped the rope but left the animal on the post's list.</summary>
    public static void Untie(Pawn animal)
    {
        if (animal.roping.IsRopedToSpot)
            animal.roping.UnropeFromSpot();
        else
            animal.roping.TryUnropeFromHitchingSpot();
    }

    /// <summary>
    /// The player's animals still off the gravship from grazing: tied to a post off it, or being led by someone while off it
    /// (back to a pen, or out to a post). One standing on the ship is aboard, wherever it's tied. Empty when the map has no
    /// grazing posts.
    /// </summary>
    public static List<Pawn> AnimalsNotAboard(Map map)
    {
        var animals = new List<Pawn>();
        var posts = map.listerBuildings.AllBuildingsColonistOfDef(GrazingDefOf.Ordo_GrazingPost);
        if (posts.Count == 0)
            return animals;
        foreach (var building in posts)
        {
            if (IsOnGravship(building) || building.GetComp<CompGrazingPost>() is not { } post)
                continue;
            foreach (var animal in post.TiedAnimals)
                if (animal is { Spawned: true } && !IsOnGravship(animal) && !animals.Contains(animal))
                    animals.Add(animal);
        }
        foreach (var animal in map.mapPawns.SpawnedPawnsInFaction(Faction.OfPlayer))
        {
            if (!IsGrazer(animal) || animals.Contains(animal) || animal.roping?.RopedByPawn == null)
                continue;
            if (!IsOnGravship(animal))
                animals.Add(animal);
        }
        return animals;
    }

    /// <summary>
    /// Recalls every grazing post on the map that isn't on the gravship, so handlers lead the animals back
    /// aboard before it launches. Returns how many it recalled.
    /// </summary>
    public static int RecallForLaunch(Map map)
    {
        var recalled = 0;
        foreach (var building in map.listerBuildings.AllBuildingsColonistOfDef(GrazingDefOf.Ordo_GrazingPost))
        {
            if (IsOnGravship(building) || building.GetComp<CompGrazingPost>() is not { Grazing: true } post)
                continue;
            post.AutoRecall(RecallReason.Launch);
            recalled++;
        }
        return recalled;
    }

    public static void RecallAll(Map map)
    {
        foreach (var building in map.listerBuildings.AllBuildingsColonistOfDef(GrazingDefOf.Ordo_GrazingPost))
            if (building.GetComp<CompGrazingPost>() is { } post)
                post.Grazing = false;
    }

    /// <summary>Animals the work giver mustn't take: in a caravan or ritual, boarding a gravship, or being released.</summary>
    public static bool BusyElsewhere(Pawn animal) =>
        animal.GetLord() != null
        || IsBoardingGravship(animal)
        || animal.Map.designationManager.DesignationOn(animal, DesignationDefOf.ReleaseAnimalToWild) != null;
}

[DefOf]
public static class GrazingDefOf
{
    public static ThingDef Ordo_GrazingPost;
    public static JobDef Ordo_RopeToGrazingPost;

    static GrazingDefOf() => DefOfHelper.EnsureInitializedInCtor(typeof(GrazingDefOf));
}
