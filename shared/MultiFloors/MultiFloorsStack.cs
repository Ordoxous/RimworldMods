using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using MultiFloors;
using Verse;

namespace Ordo;

// MultiFloors (optional) makes each level of a base its own map, linked by stairs. A mod that lists telardo.MultiFloors in
// its About.xml gets this compiled in (Directory.Build.targets, ModUsesMultiFloors), with the reference to MultiFloors.
// MultiFloors' types are only touched inside the NoInlining methods, which run only when it's active, so a game without it
// never resolves them. A mod's own level helpers (trips by the stairs, haul designations...) build on these.
internal static class MultiFloorsStack
{
    public static readonly bool Active = ModsConfig.IsActive("telardo.MultiFloors");

    // The other levels of the map's stack; none without MultiFloors, levels or a map
    public static IEnumerable<Map> OtherLevels(
        Map map
    ) => Active && map != null ? OtherLevelsInt(map) : Enumerable.Empty<Map>();

    // The map, then the other levels of its stack; none for no map
    public static IEnumerable<Map> WithLevels(
        Map map
    ) => map == null ? Enumerable.Empty<Map>() : new[] { map }.Concat(OtherLevels(map));

    // A player home, or a level of one: a level is a pocket map, so its own IsPlayerHome is false
    public static bool IsHome(
        Map map
    ) => map != null && (map.IsPlayerHome || (Active && IsLevelOfHome(map)));

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static List<Map> OtherLevelsInt(
        Map map
    ) => map.TryGetLevelControllerOnCurrentTile(out var controller) ? controller.GetAllLevelMaps(except: map).Where(level => !level.Disposed).ToList() : [];

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool IsLevelOfHome(
        Map map
    ) => map.MapIsPlayerHomeOrTileIsPlayerHome();
}
