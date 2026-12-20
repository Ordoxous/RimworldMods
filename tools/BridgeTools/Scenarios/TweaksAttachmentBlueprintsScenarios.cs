using System.Linq;
using System.Threading.Tasks;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace Ordo.BridgeTools.Scenarios;

// AttachmentBlueprintsGravship: a small ship (engine and pilot console on a 5x7 of substructure) with two walls on its east
// edge, and outside each, off the substructure, an unbuilt wall lamp: a blueprint on one, a frame on the other. Building a
// Gravship from the engine runs the capture the launch does, without flying. With the setting on, both come along and the
// engine counts them as aboard; off, neither does (vanilla).
public static partial class TweaksScenarios
{
    private static async Task AttachmentBlueprintsGravshipScenario(
        ScenarioContext context,
        bool on
    )
    {
        var map = context.Map;
        var lampDef = Thing(context, "WallLamp");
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
            // Facing west: its wall is the cell west of it
            var blueprint = GenConstruct.PlaceBlueprintForBuild(lampDef, context.Cell(-1, 0), map, Rot4.West, Faction.OfPlayer, null);
            var frame = ThingMaker.MakeThing(lampDef.frameDef);
            frame.SetFactionDirect(Faction.OfPlayer);
            GenSpawn.Spawn(frame, context.Cell(-1, -1), map, Rot4.West);

            context.Check("the unbuilt lamps are off the substructure",
                map.terrainGrid.FoundationAt(blueprint.Position) == null && map.terrainGrid.FoundationAt(frame.Position) == null);
            context.Check("both hang on a wall", GenConstruct.GetWallAttachedTo(blueprint) != null && GenConstruct.GetWallAttachedTo(frame) != null);

            await WithSetting("AttachmentBlueprintsGravship", on ? "true" : "false", () =>
            {
                var things = new Gravship(engine).Things.ToList();
                var prefix = on ? "" : "with the setting off, ";
                context.Check($"{prefix}the lamp blueprint {(on ? "flies" : "stays")}", things.Contains(blueprint) == on);
                context.Check($"{prefix}the lamp frame {(on ? "flies" : "stays")}", things.Contains(frame) == on);
                context.Check($"the engine {(on ? "counts" : "doesn't count")} the blueprint as aboard", engine.OnValidSubstructure(blueprint) == on);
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
