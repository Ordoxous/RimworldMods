using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using FactionTerritories;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace Ordo.Tweaks;

/// <summary>
/// Faction Territories works out which factions claim each world tile (<c>TerritoryOwnershipCache.BuildFactionMap</c>)
/// whenever a settlement, site or outpost appears or goes, the next time anything asks: caravan incidents, incursions
/// onto the player's maps, invasions. That ask comes from inside a game tick, and in the player's colony the rebuild took
/// 1.06 s. This prefix builds the same map faster:
/// - Faction Territories adds every settlement twice (once from the settlement list, again from all world objects), and
///   searches out from each copy. Here each distinct source is searched once, and counts as often as it was added.
/// - One search per source, with arrays marked per search, instead of one heap shared by every source and a set of
///   (source, tile) pairs. A tile's claim depends only on its cheapest distance from the source, so the order the
///   tiles are reached in doesn't change the result.
/// - Tiles come straight from the surface layer, instead of looking the layer up on every step.
/// Step costs, claim noise, the settlement rings and the final collapse are Faction Territories' own (the last two are its
/// own methods). On any exception it falls back to the original.
/// </summary>
[StaticConstructorOnStartup]
public static class FactionTerritoriesFastOwnership
{
    private const string BuildName = "FactionTerritories.TerritoryOwnershipCache:BuildFactionMap";

    private static Action<Dictionary<int, Dictionary<int, int>>, FactionTerritoriesSettings, List<Settlement>> applyRings;
    private static Action<Dictionary<int, Dictionary<int, int>>, Dictionary<int, HashSet<int>>> collapse;
    private static bool failed;

    // Per search: the stamp that marks a tile as reached (best) or settled (done) in the current search
    private static int[] bestStamp = [];
    private static int[] best = [];
    private static int[] doneStamp = [];
    private static int stamp;

    // Per rebuild: per-tile step cost into the tile (-1 unknown), and whether it's water
    private static float[] baseCost = [];
    private static int[] costStamp = [];
    private static bool[] water = [];
    private static int rebuild;

    private static readonly List<PlanetTile> neighbors = new(12);
    private static (int dist, int tile)[] heap = new (int, int)[1024];
    private static int heapCount;

    static FactionTerritoriesFastOwnership()
    {
        if (ModsConfig.IsActive("jaeger972.factionterritories"))
        {
            Patch();
        }
    }

    // Kept out of the static constructor so Faction Territories' types are only resolved when the mod is active
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Patch()
    {
        applyRings = AccessTools.MethodDelegate<Action<Dictionary<int, Dictionary<int, int>>, FactionTerritoriesSettings, List<Settlement>>>(
            AccessTools.Method(typeof(TerritoryOwnershipCache), "ApplySettlementUncontestedRings"));
        collapse = AccessTools.MethodDelegate<Action<Dictionary<int, Dictionary<int, int>>, Dictionary<int, HashSet<int>>>>(
            AccessTools.Method(typeof(TerritoryOwnershipCache), "CollapseInfluenceMap"));
        if (applyRings == null || collapse == null)
        {
            Log.Warning("[Tweaks] Couldn't find Faction Territories' ApplySettlementUncontestedRings or CollapseInfluenceMap; its territory rebuild runs as before.");
            return;
        }

        new Harmony(typeof(FactionTerritoriesFastOwnership).Namespace).TryPatch(AccessTools.Method(BuildName), BuildName,
            "Faction Territories' territory rebuild runs at its own speed",
            prefix: new HarmonyMethod(typeof(FactionTerritoriesFastOwnership), nameof(Prefix_BuildFactionMap)));
    }

    public static bool Prefix_BuildFactionMap(
        FactionTerritoriesSettings settings,
        ref Dictionary<int, Dictionary<int, int>> influenceMap,
        ref Dictionary<int, HashSet<int>> __result
    )
    {
        if (failed || Disabled)
        {
            return true;
        }

        try
        {
            __result = Build(settings, out influenceMap);
            return false;
        }
        catch (Exception e)
        {
            failed = true;
            Log.Warning($"[Tweaks] Faction Territories' faster territory rebuild failed, so it runs as before from now on: {e}");
            return true;
        }
    }

    /// <summary>Whether the faster rebuild hit an exception and handed back to the original. For scenarios.</summary>
    public static bool Failed => failed;

    /// <summary>Runs Faction Territories' own rebuild while set. For scenarios, to compare the two.</summary>
    public static bool Disabled { get; set; }

    private static Dictionary<int, HashSet<int>> Build(FactionTerritoriesSettings settings, out Dictionary<int, Dictionary<int, int>> influence)
    {
        var ownership = new Dictionary<int, HashSet<int>>(16384);
        influence = new Dictionary<int, Dictionary<int, int>>(16384);
        var settlements = Find.WorldObjects?.Settlements;
        var all = Find.WorldObjects?.AllWorldObjects;
        int baseRadius = Mathf.Max(1, settings.radiusSteps) * 100;
        int variation = Mathf.Max(0, settings.variationSteps) * 100;
        int globalSeed = FactionTerritoriesUtility.GetDeterministicSeed(settings);

        var sources = CollectSources(settlements, all, globalSeed);
        if (sources.Count == 0)
        {
            return ownership;
        }

        int innerAlways = variation > 0 ? Mathf.Max(0, baseRadius - variation) : baseRadius;
        int outer = baseRadius + variation;
        bool includeWater = settings.includeWaterTiles;
        float roadT = Mathf.Clamp(settings.roadMovementDifficultyPercent, 0, 200) / 100f;

        // The layer Faction Territories reads tiles from: an int tile id converts to a tile on layer 0
        var layer = ((PlanetTile)0).Layer;
        var tiles = layer.Tiles;
        int n = layer.TilesCount;
        Prepare(n);
        rebuild++;

        foreach (var ((startTile, factionId, sourceSeed), weight) in sources)
        {
            if ((uint)startTile >= (uint)n)
            {
                throw new InvalidOperationException($"source tile {startTile} is outside the surface ({n} tiles)");
            }

            stamp++;
            heapCount = 0;
            Push(0, startTile);
            bestStamp[startTile] = stamp;
            best[startTile] = 0;
            while (heapCount > 0)
            {
                var (dist, tile) = Pop();
                if (doneStamp[tile] == stamp)
                {
                    continue;
                }

                doneStamp[tile] = stamp;
                if ((!includeWater && IsWater(tiles, tile, settings)) || dist > outer
                    || !CanClaimTile(sourceSeed, tile, dist, baseRadius, variation, innerAlways, outer))
                {
                    continue;
                }

                if (!influence.TryGetValue(tile, out var counts))
                {
                    counts = new Dictionary<int, int>(4);
                    influence[tile] = counts;
                }

                counts.TryGetValue(factionId, out var count);
                counts[factionId] = count + weight;
                if (dist == outer)
                {
                    continue;
                }

                layer.GetTileNeighbors(tile, neighbors);
                for (int i = 0; i < neighbors.Count; i++)
                {
                    int next = neighbors[i].tileId;
                    if (!includeWater && IsWater(tiles, next, settings))
                    {
                        continue;
                    }

                    int nextDist = dist + StepCost(tiles, tile, next, settings, roadT);
                    if (nextDist > outer || (bestStamp[next] == stamp && best[next] <= nextDist))
                    {
                        continue;
                    }

                    bestStamp[next] = stamp;
                    best[next] = nextDist;
                    Push(nextDist, next);
                }
            }
        }

        applyRings(influence, settings, settlements);
        collapse(influence, ownership);
        return ownership;
    }

    // Faction Territories' CollectSources, with copies of one source merged into a count
    private static Dictionary<(int tile, int faction, int seed), int> CollectSources(List<Settlement> settlements, List<WorldObject> all, int globalSeed)
    {
        var sources = new Dictionary<(int, int, int), int>();
        void Add(WorldObject wo, Faction faction)
        {
            int tile = wo.Tile;
            int seed = FactionTerritoriesUtility.HashCombine3(globalSeed, tile, GenText.StableStringHash(wo.GetUniqueLoadID() ?? string.Empty));
            var key = (tile, faction.loadID, seed);
            sources.TryGetValue(key, out var count);
            sources[key] = count + 1;
        }

        if (settlements != null)
        {
            foreach (var settlement in settlements)
            {
                if (settlement != null && FactionTerritoriesUtility.IsValidTerritorySource(settlement))
                {
                    Add(settlement, settlement.Faction);
                }
            }
        }

        if (all != null)
        {
            foreach (var wo in all)
            {
                if (FactionTerritoriesUtility.IsTerritoryAnchorWorldObject(wo))
                {
                    Add(wo, wo.Faction ?? Faction.OfPlayer);
                }
            }
        }

        return sources;
    }

    private static void Prepare(int n)
    {
        if (bestStamp.Length == n)
        {
            return;
        }

        bestStamp = new int[n];
        best = new int[n];
        doneStamp = new int[n];
        baseCost = new float[n];
        costStamp = new int[n];
        water = new bool[n];
        stamp = 0;
        rebuild = 0;
    }

    // Tile data, read once per tile per rebuild
    private static void Cache(List<Tile> tiles, int tile, FactionTerritoriesSettings settings)
    {
        var t = tiles[tile];
        water[tile] = t.WaterCovered;
        // FactionTerritoriesUtility.TileBaseMovementDifficulty
        float biome = t.PrimaryBiome != null ? Mathf.Max(0.01f, t.PrimaryBiome.movementDifficulty) : 1f;
        baseCost[tile] = Mathf.Max(0.01f, biome + FactionTerritoriesUtility.HillinessMovementDifficultyOffset(t.hilliness, settings));
        costStamp[tile] = rebuild;
    }

    private static bool IsWater(List<Tile> tiles, int tile, FactionTerritoriesSettings settings)
    {
        if (costStamp[tile] != rebuild)
        {
            Cache(tiles, tile, settings);
        }

        return water[tile];
    }

    // TerritoryOwnershipCache.ComputeStepCostScaled over FactionTerritoriesUtility.EdgeMovementDifficultyNoWinter
    private static int StepCost(List<Tile> tiles, int from, int to, FactionTerritoriesSettings settings, float roadT)
    {
        if (costStamp[to] != rebuild)
        {
            Cache(tiles, to, settings);
        }

        // FactionTerritoriesUtility.RoadMultiplier, as WorldGrid.GetRoadMovementDifficultyMultiplier
        float road = 1f;
        if (tiles[from] is SurfaceTile surface && surface.Roads is { } roads)
        {
            var target = new PlanetTile(to);
            for (int i = 0; i < roads.Count; i++)
            {
                if (roads[i].neighbor == target)
                {
                    road = roads[i].road.movementCostMultiplier;
                    break;
                }
            }
        }

        road = Mathf.Max(0.01f, Mathf.Lerp(1f, road, roadT));
        float difficulty = Mathf.Max(0.01f, baseCost[to] * road);
        return Mathf.Max(1, Mathf.RoundToInt(Mathf.Max(0.01f, difficulty) * 100f));
    }

    // TerritoryOwnershipCache.CanClaimTile
    private static bool CanClaimTile(int seed, int tile, int dist, int radius, int variation, int innerAlways, int outer)
    {
        if (variation <= 0)
        {
            return dist <= radius;
        }

        if (dist <= innerAlways)
        {
            return true;
        }

        if (dist > outer)
        {
            return false;
        }

        float noise = FactionTerritoriesUtility.Noise01(seed, tile, 9173);
        return dist - (noise - 0.5f) * 2f * variation <= radius;
    }

    private static void Push(int dist, int tile)
    {
        if (heapCount == heap.Length)
        {
            Array.Resize(ref heap, heap.Length * 2);
        }

        int i = heapCount++;
        while (i > 0)
        {
            int parent = (i - 1) >> 1;
            if (heap[parent].dist <= dist)
            {
                break;
            }

            heap[i] = heap[parent];
            i = parent;
        }

        heap[i] = (dist, tile);
    }

    private static (int dist, int tile) Pop()
    {
        var top = heap[0];
        var last = heap[--heapCount];
        int i = 0;
        while (true)
        {
            int child = (i << 1) + 1;
            if (child >= heapCount)
            {
                break;
            }

            if (child + 1 < heapCount && heap[child + 1].dist < heap[child].dist)
            {
                child++;
            }

            if (heap[child].dist >= last.dist)
            {
                break;
            }

            heap[i] = heap[child];
            i = child;
        }

        heap[i] = last;
        return top;
    }
}
