using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace Ordo.BridgeTools.Scenarios;

// PrepareLandingHighlights: tiles near the colony are filtered and highlighted, then Prepare Landing's window goes away in each
// way it can: closed, minimized while the world map closes, and with Escape. Then a pilot console's destination picker opens, with
// the tiles still highlighted (on) or not (off). Needs a window, since headless draws nothing.
public static partial class TweaksScenarios
{
    private const string PrepareLandingMods = "Ludeon.RimWorld.Odyssey,m00nl1ght.unofficialupdates.preparelanding";

    private static bool EscapePressed(KeyCode key, ref bool __result)
    {
        __result = key == KeyCode.Escape;
        return false;
    }

    private static async Task PrepareLandingHighlightsScenario(
        ScenarioContext context,
        bool on
    )
    {
        var map = context.Map;
        var modType = AccessTools.TypeByName("PrepareLanding.PrepareLanding");
        var mod = AccessTools.Property(modType, "Instance").GetValue(null);
        var filter = AccessTools.Property(modType, "TileFilter").GetValue(mod);
        var highlighter = AccessTools.Property(modType, "TileHighlighter").GetValue(mod);
        var matching = (List<int>)AccessTools.Field(filter.GetType(), "_matchingTileIds").GetValue(filter);
        var highlighted = (List<int>)AccessTools.Field(highlighter.GetType(), "HighlightedTilesIds").GetValue(highlighter);
        var clear = AccessTools.Method(filter.GetType(), "ClearMatchingTiles");
        var highlight = AccessTools.Method(highlighter.GetType(), "HighlightTileList");
        var windowType = AccessTools.TypeByName("PrepareLanding.MainWindow");
        var escape = AccessTools.Method("PrepareLanding.Patches.PatchWorldUpdate:WorldUpdatePostFix");
        var window = (Window)AccessTools.Property(modType, "MainWindow").GetValue(mod);
        if (window == null)
        {
            window = (Window)System.Activator.CreateInstance(windowType, AccessTools.Property(modType, "GameData").GetValue(mod));
            AccessTools.Property(modType, "MainWindow").SetValue(mod, window);
        }

        void Call(string method, params object[] args) => AccessTools.Method(windowType, method).Invoke(window, args);

        var tiles = Enumerable.Range(0, map.Tile.Layer.TilesCount)
            .Where(i => i != map.Tile.tileId && Find.WorldGrid.ApproxDistanceInTiles(map.Tile, new PlanetTile(i, map.Tile.Layer)) < 6f)
            .Where((_, i) => i % 5 == 0).ToList();
        context.Check($"there are tiles near the colony: {tiles.Count}", tiles.Count > 5);

        void Filter()
        {
            clear.Invoke(filter, null);
            matching.AddRange(tiles);
            highlight.Invoke(highlighter, new object[] { matching });
        }

        void CheckKept(string when) => context.Check(
            $"{when}, the highlights are {(on ? "kept" : "cleared")}: {highlighted.Count} of {tiles.Count}", highlighted.Count == (on ? tiles.Count : 0));

        var cells = Enumerable.Range(-6, 5).SelectMany(x => Enumerable.Range(-2, 7).Select(z => context.Cell(x, z))).ToList();
        foreach (var cell in cells)
            map.terrainGrid.SetFoundation(cell, TerrainDefOf.Substructure);

        var harmony = new Harmony("Ordo.BridgeTools.PrepareLanding");
        var wasPaused = Find.TickManager.Paused;
        var mode = Find.World.renderer.wantedMode;
        var altitude = Find.WorldCameraDriver.altitude;
        try
        {
            context.Build(ThingDefOf.GravEngine, -4, 0);
            var console = context.Build(ThingDefOf.PilotConsole, -4, 3).TryGetComp<CompPilotConsole>();
            Find.TickManager.Pause();

            await WithSetting("PrepareLandingKeepHighlights", on ? "true" : "false", async () =>
            {
                async Task OpenWorld()
                {
                    CameraJumper.TryJump(CameraJumper.GetWorldTarget(console.parent));
                    await context.Frames(10);
                    await context.Soon("the planet is made", () => !LongEventHandler.AnyEventNowOrWaiting, 30);
                }

                await OpenWorld();
                Call("Show", false);
                await context.Frames(5);
                Filter();
                context.Check("the filter highlights its tiles", highlighted.Count == tiles.Count);
                window.Close();
                CheckKept("with the window closed");

                Call("Show", true);
                await context.Frames(5);
                Filter();
                Find.World.renderer.wantedMode = WorldRenderMode.None;
                await context.Frames(10);
                context.Check("the window closes with the world map", !Find.WindowStack.Windows.Any(w => w.GetType().Namespace.StartsWith("PrepareLanding")));
                CheckKept("with the world map closed");

                await OpenWorld();
                Call("Show", false);
                await context.Frames(5);
                Filter();
                harmony.Patch(AccessTools.Method(typeof(Input), nameof(Input.GetKeyDown), new[] { typeof(KeyCode) }),
                    prefix: new HarmonyMethod(typeof(TweaksScenarios), nameof(EscapePressed)));
                try
                {
                    escape.Invoke(null, null);
                }
                finally
                {
                    harmony.UnpatchAll(harmony.Id);
                }

                CheckKept("after Escape");
                context.Check($"after Escape, the filtered tiles are {(on ? "kept" : "forgotten")}", matching.Count == (on ? tiles.Count : 0));
                Find.World.renderer.wantedMode = WorldRenderMode.None;
                await context.Frames(5);

                console.StartChoosingDestination_NewTemp(launching: false);
                await context.Frames(10);
                context.Check("the destination picker is open", Find.TilePicker.Active);
                CheckKept("choosing a destination");
                foreach (var w in Find.WindowStack.Windows.Where(w => w is LudeonTK.EditWindow_Log || w.layer == WindowLayer.Dialog).ToList())
                    Find.WindowStack.TryRemove(w, false);
                Find.WorldCameraDriver.altitude = Find.WorldCameraDriver.desiredAltitude = 160f;
                await context.Frames(30);
                var layer = (WorldDrawLayer)AccessTools.Property(highlighter.GetType(), "HighlightedTilesWorldLayer").GetValue(highlighter);
                var alpha = AccessTools.Property(layer.GetType(), "Alpha");
                context.Check("the highlight layer is the current world's", map.Tile.Layer.WorldDrawLayers.Contains(layer));
                if (on)
                    await context.Soon("the highlights blink on", () => (float)alpha.GetValue(layer) > 0.9f, 10);
                await context.Screenshot(on ? "prepare_landing_on" : "prepare_landing_off");

                clear.Invoke(filter, null);
                context.Check("Clear Filtered Tiles clears them", highlighted.Count == 0 && matching.Count == 0);
            });
        }
        finally
        {
            Find.TilePicker.StopTargeting();
            Find.WindowStack.TryRemove(window, false);
            clear.Invoke(filter, null);
            Find.WorldCameraDriver.altitude = Find.WorldCameraDriver.desiredAltitude = altitude;
            Find.World.renderer.wantedMode = mode;
            if (!wasPaused && Find.TickManager.Paused)
                Find.TickManager.TogglePaused();
            foreach (var cell in cells.Where(cell => map.terrainGrid.FoundationAt(cell) != null))
                map.terrainGrid.RemoveFoundation(cell, doLeavings: false);
        }
    }
}
