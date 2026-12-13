using System.Collections.Generic;
using System.Linq;
using MultiFloors;
using RimWorld;
using Verse;
using Verse.AI;

namespace Ordo.Tweaks;

/// <summary>
/// MultiFloors for <see cref="Alert_UnreachableConstruction"/>: each level is its own map, and a builder with nothing to do on
/// its own level takes work on another, scanning from the stair it would arrive at (the fork's
/// <c>HarmonyPatch_ScanJobsOnOtherLevel</c>). So a build on a level no builder stands on, or in a part of it cut off from
/// them, can still be reached through the stairs. This spreads the builders' starting cells along the stairs they can walk
/// to, level to level, until no new district is reached. Builders on "Lock floor" (<c>StayOnCurrentMap</c>) don't travel.
/// Only called with MultiFloors active, so nothing else reaches its types.
/// </summary>
internal static class UnreachableConstructionLevels
{
    public static readonly bool Active = ModsConfig.IsActive("telardo.MultiFloors");

    public static bool Travels(
        Pawn pawn
    ) => !pawn.StayOnCurrentMap();

    public static void Spread(
        Dictionary<Map, BuildOrigins> origins
    )
    {
        var used = new HashSet<Stair>();
        var pending = new Queue<BuildOrigins>(origins.Values.Where(from => from.Travelling.Count > 0));
        while (pending.Count > 0)
        {
            var from = pending.Dequeue();
            var map = from.Map;
            foreach (var stair in map.listerThings.ThingsInGroup(ThingRequestGroup.MapPortal).OfType<Stair>())
            {
                if (used.Contains(stair) || !stair.Spawned)
                    continue;
                if (!from.Travelling.Any(cell => Alert_UnreachableConstruction.CanReach(map, cell, stair, PathEndMode.OnCell)))
                    continue;

                used.Add(stair);
                foreach (var (level, arrival) in Arrivals(stair))
                {
                    if (!origins.TryGetValue(level, out var there))
                        continue;
                    // A level that gains a district gets its stairs looked at again, from the new cell too
                    if (there.Add(arrival, travels: true) && !pending.Contains(there))
                        pending.Enqueue(there);
                }
            }
        }
    }

    // Where a builder taking the stair comes out, as CrossLevelMoveJobUtility.ValidateEnterCell finds it
    private static IEnumerable<(Map level, IntVec3 cell)> Arrivals(
        Stair stair
    )
    {
        if (stair is Elevator elevator)
        {
            if (elevator.ElevatorNet == null || !Usable(elevator))
                yield break;

            foreach (var other in elevator.ElevatorNet.GetOtherElevators(elevator))
            {
                if (other.Spawned && Usable(other) && Standable(other.Position, other.Map, out var cell))
                    yield return (other.Map, cell);
            }

            yield break;
        }

        var level = stair.ConnectedMap;
        if (level != null && Standable(stair.GetDestinationLocation(), level, out var arrival))
            yield return (level, arrival);
    }

    // Functional is false while the car is moving too, which is only for a moment
    private static bool Usable(
        Elevator elevator
    ) => elevator.Functional || elevator.ElevatorNet?.Working == true;

    private static bool Standable(
        IntVec3 cell,
        Map map,
        out IntVec3 result
    )
    {
        result = cell.IsValid && cell.InBounds(map) && cell.Standable(map) ? cell : CellFinder.StandableCellNear(cell, map, 5f);
        return result.IsValid;
    }
}
