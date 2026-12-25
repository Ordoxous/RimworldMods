using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace Ordo.BridgeTools.Scenarios;

// FactionTerritoriesFastOwnership: Tweaks' rebuild of Faction Territories' territory map gives the same claims and the same
// influence counts as Faction Territories' own, on this world, with its default settings and with each setting that
// changes the search (variation, settlement rings, water, roads, a larger radius). Both are run through BuildFactionMap,
// the faster one with Tweaks' prefix and the original with the prefix switched off, and the maps compared tile by tile.
// The mod's types are reached by reflection, so BridgeTools still loads without it.
public static partial class TweaksScenarios
{
    private const string FactionTerritoriesId = "jaeger972.factionterritories";

    private static Task FactionTerritoriesFastOwnershipScenario(
        ScenarioContext context
    )
    {
        var build = AccessTools.Method("FactionTerritories.TerritoryOwnershipCache:BuildFactionMap");
        var fast = AccessTools.TypeByName("Ordo.Tweaks.FactionTerritoriesFastOwnership");
        var disabled = fast == null ? null : AccessTools.Property(fast, "Disabled");
        var failed = fast == null ? null : AccessTools.Property(fast, "Failed");
        var mod = AccessTools.TypeByName("FactionTerritories.FactionTerritoriesMod");
        var settings = mod == null ? null : Traverse.Create(mod).Field("Instance").Field("Settings").GetValue();
        context.Check("found BuildFactionMap, Tweaks' FactionTerritoriesFastOwnership and Faction Territories' settings",
            build != null && disabled != null && failed != null && settings != null);
        if (build == null || disabled == null || failed == null || settings == null)
        {
            return Task.CompletedTask;
        }

        context.Check("Tweaks has a prefix on TerritoryOwnershipCache.BuildFactionMap",
            Harmony.GetPatchInfo(build)?.Prefixes.Any(patch => patch.owner == ModId) == true);

        var fields = new[] { "radiusSteps", "variationSteps", "settlementUncontestedRange", "includeWaterTiles", "roadMovementDifficultyPercent" };
        var saved = fields.ToDictionary(name => name, name => Traverse.Create(settings).Field(name).GetValue());
        var cases = new (string name, Action set)[]
        {
            ("defaults", () => { }),
            ("variation 2", () => Set("variationSteps", 2)),
            ("settlement rings 2", () => Set("settlementUncontestedRange", 2)),
            ("water tiles", () => Set("includeWaterTiles", true)),
            ("roads 50%", () => Set("roadMovementDifficultyPercent", 50)),
            ("radius 9, variation 3", () => { Set("radiusSteps", 9); Set("variationSteps", 3); })
        };

        void Set(string name, object value) => Traverse.Create(settings).Field(name).SetValue(value);

        (Dictionary<int, HashSet<int>> owners, Dictionary<int, Dictionary<int, int>> influence, double ms) Run(bool original)
        {
            disabled.SetValue(null, original);
            try
            {
                var args = new[] { settings, null };
                var watch = Stopwatch.StartNew();
                var owners = (Dictionary<int, HashSet<int>>)build.Invoke(null, args);
                return (owners, (Dictionary<int, Dictionary<int, int>>)args[1], watch.Elapsed.TotalMilliseconds);
            }
            finally
            {
                disabled.SetValue(null, false);
            }
        }

        try
        {
            foreach (var (name, set) in cases)
            {
                foreach (var field in fields)
                {
                    Set(field, saved[field]);
                }

                set();
                var faster = Run(original: false);
                var own = Run(original: true);
                Log.Message($"[BridgeTools] Faction Territories rebuild, {name}: Tweaks {faster.ms:F1} ms, original {own.ms:F1} ms, {own.owners.Count} claimed tiles");
                context.Check($"{name}: the faster rebuild didn't fail", !(bool)failed.GetValue(null));
                context.Check($"{name}: some tiles are claimed ({own.owners.Count})", own.owners.Count > 0);
                var ownersDiffer = DifferingTiles(own.owners, faster.owners, (a, b) => a.SetEquals(b));
                context.Check($"{name}: the same factions claim every tile ({own.owners.Count} tiles, {faster.owners.Count} from Tweaks; differing: {ownersDiffer})",
                    ownersDiffer == "none");
                var influenceDiffer = DifferingTiles(own.influence, faster.influence, (a, b) => a.Count == b.Count && a.All(pair => b.TryGetValue(pair.Key, out var count) && count == pair.Value));
                context.Check($"{name}: the same influence counts on every tile ({own.influence.Count} tiles, {faster.influence.Count} from Tweaks; differing: {influenceDiffer})",
                    influenceDiffer == "none");
            }
        }
        finally
        {
            foreach (var field in fields)
            {
                Set(field, saved[field]);
            }
        }

        return Task.CompletedTask;
    }

    // FactionTerritoriesLabelsOnRepaint: Tweaks' prefixes are on Faction Territories' world map postfixes, and the invasion
    // icons' runs only with a live, unresolved invasion and once a frame. Event.current is null outside OnGUI, which counts as
    // a repaint. The invasion is a bare FT_BaseInvasion world object, added and removed again, with no settlement.
    private static Task FactionTerritoriesWorldMapGuiScenario(
        ScenarioContext context
    )
    {
        var type = AccessTools.TypeByName("Ordo.Tweaks.FactionTerritoriesLabelsOnRepaint");
        var prefix = type == null ? null : AccessTools.Method(type, "Prefix_Invasions");
        var frame = type == null ? null : AccessTools.Field(type, "invasionsFrame");
        context.Check("found Tweaks' FactionTerritoriesLabelsOnRepaint", prefix != null && frame != null);
        if (prefix == null || frame == null)
        {
            return Task.CompletedTask;
        }

        foreach (var name in new[] { "FactionTerritories.Invasions.Patches_WorldLayer_MapMode_OnGUI_Invasions:Postfix", "FactionTerritories.WorldLayer_MapMode_OnGUI_FactionTerritoriesLabels:Postfix" })
        {
            context.Check($"Tweaks has a prefix on {name}", Harmony.GetPatchInfo(AccessTools.Method(name))?.Prefixes.Any(patch => patch.owner == ModId) == true);
        }

        bool Runs()
        {
            frame.SetValue(null, -1);
            return (bool)prefix.Invoke(null, null);
        }

        context.Check("with no invasion the icons don't run", !Runs());

        var invasion = WorldObjectMaker.MakeWorldObject(DefDatabase<WorldObjectDef>.GetNamed("FT_BaseInvasion"));
        invasion.Tile = Find.WorldObjects.Settlements.First().Tile;
        Find.WorldObjects.Add(invasion);
        try
        {
            context.Check("with a live invasion the icons run", Runs());
            context.Check("but only once a frame", !(bool)prefix.Invoke(null, null));
            Traverse.Create(invasion).Field("resolved").SetValue(true);
            context.Check("with the invasion resolved they don't", !Runs());
        }
        finally
        {
            invasion.Destroy();
        }

        return Task.CompletedTask;
    }

    // "none", or the count of tiles missing from either map or different, with a few of them
    private static string DifferingTiles<T>(
        Dictionary<int, T> expected,
        Dictionary<int, T> actual,
        Func<T, T, bool> same
    )
    {
        var differing = expected.Keys.Union(actual.Keys)
            .Where(tile => !expected.TryGetValue(tile, out var a) || !actual.TryGetValue(tile, out var b) || !same(a, b))
            .ToList();
        return differing.Count == 0 ? "none" : $"{differing.Count}, such as {string.Join(", ", differing.Take(5))}";
    }
}
