using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
using Verse.AI;

namespace Ordo.Saddlebound;

// The pleasure ride: a colonist saddles a mount Giddy-Up lets them ride and rides a loop outdoors near home. The giver
// returns Giddy-Up's Mount job with the ride queued after it, as Mount Ownership's joyride does; the ride ends when its
// time is up and Giddy-Up dismounts the pawn as it does after any job.
public class JoyGiver_PleasureRide : JoyGiver
{
    // Below these the mount is too hungry or tired to take out, and a ride under way ends
    public const float MinMountFood = 0.3f;
    public const float MinMountRest = 0.25f;

    // A walk route shorter than this isn't worth saddling up for
    private const int MinWaypoints = 3;

    public override float GetChance(
        Pawn pawn
    ) => base.GetChance(pawn) * PreceptChanceFactor(pawn);

    // Riding: Disliked never rides for pleasure; cultures that value riding choose it more often
    public static float PreceptChanceFactor(
        Pawn pawn
    )
    {
        var ideo = pawn.Ideo;
        if (ideo == null)
        {
            return 1f;
        }

        if (ideo.HasPrecept(SaddleboundDefOf.Ordo_Riding_Disliked))
        {
            return 0f;
        }

        if (ideo.HasPrecept(SaddleboundDefOf.Ordo_Riding_Essential) || ideo.HasMeme(SaddleboundDefOf.Ordo_HordeRiders))
        {
            return 2f;
        }

        return ideo.HasPrecept(SaddleboundDefOf.Ordo_Riding_Respected) ? 1.5f : 1f;
    }

    public override Job TryGiveJob(
        Pawn pawn
    )
    {
        if (!CanRideForPleasure(pawn))
        {
            return null;
        }

        var current = GiddyUpAdapter.MountOf(pawn);
        var mount = current != null && GiddyUpAdapter.IsMounted(pawn) ? current : BestMount(pawn);
        if (mount == null || !MountFitForRide(mount))
        {
            return null;
        }

        if (!TryFindRoute(pawn, out var route))
        {
            return null;
        }

        var ride = JobMaker.MakeJob(def.jobDef, route[0], mount);
        ride.targetQueueA = route.Skip(1).Select(cell => new LocalTargetInfo(cell)).ToList();
        ride.locomotionUrgency = LocomotionUrgency.Walk;
        if (mount == current)
        {
            return ride;
        }

        pawn.jobs.jobQueue.EnqueueFirst(ride);
        return JobMaker.MakeJob(GiddyUpAdapter.MountJobDef, mount);
    }

    public static bool CanRideForPleasure(
        Pawn pawn
    ) =>
        SaddleboundMod.Settings.pleasureRides
        && pawn.Spawned
        && pawn.IsColonist
        && !pawn.Drafted
        && PreceptChanceFactor(pawn) > 0f
        && GiddyUpAdapter.CanEverRide(pawn)
        && JoyUtility.EnjoyableOutsideNow(pawn)
        && !PawnUtility.WillSoonHaveBasicNeed(pawn)
        && !ThreatOnMap(pawn.Map);

    public static bool ThreatOnMap(
        Map map
    ) => GenHostility.AnyHostileActiveThreatToPlayer(map);

    public static bool MountFitForRide(
        Pawn mount
    ) =>
        (mount.needs?.food == null || mount.needs.food.CurLevelPercentage >= MinMountFood)
        && (mount.needs?.rest == null || mount.needs.rest.CurLevelPercentage >= MinMountRest);

    // The best of the colony's animals the pawn may ride right now. In order: the mount Mount Ownership assigned to them,
    // a preferred species of their ideoligion, the one they've ridden most, then the nearest. A mount assigned to
    // someone else is left alone.
    public static Pawn BestMount(
        Pawn rider
    )
    {
        var tracker = RidingTracker.Instance;
        Pawn best = null;
        var bestScore = float.MinValue;
        foreach (var animal in rider.Map.mapPawns.SpawnedColonyAnimals)
        {
            if (animal.Dead || animal.Downed || animal.InMentalState || !MountFitForRide(animal))
            {
                continue;
            }

            var assignedTo = MountOwnershipAdapter.AssignedRider(animal);
            if (assignedTo != null && assignedTo != rider)
            {
                continue;
            }

            if (!GiddyUpAdapter.CanRideNow(rider, animal)
                || !rider.CanReserveAndReach(animal, PathEndMode.Touch, Danger.Some))
            {
                continue;
            }

            var score = -animal.Position.DistanceTo(rider.Position);
            if (assignedTo == rider)
            {
                score += 100000f;
            }

            if (PreferredMounts.IsPreferred(rider.Ideo, animal.def))
            {
                score += 10000f;
            }

            score += 100f * System.Math.Min(tracker?.RecordFor(animal)?.RideCount(rider) ?? 0, 50);
            if (score > bestScore)
            {
                best = animal;
                bestScore = score;
            }
        }

        return best;
    }

    // A walk route as vanilla's go-for-walk finds one, rooted at an outdoor cell, keeping only the waypoints outside
    // Giddy-Up's no-mount area
    public static bool TryFindRoute(
        Pawn pawn,
        out List<IntVec3> route
    )
    {
        route = null;
        var map = pawn.Map;

        bool CellValidator(
            IntVec3 cell
        ) =>
            !PawnUtility.KnownDangerAt(cell, map, pawn)
            && !cell.Fogged(map)
            && !cell.GetTerrain(map).avoidWander
            && cell.Standable(map)
            && !cell.Roofed(map)
            && GiddyUpAdapter.CanRideAt(cell, map);

        bool RegionValidator(
            Region region
        ) =>
            region.Room.PsychologicallyOutdoors
            && !region.IsForbiddenEntirely(pawn)
            && region.TryFindRandomCellInRegionUnforbidden(pawn, CellValidator, out _);

        if (!CellFinder.TryFindClosestRegionWith(pawn.GetRegion(), TraverseParms.For(pawn), RegionValidator, 100, out var root)
            || !root.TryFindRandomCellInRegionUnforbidden(pawn, CellValidator, out var rootCell)
            || !WalkPathFinder.TryFindWalkPath(pawn, rootCell, out var path))
        {
            return false;
        }

        route = path.Where(cell => GiddyUpAdapter.CanRideAt(cell, map)).ToList();
        return route.Count >= MinWaypoints;
    }
}

// Rides from waypoint to waypoint, as JobDriver_GoForWalk walks, until the joy duration is up. Ends at once if the pawn
// isn't on the mount in B, so a dismounted pawn doesn't carry on as a walk.
public class JobDriver_PleasureRide : JobDriver
{
    private const int CheckInterval = 250;

    // Joy from a ride on one of the ideoligion's preferred species
    public const float PreferredJoyFactor = 1.2f;

    private Pawn Mount => job.GetTarget(TargetIndex.B).Pawn;

    public override bool TryMakePreToilReservations(
        bool errorOnFailed
    ) => pawn.Reserve(job.GetTarget(TargetIndex.B), job, errorOnFailed: errorOnFailed);

    public override IEnumerable<Toil> MakeNewToils()
    {
        this.FailOnDespawnedOrNull(TargetIndex.B);
        this.FailOn(() => !OnMount());
        this.FailOn(() => pawn.IsHashIntervalTick(CheckInterval) && !StillWorthRiding());
        var joyFactor = PreferredMounts.IsPreferred(pawn.Ideo, Mount?.def) ? PreferredJoyFactor : 1f;

        var ride = Toils_Goto.GotoCell(TargetIndex.A, PathEndMode.OnCell);
        ride.tickIntervalAction = delta =>
        {
            if (Find.TickManager.TicksGame > startTick + job.def.joyDuration)
            {
                EndJobWith(JobCondition.Succeeded);
            }
            else
            {
                JoyUtility.JoyTickCheckEnd(pawn, delta, JoyTickFullJoyAction.EndJob, joyFactor);
            }
        };
        yield return ride;

        var next = ToilMaker.MakeToil("NextWaypoint");
        next.initAction = () =>
        {
            if (job.targetQueueA.Count > 0)
            {
                job.targetA = job.targetQueueA[0];
                job.targetQueueA.RemoveAt(0);
                JumpToToil(ride);
            }
        };
        yield return next;
    }

    private bool OnMount() => GiddyUpAdapter.IsMounted(pawn) && GiddyUpAdapter.MountOf(pawn) == Mount;

    private bool StillWorthRiding() =>
        JoyUtility.EnjoyableOutsideNow(pawn)
        && JoyGiver_PleasureRide.MountFitForRide(Mount)
        && !JoyGiver_PleasureRide.ThreatOnMap(pawn.Map);
}

// With Mount Ownership loaded, the ride counts as its "joyriding" so the two riding recreations share one joy kind
[StaticConstructorOnStartup]
public static class PleasureRideSetup
{
    static PleasureRideSetup()
    {
        if (!MountOwnershipAdapter.Active)
        {
            return;
        }

        var joyriding = DefDatabase<JoyKindDef>.GetNamedSilentFail(MountOwnershipAdapter.JoyKindDefName);
        if (joyriding == null)
        {
            return;
        }

        SaddleboundDefOf.Ordo_PleasureRide.joyKind = joyriding;
        SaddleboundDefOf.Ordo_PleasureRideGiver.joyKind = joyriding;
    }
}
