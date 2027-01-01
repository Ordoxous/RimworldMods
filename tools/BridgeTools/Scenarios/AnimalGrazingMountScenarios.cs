using System.Collections.Generic;
using System.Threading.Tasks;
using GiddyUp;
using HarmonyLib;
using Ordo.AnimalGrazing;
using RimWorld;
using Verse;
using Verse.AI;

namespace Ordo.BridgeTools.Scenarios;

// Grazing posts and Giddy-Up's mounts: a ridden animal isn't tied to a post, and handlers leave it, and one waiting for its
// rider, alone.
public static partial class AnimalGrazingScenarios
{
    private const string GiddyUpId = "MemeGoddess.GiddyUp";

    private const string GiddyUpAndOwnership = GiddyUpId + ",font.mountownership.core";

    // What the animal went through, one line per change, so a failure shows the order of events
    private sealed class MountTrace
    {
        private readonly Pawn animal;
        private readonly List<string> lines = new();
        private string last;

        public MountTrace(Pawn animal) => this.animal = animal;

        public bool RopedWhileRidden { get; private set; }

        public void Look()
        {
            var ridden = Ridden(animal);
            RopedWhileRidden |= ridden && animal.roping.IsRoped;
            var state = $"ridden {ridden}, roped to {(animal.roping.IsRoped ? animal.roping.RopedTo.ToString() : "nothing")}, post {GrazingUtility.PostTiedTo(animal)?.parent.Position.ToString() ?? "none"}, job {animal.CurJobDef?.defName}";
            if (state == last)
                return;
            last = state;
            lines.Add($"{Find.TickManager.TicksGame} at {animal.Position}: {state}");
        }

        public override string ToString() => string.Join(" | ", lines);
    }

    private static bool Ridden(Pawn animal) => animal.CurJobDef == ResourceBank.JobDefOf.Mounted && animal.GetExtendedPawnData().Rider != null;

    private static Pawn TiedHorse(
        ScenarioContext context,
        CompGrazingPost post
    )
    {
        var horse = context.Spawn("Horse", -9, 1, PawnMode.Trained);
        horse.roping.RopeToSpot(post.parent.Position);
        return horse;
    }

    // Rides back and forth across the site by Goto, which Giddy-Up does mounted
    private static async Task RideAround(
        ScenarioContext context,
        Pawn rider,
        MountTrace trace,
        int ticks
    )
    {
        var right = true;
        for (var i = 0; i < ticks; i += 5)
        {
            var target = context.Cell(right ? 11 : -11, -8);
            if (rider.Position.InHorDistOf(target, 3f))
            {
                right = !right;
                target = context.Cell(right ? 11 : -11, -8);
            }
            if (rider.CurJobDef != JobDefOf.Goto || rider.CurJob.targetA.Cell != target)
                rider.jobs.TryTakeOrderedJob(JobMaker.MakeJob(JobDefOf.Goto, target));
            await context.Step(5);
            trace.Look();
        }
    }

    // A rider fetches a horse tied to a post through Giddy-Up's own mount job and rides off: the rope is gone from the start
    private static async Task RidingUnties(ScenarioContext context)
    {
        var post = Post(context, -9, 0, 4);
        var horse = TiedHorse(context, post);
        var rider = context.Worker(0, 0);
        var trace = new MountTrace(horse);
        trace.Look();
        rider.jobs.TryTakeOrderedJob(JobMaker.MakeJob(ResourceBank.JobDefOf.Mount, horse));
        var mounted = await context.Until("the rider mounts the tied horse", () =>
        {
            trace.Look();
            return Ridden(horse);
        }, 2500, 5);
        if (!mounted)
        {
            context.Fail(trace.ToString());
            return;
        }
        await RideAround(context, rider, trace, 600);
        context.Check($"the horse is never tied while ridden: {trace}", !trace.RopedWhileRidden);
        context.Check($"the post let go of it: {trace}", !post.TiedAnimals.Contains(horse));
        context.Check($"the rider is still on it: {trace}", Ridden(horse));
    }

    // With a handler free and room at a post, a horse being ridden stays with its rider
    private static async Task RiddenLeftAlone(ScenarioContext context)
    {
        Post(context, -9, 0, 4);
        var rider = context.Worker(0, 0);
        var horse = context.Spawn("Horse", 1, 0, PawnMode.Trained);
        rider.GoMount(horse, MountUtility.GiveJobMethod.Instant);
        await context.Step(2);
        Handler(context);
        var trace = new MountTrace(horse);
        await RideAround(context, rider, trace, 1500);
        context.Check($"no handler ropes the ridden horse: {trace}", !trace.RopedWhileRidden && !horse.roping.IsRoped);
        context.Check($"the rider is still on it: {trace}", Ridden(horse));
    }

    // A rider with Handling work whose ride is over leads their own mount to the post, and it's tied there only once it's there
    private static async Task RiderLeadsMountToPost(ScenarioContext context)
    {
        var post = Post(context, -9, 0, 4);
        var rider = Handler(context);
        var horse = context.Spawn("Horse", 10, -6, PawnMode.Trained);
        rider.Position = context.Cell(10, -6);
        rider.GoMount(horse, MountUtility.GiveJobMethod.Instant);
        var trace = new MountTrace(horse);
        var tiedFar = false;
        var tied = await context.Until("the horse is tied to the post", () =>
        {
            trace.Look();
            var atPost = horse.roping.IsRopedToSpot && horse.roping.RopedToSpot == post.parent.Position;
            tiedFar |= atPost && !horse.Position.InHorDistOf(post.parent.Position, post.Reach);
            return atPost;
        }, LeadTicks, 5);
        for (var i = 0; i < 600; i += 5)
        {
            await context.Step(5);
            trace.Look();
            tiedFar |= horse.roping.IsRopedToSpot && !horse.Position.InHorDistOf(horse.roping.RopedToSpot, post.Reach + 1f);
        }
        if (!tied)
            context.Fail(trace.ToString());
        context.Check($"the horse is never tied beyond the post's reach, or while ridden: {trace}", !tiedFar && !trace.RopedWhileRidden);
    }

    // A horse waiting for its rider isn't taken to a post
    private static async Task WaitingMountLeftAlone(ScenarioContext context)
    {
        Post(context, -9, 0, 4);
        var rider = context.Worker(8, 0);
        var horse = context.Spawn("Horse", 9, 0, PawnMode.Trained);
        horse.GetExtendedPawnData().ReservedBy = rider;
        rider.GetExtendedPawnData().ReservedMount = horse;
        horse.jobs.StartJob(new Job(ResourceBank.JobDefOf.WaitForRider, rider) { expiryInterval = 10000, followRadius = 8f }, JobCondition.InterruptForced);
        var handler = Handler(context);
        var trace = new MountTrace(horse);
        for (var i = 0; i < 1000; i += 5)
        {
            await context.Step(5);
            trace.Look();
        }
        context.Check($"no handler takes the waiting horse: {trace}; handler {handler.CurJobDef?.defName}", !horse.roping.IsRoped && horse.CurJobDef == ResourceBank.JobDefOf.WaitForRider);
    }

    // The horse is assigned to the rider, who rides it to the far side and gets off for a job: Mount Ownership then counts it
    // as parked there for work, and sends its wandering back there
    private static async Task<Pawn> ParkedHorse(
        ScenarioContext context,
        Pawn rider
    )
    {
        var horse = context.Spawn("Horse", 12, 0, PawnMode.Trained);
        var owners = AccessTools.PropertyGetter("CompanionMounts.BondedMountUtility:Component").Invoke(null, null);
        AccessTools.Method(owners.GetType(), "AssignMount", new[] { typeof(Pawn), typeof(Pawn) }).Invoke(owners, new object[] { horse, rider });
        rider.Position = horse.Position;
        rider.GoMount(horse, MountUtility.GiveJobMethod.Instant);
        await context.Step(2);
        rider.Dismount(horse, rider.GetExtendedPawnData());
        context.Check("Mount Ownership counts the horse as parked for work", Parked(horse));
        return horse;
    }

    private static bool Parked(Pawn horse)
    {
        var type = AccessTools.TypeByName("CompanionMounts.MountUsageGameComponent");
        var usage = AccessTools.PropertyGetter(type, "Current").Invoke(null, null);
        return (bool)AccessTools.Method(type, "TryGetParkedWorkAnchor").Invoke(usage, new object[] { horse, null, null });
    }

    // Tied to a post over 18 cells from where its rider parked it, a horse stays within the post's reach
    private static async Task ParkedMountStaysInReach(ScenarioContext context)
    {
        var post = Post(context, -9, 0, 4);
        var rider = context.Worker(12, 1);
        var horse = await ParkedHorse(context, rider);
        horse.Position = context.Cell(-8, 0);
        horse.Notify_Teleported();
        horse.roping.RopeToSpot(post.parent.Position);
        var trace = new MountTrace(horse);
        var farthest = 0f;
        for (var i = 0; i < 2500; i += 10)
        {
            await context.Step(10);
            trace.Look();
            farthest = System.Math.Max(farthest, horse.Position.DistanceTo(post.parent.Position));
        }
        context.Check("the horse is still parked and its rider awake, so the redirect was in force", Parked(horse) && rider.Awake());
        context.Check("the horse is still tied to the post", horse.roping.IsRoped && GrazingUtility.PostTiedTo(horse) == post);
        context.Check($"it stays within the post's reach of {post.Reach}: went {farthest:F1} away: {trace}", farthest <= post.Reach + 1f);
    }

    // Another handler leaves a mount parked where its rider works
    private static async Task ParkedMountLeftAlone(ScenarioContext context)
    {
        Post(context, -9, 0, 4);
        var rider = context.Worker(12, 1);
        var horse = await ParkedHorse(context, rider);
        context.Check("Mount Ownership's parked mounts can be read", MountCompat.MountOwnershipBound);
        var handler = Handler(context);
        var trace = new MountTrace(horse);
        var taken = false;
        for (var i = 0; i < 1000; i += 5)
        {
            await context.Step(5);
            trace.Look();
            taken |= horse.roping.IsRopedByPawn || GrazingUtility.PostTiedTo(horse) != null;
        }
        context.Check($"no handler takes the parked horse: {trace}", !taken && Parked(horse));
        context.Check("its own rider may lead it", !MountCompat.LeftForRider(rider, horse) && MountCompat.LeftForRider(handler, horse));
    }
}
