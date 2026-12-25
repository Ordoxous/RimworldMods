using System.Linq;
using RimWorld;
using Verse;

namespace Ordo.BlueprintMaterials;

// MultiFloors (optional) makes each level of a base its own map, linked by stairs, and its haulers deliver materials to a
// blueprint from any level. The levels come from the shared MultiFloorsStack (shared/MultiFloors), which keeps MultiFloors'
// types away from a game without it.
public static class MultiFloorsLevels
{
    // Whether another level of the map's stack holds any of the material
    public static bool AnyOnOtherLevels(
        ThingDef materialDef,
        Map map
    ) => MultiFloorsStack.OtherLevels(map).Any(level => level.listerThings.ThingsOfDef(materialDef).Count > 0);

    // How much of the material the other levels of the map's stack hold, unforbidden
    public static int CountOnOtherLevels(
        ThingDef materialDef,
        Map map
    ) => MultiFloorsStack.OtherLevels(map)
        .Sum(level => level.listerThings.ThingsOfDef(materialDef).Where(thing => !thing.IsForbidden(Faction.OfPlayer)).Sum(thing => thing.stackCount));
}
