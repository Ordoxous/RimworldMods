using System;
using System.Linq;
using System.Threading.Tasks;
using GiddyUp;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace Ordo.BridgeTools.Scenarios;

// GiddyUpMounts: riders taking their Giddy-Up mounts back. Each scenario rides a trained horse through Giddy-Up's own
// GoMount and Dismount, so the horse ends up as Giddy-Up leaves it after a ride to a job: tied to its cell (horses roam)
// and waiting for its rider. The trips are longer than the 33x33 test map, so these need the tweaks-giddyup profile's
// 160x160 map; they fail on a smaller one rather than skip.
public static partial class TweaksScenarios
{
    private const string GiddyUpId = "MemeGoddess.GiddyUp";

    private const string GiddyUpKey = "GiddyUpRidersFetchMounts";

    // A rider rides a horse to a job 30 cells off, as Giddy-Up does in play: near the job, with no pen or drop-off spot,
    // it hitches the horse to a cell close by and the horse waits there. Returns them and the direction with the most room
    // on the map, for the trips the scenarios plan from there.
    private static async Task<(Pawn rider, Pawn horse, IntVec3 away)> RiddenAndWaiting(
        ScenarioContext context
    )
    {
        var map = context.Map;
        var origin = context.Cell(0, 0);
        var directions = new[] { IntVec3.East, IntVec3.West, IntVec3.North, IntVec3.South };
        var away = directions.OrderByDescending(direction => Room(origin, direction, map)).First();
        // Sideways to the trips, so a site in a corner has room for both
        var ride = directions.Where(direction => direction.x == 0 != (away.x == 0))
            .OrderByDescending(direction => Room(origin, direction, map)).First();
        if (Room(origin, away, map) < 75 || Room(origin, ride, map) < 40)
            throw new InvalidOperationException($"the map ({map.Size.x}x{map.Size.z}) has no room for the trips: use the tweaks-giddyup profile");

        // Capable of handling, which riding and leading an animal to a pen need, but not doing it as work: after the
        // dismount the horse wanders a few seconds before its WaitForRider starts, and a handler would untie it then,
        // since there's no pen ("unnecessarily roped")
        var rider = context.Worker(0, 0, WorkTypeDefOf.Handling);
        rider.workSettings.SetPriority(WorkTypeDefOf.Handling, 0);
        var horse = context.Spawn("Horse", away.x, away.z, PawnMode.Trained);
        rider.GoMount(horse, MountUtility.GiveJobMethod.Instant);
        await context.Step(2);
        // A job Giddy-Up doesn't allow mounted (Goto is), so it parks the horse near it. The knife goes with the rider.
        var job = ride * 30;
        var knife = context.Place(DefDatabase<ThingDef>.GetNamed("MeleeWeapon_Knife"), job.x, job.z, ThingDefOf.Steel);
        rider.jobs.TryTakeOrderedJob(JobMaker.MakeJob(JobDefOf.Equip, knife));

        var waited = await context.Until("the rider rides off, and Giddy-Up leaves the horse waiting near the job",
            () => horse.CurJobDef == ResourceBank.JobDefOf.WaitForRider, 2500, 10);
        if (!waited)
            context.Fail($"horse job {horse.CurJobDef?.defName}, rider job {rider.CurJobDef?.defName}, rider mounted {rider.IsMounted()}");
        context.Check("the horse is tied where it was left", horse.roping?.IsRopedToSpot == true);
        return (rider, horse, away);
    }

    private static int Room(IntVec3 from, IntVec3 direction, Map map)
    {
        var room = 0;
        while ((from + direction * (room + 1)).InBounds(map))
            room++;
        return room;
    }

    // What the rider's think tree would give them, run through the patched DetermineNextJob's postfix
    private static ThinkResult NextJob(
        Pawn rider,
        IntVec3 destination
    )
    {
        var result = new ThinkResult(JobMaker.MakeJob(JobDefOf.Goto, destination), null);
        Ordo.Tweaks.GiddyUpMounts.Postfix_DetermineNextJob(rider.jobs, ref result);
        return result;
    }

    private static Task GiddyUpPatched(
        ScenarioContext context
    )
    {
        bool Patched(System.Reflection.MethodBase method, Func<Patches, System.Collections.Generic.IEnumerable<Patch>> kind) =>
            method != null && Harmony.GetPatchInfo(method) is { } info && kind(info).Any(patch => patch.owner == "Ordo.Tweaks");

        context.Check("DetermineNextJob has the fetch postfix",
            Patched(AccessTools.Method(typeof(Pawn_JobTracker), nameof(Pawn_JobTracker.DetermineNextJob)), info => info.Postfixes));
        context.Check("JobTrackerTickInterval has the keep-waiting prefix",
            Patched(AccessTools.Method(typeof(Pawn_JobTracker), nameof(Pawn_JobTracker.JobTrackerTickInterval)), info => info.Prefixes));
        context.Check("Giddy-Up's NeedsToBeManagedByRope postfix has the prefix",
            Patched(AccessTools.Method(AccessTools.TypeByName("GiddyUp.Patch_NeedsToBeManagedByRope"), "Postfix"), info => info.Prefixes));
        context.Check("JobDriver_RopeToPen.MakeNewToils has the pen prefix",
            Patched(AccessTools.Method(typeof(JobDriver_RopeToPen), "MakeNewToils"), info => info.Prefixes));
        return Task.CompletedTask;
    }

    // A job 65 cells from the horse, the rider 15 cells from it: they go and mount it first, then ride it there
    private static Task GiddyUpFetch(
        ScenarioContext context,
        bool on
    ) =>
        WithSetting(GiddyUpKey, on ? "true" : "false", async () =>
        {
            var (rider, horse, away) = await RiddenAndWaiting(context);
            var tiedAt = horse.Position;
            rider.Position = tiedAt + away * 15;
            rider.Notify_Teleported();
            var destination = tiedAt + away * 65;

            var result = NextJob(rider, destination);
            if (!on)
            {
                context.Check($"with the setting off, the rider walks off (job {result.Job.def.defName})", result.Job.def == JobDefOf.Goto);
                return;
            }

            context.Check($"the rider's next job is to mount the horse (got {result.Job.def.defName})",
                result.Job.def == ResourceBank.JobDefOf.Mount && result.Job.targetA.Thing == horse);
            context.Check("their job is queued behind it",
                rider.jobs.jobQueue.FirstOrFallback(null)?.job is { } queued && queued.def == JobDefOf.Goto && queued.targetA.Cell == destination);

            rider.jobs.StartJob(result.Job, JobCondition.InterruptForced);
            if (!await context.Until("the rider mounts the horse", () => rider.IsMounted() && rider.GetExtendedPawnData().Mount == horse, 2500))
                return;

            await context.Until("the horse is ridden away from where it was tied", () => horse.Position.DistanceTo(tiedAt) > 40f, 2500);
        });

    // The job is near the horse (within 50 cells), so the rider walks and the horse keeps waiting
    private static Task GiddyUpNoFetchNearMount(
        ScenarioContext context
    ) =>
        WithSetting(GiddyUpKey, "true", async () =>
        {
            var (rider, horse, away) = await RiddenAndWaiting(context);
            rider.Position = horse.Position + away * 10;
            rider.Notify_Teleported();
            var result = NextJob(rider, horse.Position + away * 40);
            context.Check($"a job 40 cells from the horse doesn't fetch it (got {result.Job.def.defName})", result.Job.def == JobDefOf.Goto);
            context.Check("nothing is queued", rider.jobs.jobQueue.Count == 0);
        });

    // The wait's timer runs out with the rider still beside the horse: it keeps waiting. With the setting off it stops,
    // as Giddy-Up's own timer does. The timer is shortened and backdated so it runs out within the scenario.
    private static Task GiddyUpKeepsWaiting(
        ScenarioContext context,
        bool on
    ) =>
        WithSetting(GiddyUpKey, on ? "true" : "false", async () =>
        {
            var (rider, horse, _) = await RiddenAndWaiting(context);
            var job = horse.CurJob;
            // Over 61, or Giddy-Up's own (otherwise unreachable) extension adds 1000 ticks to it
            job.expiryInterval = 100;
            job.startTick = Find.TickManager.TicksGame - 200;

            for (var elapsed = 0; elapsed < 400 && horse.CurJob == job; elapsed += 10)
                await context.Step(10);

            var still = horse.CurJob == job;
            var near = rider.Position.DistanceTo(horse.Position);
            if (on)
                context.Check($"the horse keeps waiting for its rider {near:F0} cells away (job {horse.CurJobDef?.defName})", still);
            else
                context.Check($"with the setting off, the horse stops waiting (job {horse.CurJobDef?.defName})", !still);
        });

    // The wait ends with a pen on the map: the rider is given the job of leading the horse to it, as Giddy-Up's wait
    // means to. Without the fix the pen is asked for while the wait is still the horse's job, and none is found.
    private static Task GiddyUpLedToPen(
        ScenarioContext context,
        bool on
    ) =>
        WithSetting(GiddyUpKey, on ? "true" : "false", async () =>
        {
            // The pen is built after the ride, or Giddy-Up would park the horse in it rather than hitch it. It's over 50
            // cells from the job, as Giddy-Up's auto-hitch needs.
            var (rider, horse, away) = await RiddenAndWaiting(context);
            var fence = DefDatabase<ThingDef>.GetNamed("Fence");
            var centre = away * 40;
            for (var dx = -3; dx <= 3; dx++)
            {
                for (var dz = -3; dz <= 3; dz++)
                {
                    if (Math.Abs(dx) != 3 && Math.Abs(dz) != 3)
                        continue;
                    var gate = dx == 0 && dz == -3;
                    context.Build(gate ? DefDatabase<ThingDef>.GetNamed("FenceGate") : fence, centre.x + dx, centre.z + dz);
                }
            }

            context.Build(DefDatabase<ThingDef>.GetNamed("PenMarker"), centre.x, centre.z);
            await context.Step(1);
            rider.jobs.ClearQueuedJobs();
            horse.jobs.EndCurrentJob(JobCondition.InterruptForced);

            var queued = rider.jobs.jobQueue.Select(queuedJob => queuedJob.job).ToList();
            var ropeJob = queued.FirstOrDefault(job => job.def == JobDefOf.RopeToPen && job.targetA.Thing == horse);
            var labels = string.Join(", ", queued.Select(job => job.def.defName));
            if (on)
            {
                context.Check($"the rider is queued to lead the horse to the pen (queue: [{labels}])", ropeJob != null);
                if (ropeJob != null)
                {
                    rider.jobs.EndCurrentJob(JobCondition.InterruptForced);
                    var seen = new System.Collections.Generic.List<string>();
                    if (!await context.Until("the horse is led into the pen", () =>
                        {
                            var state = $"{rider.CurJobDef?.defName}/{horse.CurJobDef?.defName}/{horse.roping?.IsRoped}";
                            if (seen.LastOrDefault() != state)
                                seen.Add(state);
                            return AnimalPenUtility.GetCurrentPenOf(horse, false) != null;
                        }, 4000))
                        context.Fail($"rider/horse jobs and roped: {string.Join(" > ", seen)}; horse {horse.Position.DistanceTo(context.Cell(away.x * 40, away.z * 40)):F0} cells from the pen");
                }
            }
            else
            {
                context.Check($"with the setting off, Giddy-Up queues nothing (queue: [{labels}])", ropeJob == null);
            }
        });
}
