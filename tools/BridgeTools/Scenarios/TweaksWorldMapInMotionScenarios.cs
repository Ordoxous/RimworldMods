using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace Ordo.BridgeTools.Scenarios;

// WorldMapInMotionGravship: a gravship halfway through a flight, seen on the planet from close up. World Map in Motion's spark
// (the white starburst) is recorded as it's drawn, and compared with where vanilla draws the ship's marker. On, they're at the
// same place; off, the spark is away from it (the mod's own behaviour). Needs a window, since headless draws nothing.
public static partial class TweaksScenarios
{
    private static readonly List<(Vector3 Pos, float Alt)> SparksDrawn = new();
    private static Material sparkMaterial;

    private static void RecordSpark(Vector3 pos, float alt, Material m)
    {
        if (m == sparkMaterial)
            SparksDrawn.Add((pos, alt));
    }

    private static async Task WorldMapInMotionGravshipScenario(
        ScenarioContext context,
        bool on
    )
    {
        var map = context.Map;
        var draw = AccessTools.Method(AccessTools.TypeByName("WorldMapLife.U"), "Draw",
            new[] { typeof(Vector3), typeof(float), typeof(float), typeof(Material), typeof(float), typeof(Color) });
        sparkMaterial = AccessTools.Field(AccessTools.TypeByName("WorldMapLife.WMLAssets"), "Spark")?.GetValue(null) as Material;
        var glowMaterial = AccessTools.Field(AccessTools.TypeByName("WorldMapLife.WMLAssets"), "Glow")?.GetValue(null) as Material;
        context.Check("World Map in Motion's drawing method, spark and glow exist", draw != null && sparkMaterial != null && glowMaterial != null);
        if (draw == null || sparkMaterial == null || glowMaterial == null)
            return;

        var cells = Enumerable.Range(-6, 5).SelectMany(x => Enumerable.Range(-2, 7).Select(z => context.Cell(x, z))).ToList();
        foreach (var cell in cells)
        {
            map.terrainGrid.SetFoundation(cell, TerrainDefOf.Substructure);
        }

        var harmony = new Harmony("Ordo.BridgeTools.WorldMapInMotion");
        var wasPaused = Find.TickManager.Paused;
        var mode = Find.World.renderer.wantedMode;
        var altitude = Find.WorldCameraDriver.altitude;
        Gravship ship = null;
        try
        {
            var engine = (Building_GravEngine)context.Build(ThingDefOf.GravEngine, -4, 0);
            context.Build(ThingDefOf.PilotConsole, -4, 3);
            Find.TickManager.Pause();

            var from = map.Tile;
            var destination = Enumerable.Range(0, from.Layer.TilesCount)
                .Select(i => new PlanetTile(i, from.Layer))
                .First(tile => Find.WorldGrid.ApproxDistanceInTiles(from, tile) is > 25f and < 30f);
            ship = (Gravship)WorldObjectMaker.MakeWorldObject(WorldObjectDefOf.Gravship, new Gravship(engine));
            ship.SetFaction(Faction.OfPlayer);
            ship.Tile = from;
            ship.destinationTile = destination;
            Find.WorldObjects.Add(ship);
            ship.traveledPct = 0.5f;

            await WithSetting("WorldMapInMotionGravship", on ? "true" : "false", async () =>
            {
                CameraJumper.TryJump(ship);
                // The jump goes to the ship's tile, which stays the one it launched from
                Find.WorldCameraDriver.JumpTo(ship.DrawPos);
                Find.WorldCameraDriver.altitude = Find.WorldCameraDriver.desiredAltitude = 140f;
                // The planet is drawn after a long event the first time it's opened
                await Task.Delay(500);
                for (var i = 0; i < 100 && LongEventHandler.AnyEventNowOrWaiting; i++)
                {
                    await Task.Delay(100);
                }

                // The log and startup dialogs would cover the ship in the screenshot. Closing Vanilla Expanded Framework's
                // dialog about a new faction opens the one for the next faction
                for (var i = 0; i < 50; i++)
                {
                    var window = Find.WindowStack.Windows.FirstOrDefault(w => w is LudeonTK.EditWindow_Log || w.layer == WindowLayer.Dialog);
                    if (window == null)
                        break;
                    Find.WindowStack.TryRemove(window, false);
                }

                await Task.Delay(1500);
                SparksDrawn.Clear();
                harmony.Patch(draw, prefix: new HarmonyMethod(typeof(TweaksScenarios), nameof(RecordSpark)));
                await Task.Delay(500);
                var suppress = ScreenshotTaker.suppressMessage;
                ScreenshotTaker.suppressMessage = true;
                ScreenshotTaker.TakeNonSteamShot(on ? "gravship_spark_on" : "gravship_spark_off");
                await Task.Delay(1500);
                ScreenshotTaker.suppressMessage = suppress;

                context.Check("the spark was drawn", SparksDrawn.Count > 0);
                if (SparksDrawn.Count == 0)
                    return;
                var tileSize = Find.WorldGrid.AverageTileSize;
                var (pos, alt) = SparksDrawn[^1];
                var along = Vector3.Distance(pos, ship.DrawPos) / tileSize;
                var up = alt / tileSize;
                context.Check($"the spark is {(on ? "on" : "away from")} the marker: {along:0.00} tiles along the ground, {up:0.00} up",
                    on ? along < 0.05f && up < 0.2f : along > 1f && up > 1f);

                // Near the end, a glow ahead of the ship as it lands, 0.04 above the effects' height
                ship.traveledPct = 0.98f;
                await Task.Delay(300);
                SparksDrawn.Clear();
                sparkMaterial = glowMaterial;
                await Task.Delay(300);
                context.Check("glows were drawn", SparksDrawn.Count > 0);
                var onMarker = SparksDrawn.Any(g => Mathf.Abs(g.Alt - 0.04f) < 0.0001f && Vector3.Distance(g.Pos, ship.DrawPos) / tileSize < 0.05f);
                context.Check($"the landing glow is {(on ? "on" : "away from")} the marker", onMarker == on);
            });
        }
        finally
        {
            harmony.UnpatchAll(harmony.Id);
            if (ship != null && Find.WorldObjects.Contains(ship))
                Find.WorldObjects.Remove(ship);
            Find.WorldCameraDriver.altitude = Find.WorldCameraDriver.desiredAltitude = altitude;
            Find.World.renderer.wantedMode = mode;
            if (!wasPaused && Find.TickManager.Paused)
                Find.TickManager.TogglePaused();
            foreach (var cell in cells.Where(cell => map.terrainGrid.FoundationAt(cell) != null))
            {
                map.terrainGrid.RemoveFoundation(cell, doLeavings: false);
            }
        }
    }
}
