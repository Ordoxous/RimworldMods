using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using MultiFloors;
using MultiFloors.Jobs;
using Verse;

namespace Ordo.WorkbenchUpgrades;

/// <summary>
/// MultiFloors (optional) makes each level of a base its own map, linked by stairs. A bench's jobs look for what they need
/// on the bench's level, and MultiFloors' haulers don't fetch for them as they do for bills. So when the bench's level has
/// none, the item is marked on another level for haulers to bring to the bench's level (MultiFloors' own "haul to level"
/// designation), and the bench's job takes it from there. Its types are only touched inside the NoInlining methods, which
/// run only when it's active, so they're never resolved without it.
/// </summary>
public static class MultiFloorsLevels
{
    private static bool Active => MultiFloorsStack.Active;

    /// <summary>The other levels of the map's stack; none without MultiFloors or levels.</summary>
    public static IEnumerable<Map> OtherLevels(
        Map map
    ) => MultiFloorsStack.OtherLevels(map);

    /// <summary>Whether something the test accepts is already marked to be hauled to the bench's level.</summary>
    public static bool OnItsWay(
        Thing bench,
        Func<Thing, bool> accepts
    ) => Active && bench?.Map != null && OnItsWayInt(bench, accepts);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool OnItsWayInt(
        Thing bench,
        Func<Thing, bool> accepts
    )
    {
        foreach (var level in OtherLevels(bench.Map))
        {
            foreach (var designation in level.designationManager.SpawnedDesignationsOfDef(MFJobDefOfs.MF_HaulToOtherLevelDesignation))
            {
                if (designation.DesignationDestMap() == bench.Map && designation.target.Thing is { } thing && accepts(thing))
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>Marks count of the thing, on another level, to be hauled to the bench. Whether it's marked for there.</summary>
    public static bool BringTo(
        Thing thing,
        Thing bench,
        int count
    ) => Active && thing?.Map != null && bench?.Map != null && thing.Map != bench.Map && BringToInt(thing, bench, count);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool BringToInt(
        Thing thing,
        Thing bench,
        int count
    )
    {
        var existing = thing.Map.GetHaulDesignationOn(thing);
        if (existing != null)
        {
            return existing.DesignationDestMap() == bench.Map;
        }

        DesignationUtility.AddHaulToOtherLevelDesignation(thing.Map, thing, bench.Position, bench.Map, Math.Min(count, thing.stackCount));
        return thing.Map.GetHaulDesignationOn(thing) != null;
    }
}
