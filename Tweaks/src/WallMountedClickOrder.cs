using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Ordo.Tweaks;

/// <summary>
/// Clicking a workstation with something wall-mounted over it (a lamp, a heater) selects the workstation first. A wall
/// attachment stands in the cell in front of its wall and is drawn above other buildings, and vanilla lists what's under the
/// mouse from the top down.
/// </summary>
[StaticConstructorOnStartup]
public static class WallMountedClickOrder
{
    static WallMountedClickOrder()
    {
        new Harmony(typeof(WallMountedClickOrder).Namespace).TryPatch(
            AccessTools.Method(typeof(Selector), "SelectableObjectsUnderMouse"),
            "Selector.SelectableObjectsUnderMouse",
            "clicking a workstation selects what's mounted on the wall over it first",
            postfix: new HarmonyMethod(Postfix_SelectableObjectsUnderMouse)
        );
    }

    public static IEnumerable<object> Postfix_SelectableObjectsUnderMouse(
        IEnumerable<object> __result
    )
    {
        var objects = new List<object>(__result);
        if (TweaksSettings.WorkstationsBeforeWallMounted)
        {
            MoveBehindWorkstations(objects);
        }

        return objects;
    }

    // Each wall-mounted thing goes just after the last workstation; everything else keeps its order
    private static void MoveBehindWorkstations(
        List<object> objects
    )
    {
        var last = objects.FindLastIndex(IsWorkstation);
        if (last < 0)
        {
            return;
        }

        var mounted = objects.GetRange(0, last).FindAll(IsWallMounted);
        objects.InsertRange(last + 1, mounted);
        // The originals are all before the workstation, and the copies after it
        for (var i = last - 1; i >= 0; i--)
        {
            if (IsWallMounted(objects[i]))
            {
                objects.RemoveAt(i);
            }
        }
    }

    private static bool IsWallMounted(
        object thing
    ) =>
        thing is Building { def.building.isAttachment: true };

    // Worktables, and other buildings used from a spot in front of them: research benches, comms consoles, gene assemblers
    private static bool IsWorkstation(
        object thing
    ) =>
        thing is Building building && !IsWallMounted(thing) && (building.def.IsWorkTable || building.def.hasInteractionCell);
}
