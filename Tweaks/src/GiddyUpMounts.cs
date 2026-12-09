using System.Runtime.CompilerServices;
using GiddyUp;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI;

namespace Ordo.Tweaks;

/// <summary>
/// Stops Giddy-Up's riders leaving their mounts at the far job they rode to. After a ride, Giddy-Up ties a roaming
/// mount to a cell near the job and has it wait for its rider (<c>JobDriver_WaitForRider</c>), but:
/// <list type="bullet">
/// <item>it only asks to be ridden away if the rider is within 15 cells of it when they leave, and a tied mount can't
/// follow. Auto-mounting only looks at trips over 120 cells, and preferring the waiting mount is commented out.</item>
/// <item>its wait always ends after its timer: the "wait longer while the rider's busy" check compares the whole
/// interval, not what's left of it.</item>
/// <item>when the wait ends, the job it gives the rider to lead it to a pen never comes: it asks for a pen while the
/// mount's job is still the wait, which Giddy-Up's own <c>NeedsToBeManagedByRope</c> postfix says needs no rope. And the
/// job leaves out the pen marker, so it would fail at once anyway.</item>
/// </list>
/// So: a rider whose next job is away from their waiting mount goes and mounts it first; the mount keeps waiting while
/// its rider is near; and when it stops waiting, the rider leads it to a pen as Giddy-Up meant.
/// </summary>
[StaticConstructorOnStartup]
public static class GiddyUpMounts
{
    private const string PackageId = "MemeGoddess.GiddyUp";
    public static readonly bool Active = ModsConfig.IsActive(PackageId);

    // Giddy-Up's own distance for "the rider is leaving the mount" in JobDriver_WaitForRider. A rider's next job farther
    // than this from the mount takes the mount along; while the rider is nearer than this, the mount keeps waiting.
    public const float NearRadius = 50f;

    // Null when Giddy-Up's Ride and Roll is switched off: Giddy-Up then removes the def
    private static JobDef waitForRider;

    static GiddyUpMounts()
    {
        if (!Active)
            return;

        waitForRider = DefDatabase<JobDef>.GetNamedSilentFail("WaitForRider");
        if (waitForRider == null)
            return;

        Patch(new Harmony(typeof(GiddyUpMounts).Namespace));
    }

    // Kept out of the static constructor so Giddy-Up's types are only resolved when it's active
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Patch(Harmony harmony)
    {
        harmony.TryPatch(
            AccessTools.Method(typeof(Pawn_JobTracker), nameof(Pawn_JobTracker.DetermineNextJob)),
            "Pawn_JobTracker.DetermineNextJob",
            "Giddy-Up riders still leave their mounts behind",
            // After Giddy-Up's, which may already have put a mount job in front
            postfix: new HarmonyMethod(typeof(GiddyUpMounts), nameof(Postfix_DetermineNextJob)) { after = ["GiddyUp"] }
        );
        harmony.TryPatch(
            AccessTools.Method(typeof(Pawn_JobTracker), nameof(Pawn_JobTracker.JobTrackerTickInterval)),
            "Pawn_JobTracker.JobTrackerTickInterval",
            "Giddy-Up mounts stop waiting for a rider who's still nearby",
            prefix: new HarmonyMethod(typeof(GiddyUpMounts), nameof(Prefix_JobTrackerTickInterval))
        );
        harmony.TryPatch(
            AccessTools.Method(AccessTools.TypeByName("GiddyUp.Patch_NeedsToBeManagedByRope"), "Postfix"),
            "Giddy-Up's Patch_NeedsToBeManagedByRope.Postfix",
            "a Giddy-Up mount that stops waiting still isn't led to a pen by its rider",
            prefix: new HarmonyMethod(typeof(GiddyUpMounts), nameof(Prefix_GiddyUpRopePostfix))
        );
        harmony.TryPatch(
            AccessTools.Method(typeof(JobDriver_RopeToPen), "MakeNewToils"),
            "JobDriver_RopeToPen.MakeNewToils",
            "the rider given a Giddy-Up mount to lead to a pen drops the job at once",
            prefix: new HarmonyMethod(typeof(GiddyUpMounts), nameof(Prefix_RopeToPenMakeNewToils))
        );
    }

    // Giddy-Up's RopeToPen job names the animal and a cell in the pen, but not the pen marker, target C, which the driver
    // fails on at once. Vanilla's WorkGiver_TakeToPen.MakeJob sets all three; fill in the pen as it would.
    public static void Prefix_RopeToPenMakeNewToils(JobDriver_RopeToPen __instance)
    {
        var job = __instance.job;
        if (job.targetC.IsValid || job.targetA.Thing is not Pawn animal || !TweaksSettings.GiddyUpRidersFetchMounts)
            return;

        var pen = AnimalPenUtility.GetPenAnimalShouldBeTakenTo(__instance.pawn, animal, out _, forced: true);
        if (pen == null)
            return;

        job.targetC = pen.parent;
        if (!job.targetB.IsValid)
            job.targetB = AnimalPenUtility.FindPlaceInPenToStand(pen, __instance.pawn);
    }

    public static void Postfix_DetermineNextJob(Pawn_JobTracker __instance, ref ThinkResult __result)
    {
        var pawn = __instance.pawn;
        // Cheap tests first: this runs for every pawn's every job
        if (__result.Job == null || pawn.RaceProps.intelligence != Intelligence.Humanlike || !pawn.Spawned
            || pawn.Drafted || !pawn.IsColonistPlayerControlled || !TweaksSettings.GiddyUpRidersFetchMounts)
            return;

        TryFetchMount(pawn, ref __result);
    }

    // When the rider's next job is away from the mount waiting for them, mount it first, the way Giddy-Up's own waiting
    // mount asks to be picked up (GoMount with Inject puts the job back in the queue behind the mount job).
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void TryFetchMount(Pawn pawn, ref ThinkResult result)
    {
        var job = result.Job;
        var mountJob = ResourceBank.JobDefOf.Mount;
        if (job.def == mountJob || job.def == ResourceBank.JobDefOf.Dismount || pawn.CurJobDef == mountJob
            || pawn.jobs.jobQueue.FirstOrFallback(null)?.job.def == mountJob)
            return;

        var riderData = pawn.GetExtendedPawnData();
        var mount = riderData.ReservedMount;
        if (riderData.Mount != null || mount == null || !mount.Spawned || mount.Map != pawn.Map
            || mount.CurJobDef != waitForRider || mount.GetExtendedPawnData().ReservedBy != pawn)
            return;

        // As Giddy-Up's TryAutoMount: not while forming a caravan or travelling with a lord
        if (pawn.InMentalState || pawn.IsFormingCaravan() || pawn.IsBorrowedByAnyFaction()
            || pawn.mindState.duty?.def == DutyDefOf.TravelOrWait || pawn.mindState.duty?.def == DutyDefOf.TravelOrLeave)
            return;

        if (!TryGetDestination(job, out var destination, out var target) || target == mount)
            return;

        var toMount = pawn.Position.DistanceTo(mount.Position);
        // Still working around the mount, or the mount is the wrong way to go
        if (toMount > NearRadius || destination.DistanceTo(mount.Position) <= NearRadius
            || toMount >= pawn.Position.DistanceTo(destination))
            return;

        if (!mount.IsMountable(out _, pawn, checkState: true, checkFaction: true) || !pawn.IsAllowed(mount)
            || !pawn.CanReach(mount, PathEndMode.Touch, Danger.Deadly))
            return;

        result = pawn.GoMount(mount, MountUtility.GiveJobMethod.Inject, result, job)!.Value;
    }

    // Where the job will take the pawn first: its first queued target, or target A
    private static bool TryGetDestination(Job job, out IntVec3 cell, out Thing thing)
    {
        var target = job.targetQueueA is { Count: > 0 } queue ? queue[0] : job.targetA;
        thing = target.Thing;
        cell = target.Cell;
        return target.IsValid && cell.IsValid;
    }

    // Giddy-Up meant its waiting mount to wait longer while the rider is busy, but the check never passes. Restarting
    // the wait's timer when it runs out, while the rider is still near, keeps it waiting; a rider who leaves takes the
    // mount (above). Giddy-Up's own reasons to stop waiting (hunger, sleep, the rider in bed or downed) still apply.
    public static void Prefix_JobTrackerTickInterval(Pawn_JobTracker __instance)
    {
        var job = __instance.curJob;
        if (job == null || job.def != waitForRider || job.expiryInterval <= 0
            || job.startTick + job.expiryInterval > GenTicks.TicksGame || !TweaksSettings.GiddyUpRidersFetchMounts)
            return;

        var mount = __instance.pawn;
        if (job.targetA.Thing is Pawn { Spawned: true, Dead: false, Downed: false } rider && rider.Map == mount.Map
            && rider.Position.DistanceTo(mount.Position) <= NearRadius)
            job.startTick = GenTicks.TicksGame;
    }

    // Giddy-Up's postfix on AnimalPenUtility.NeedsToBeManagedByRope says a waiting mount needs no rope, so it isn't taken
    // to a pen while it waits. The wait's end runs while it's still the mount's job, so the pen the rider should lead it
    // to is never found. Once the wait has ended, keep vanilla's answer. Positional names: Giddy-Up's first parameter
    // is itself called __result, which Harmony would read as this method's return value.
    public static bool Prefix_GiddyUpRopePostfix(bool __0, Pawn __1, ref bool __result)
    {
        if (!__0 || __1?.jobs?.curDriver is not { ended: true } || __1.CurJobDef != waitForRider
            || !TweaksSettings.GiddyUpRidersFetchMounts)
            return true;

        __result = true;
        return false;
    }
}
