using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace Ordo.AllowedThings;

/// <summary>
/// How much of an item is on the map, and on the other levels of its base with MultiFloors. The game's own ResourceCounter has
/// only stored things, and of those only the ones that count as resources, so no weapons, apparel or corpses. Counted when
/// asked for and kept for a second, as only the items in view are asked for.
/// </summary>
public static class StockCounter
{
    private const float KeepSeconds = 1f;

    private static readonly Dictionary<ThingDef, int> Counts = new();
    private static readonly Dictionary<ThingDef, int> Minified = new();
    private static List<Map> maps = new();
    private static Map countedMap;
    private static float countedAt = float.MinValue;

    public static int Count(
        ThingDef def,
        Map map
    )
    {
        if (Current.ProgramState != ProgramState.Playing || (map ??= Find.CurrentMap) == null)
            return 0;

        if (map != countedMap || Time.realtimeSinceStartup - countedAt > KeepSeconds)
            Restart(map);
        if (!Counts.TryGetValue(def, out var count))
            Counts[def] = count = Minified.GetValueOrDefault(def) + maps.Sum(level => CountOn(level, def));
        return count;
    }

    public static void Clear() => countedAt = float.MinValue;

    private static void Restart(
        Map map
    )
    {
        countedMap = map;
        countedAt = Time.realtimeSinceStartup;
        maps = MultiFloorsStack.WithLevels(map).ToList();
        Counts.Clear();
        Minified.Clear();
        foreach (var thing in maps.SelectMany(level => level.listerThings.ThingsInGroup(ThingRequestGroup.MinifiedThing)))
        {
            if (thing.GetInnerIfMinified() is { } inner && inner != thing && !thing.Position.Fogged(thing.Map))
                Minified[inner.def] = Minified.GetValueOrDefault(inner.def) + inner.stackCount;
        }
    }

    // A pen's filter lists animals: the colony's own count, not wild ones
    private static int CountOn(
        Map map,
        ThingDef def
    ) => def.race != null
        ? map.mapPawns.SpawnedPawnsInFaction(Faction.OfPlayer).Count(pawn => pawn.def == def)
        : map.listerThings.ThingsOfDef(def).Where(thing => !thing.Position.Fogged(map)).Sum(thing => thing.stackCount);
}
