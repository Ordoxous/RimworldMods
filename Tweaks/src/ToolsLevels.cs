using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using MultiFloors;
using MultiFloors.Jobs;
using RimWorld;
using Verse;
using Verse.AI;

namespace Ordo.Tweaks;

/// <summary>
/// Tool fetching across MultiFloors levels, each of which is its own map. One level of each stack (the one with the lowest
/// map ID) assigns tools for every colonist on every level from every level's storage, and colonists take the stairs to
/// fetch a tool or to put one back. Everything here touches MultiFloors' types, so it's only called when
/// <see cref="Active"/>, and never inlined into callers that run without it. Only what the Workshop MultiFloors has is
/// used, not the fork's own helpers.
/// </summary>
public static class ToolsLevels
{
    public static readonly bool Active = ModsConfig.IsActive("telardo.MultiFloors");

    // Reach across levels runs MultiFloors' stair path finder, so only this many tools are tried per pawn and work type
    public const int MaxReachChecks = 8;

    // A level is a pocket map, so its own IsPlayerHome is false
    public static bool IsHome(Map map) => map.IsPlayerHome || (Active && IsLevelOfHome(map));

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool IsLevelOfHome(Map map) => map.MapIsPlayerHomeOrTileIsPlayerHome();

    // The map's whole stack, itself first; just the map without MultiFloors or levels
    public static List<Map> Stack(Map map) => Active ? StackInt(map) : [map];

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static List<Map> StackInt(Map map)
    {
        var maps = new List<Map> { map };
        if (map.TryGetLevelControllerOnCurrentTile(out var controller))
        {
            maps.AddRange(controller.GetAllLevelMaps(except: map).Where(level => !level.Disposed));
        }

        return maps;
    }

    // The level that assigns for the stack
    public static Map Assigner(Map map) => Active ? Stack(map).OrderBy(level => level.uniqueID).First() : map;

    // Like ForbidUtility.IsForbidden(pawn), which reads the pawn's allowed area on its own map, for a tool on another level
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static bool IsForbiddenOnOtherLevel(Thing tool, Pawn pawn) => tool.IsForbiddenAcrossLevel(pawn);

    // Whether the pawn can get to the tool through the stairs. The check leaves a stair path on the pawn for a job, and
    // none follows, so it's cleared.
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static bool CanReachOnOtherLevel(Pawn pawn, Thing tool)
    {
        if (pawn.StayOnCurrentMap())
        {
            return false;
        }

        var reached = pawn.CanReachAcrossLevel(tool, tool.Map);
        pawn.SecondaryStairPath() = null;
        return reached;
    }

    // To the tool's level, with Simple Sidearms' pickup queued for the arrival (MultiFloors' NextJobThinkResult). The
    // reach check keeps the stair path, which the stair job then follows.
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static Job TryMakeFetchTrip(Pawn pawn, ThingWithComps tool, Job fetch)
    {
        if (pawn.StayOnCurrentMap() || !pawn.CanReachAcrossLevel(tool, tool.Map))
        {
            pawn.SecondaryStairPath() = null;
            return null;
        }

        pawn.NextJobThinkResult() = new ThinkResult(fetch, null, JobTag.MiscWork);
        return CrossLevelJobFactory.MakeChangeLevelThroughStairJob(tool, tool.Map);
    }

    // To the nearest level with storage that takes the tool, still carried; once there, the job giver hands it back on that
    // level. The storage cell is looked for without a carrier, since the pawn isn't on its map; the stair path is checked
    // to reach it (MultiFloors' ReferencePosition, which its path finder reads and clears).
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static Job TryMakeHandBackTrip(Pawn pawn, ThingWithComps tool)
    {
        var map = pawn.Map;
        if (map == null || pawn.StayOnCurrentMap() || !map.TryGetLevelControllerOnCurrentTile(out var controller))
        {
            return null;
        }

        foreach (var level in map.GetOtherMapVerticallyOutward(controller))
        {
            if (level == null || level == map || level.Disposed
                || !StoreUtility.TryFindBestBetterStoreCellFor(tool, null, level, StoragePriority.Unstored, pawn.Faction, out var cell))
            {
                continue;
            }

            pawn.ReferencePosition() = cell;
            bool reached;
            try
            {
                reached = pawn.CanReachAcrossLevel(null, level);
            }
            finally
            {
                pawn.ReferencePosition() = IntVec3.Invalid;
            }

            if (reached)
            {
                return CrossLevelJobFactory.MakeChangeLevelThroughStairJob(null, level);
            }

            pawn.SecondaryStairPath() = null;
        }

        return null;
    }
}
