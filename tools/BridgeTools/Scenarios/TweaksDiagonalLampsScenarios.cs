using System.Linq;
using System.Threading.Tasks;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace Ordo.BridgeTools.Scenarios;

// DiagonalLampsGravship: a small ship (engine and pilot console on a 5x7 of substructure) with two walls on its east edge and a Directional
// Lights diagonal wall floodlight hanging outside each, off the substructure: one on its first wall, one (in a corner with
// no first wall) on its second. Building a Gravship from the engine runs the capture the launch does, without flying.
// With the setting on, both lamps are carried and the engine counts them as aboard; off, neither is (vanilla). The
// second-wall lamp is then respawned away from any wall, as it can land before its walls, and must keep its side.
public static partial class TweaksScenarios
{
    private const string DiagonalLampsMods = "Ludeon.RimWorld.Odyssey,Sugarcube.DirectionalLights.Framework,Sugarcube.DirectionalLights.Lamps";

    private static async Task DiagonalLampsGravshipScenario(
        ScenarioContext context,
        bool on
    )
    {
        var map = context.Map;
        var lampDef = Thing(context, "DLF_WallSpotlightDiagonal");
        if (lampDef == null)
            return;

        var engineCells = Enumerable.Range(-6, 5).SelectMany(x => Enumerable.Range(-2, 7).Select(z => context.Cell(x, z))).ToList();
        foreach (var cell in engineCells)
        {
            map.terrainGrid.SetFoundation(cell, TerrainDefOf.Substructure);
        }

        try
        {
            var engine = (Building_GravEngine)context.Build(ThingDefOf.GravEngine, -4, 0);
            // A ship needs a pilot console for its launch direction
            context.Build(ThingDefOf.PilotConsole, -4, 3);
            context.Build(ThingDefOf.Wall, -2, 0);
            context.Build(ThingDefOf.Wall, -2, -1);
            // Facing west: its first wall is the cell west of it
            var first = context.Build(lampDef, -1, 0, Rot4.West);
            // Facing south: no wall south, so it hangs on its second wall, clockwise from south: west
            var second = context.Build(lampDef, -1, -1, Rot4.South);

            var wantsSecond = AccessTools.PropertyGetter(second.GetType(), "WantsSecondWall");
            context.Check("the corner lamp hangs on its second wall", wantsSecond != null && (bool)wantsSecond.Invoke(second, null));
            context.Check("the lamps hang off the substructure",
                map.terrainGrid.FoundationAt(first.Position) == null && map.terrainGrid.FoundationAt(second.Position) == null);

            // Unbuilt: a frame on its first wall, and a blueprint in a corner on its second, its side noted in
            // DiagonalWallChoices as Directional Lights' designator does
            context.Build(ThingDefOf.Wall, -2, 2);
            context.Build(ThingDefOf.Wall, -2, 3);
            var frame = ThingMaker.MakeThing(lampDef.frameDef);
            frame.SetFactionDirect(Faction.OfPlayer);
            GenSpawn.Spawn(frame, context.Cell(-1, 2), map, Rot4.West);
            var choices = map.components.First(c => c.GetType().FullName == "DirectionalLights.DiagonalWallChoices");
            AccessTools.Method(choices.GetType(), "Set").Invoke(choices, new object[] { context.Cell(-1, 3), Rot4.South, true });
            var blueprint = GenConstruct.PlaceBlueprintForBuild(lampDef, context.Cell(-1, 3), map, Rot4.South, Faction.OfPlayer, null);
            var mountWantsSecond = AccessTools.Method(AccessTools.TypeByName("DirectionalLights.DiagonalWallMount"), "WantsSecondWall", new[] { typeof(Thing) });
            bool BlueprintWantsSecond() => (bool)mountWantsSecond.Invoke(null, new object[] { blueprint });
            context.Check("the corner blueprint hangs on its second wall", BlueprintWantsSecond());

            await WithSetting("DiagonalLampsGravship", on ? "true" : "false", () =>
            {
                var ship = new Gravship(engine);
                var things = ship.Things.ToList();
                context.Check($"{(on ? "" : "with the setting off, ")}the first-wall lamp {(on ? "flies" : "stays")}", things.Contains(first) == on);
                context.Check($"{(on ? "" : "with the setting off, ")}the second-wall lamp {(on ? "flies" : "stays")}", things.Contains(second) == on);
                context.Check($"the engine {(on ? "counts" : "doesn't count")} a hull lamp as aboard", engine.OnValidSubstructure(first) == on);
                context.Check($"{(on ? "" : "with the setting off, ")}the lamp frame {(on ? "flies" : "stays")}", things.Contains(frame) == on);
                context.Check($"{(on ? "" : "with the setting off, ")}the lamp blueprint {(on ? "flies" : "stays")}", things.Contains(blueprint) == on);

                if (on)
                {
                    // As at a landing site where the lamp spawns before its walls
                    second.DeSpawn(DestroyMode.WillReplace);
                    GenSpawn.Spawn(second, context.Cell(4, 4), map, Rot4.South);
                    context.Check("landing before its walls, the corner lamp keeps to its second wall", (bool)wantsSecond.Invoke(second, null));
                    // A blueprint's side is kept by cell, so it must be noted again where it lands
                    blueprint.DeSpawn(DestroyMode.WillReplace);
                    GenSpawn.Spawn(blueprint, context.Cell(4, 2), map, Rot4.South);
                    context.Check("landing elsewhere, the corner blueprint keeps to its second wall", BlueprintWantsSecond());
                }

                return Task.CompletedTask;
            });
        }
        catch (System.Exception e)
        {
            context.Check($"no exception: {e}", false);
        }
        finally
        {
            foreach (var cell in engineCells.Where(cell => map.terrainGrid.FoundationAt(cell) != null))
            {
                map.terrainGrid.RemoveFoundation(cell, doLeavings: false);
            }
        }
    }
}
