using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using MultiFloors;
using Verse;

namespace Ordo.OutfitPlanner;

// MultiFloors (optional) makes each level of a base its own map, linked by stairs. The item listing counts the benches,
// bills, colonists, stored pieces and materials of every level as one base. Its types are only touched inside the
// NoInlining method, which runs only when it's active, so they're never resolved without it.
public static class MultiFloorsLevels
{
    private static readonly bool Active = ModsConfig.IsActive("telardo.MultiFloors");

    // The map and the other levels of its stack; none for no map
    public static IEnumerable<Map> WithLevels(
        Map map
    )
    {
        if (map == null)
        {
            return Enumerable.Empty<Map>();
        }

        return Active ? new[] { map }.Concat(OtherLevels(map)) : new[] { map };
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static List<Map> OtherLevels(
        Map map
    ) => map.TryGetLevelControllerOnCurrentTile(out var controller) ? controller.GetAllLevelMaps(except: map).ToList() : [];
}
