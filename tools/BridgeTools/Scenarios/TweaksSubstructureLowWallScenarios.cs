using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using RimWorld;
using Verse;

namespace Ordo.BridgeTools.Scenarios;

// SubstructureUnderLowWalls: substructure placed and built under a barricade (vanilla) and, with VFE Medieval 2, a low castle
// wall, which both stay standing; with the setting off both are refused again. The engine stands on its own substructure,
// laid directly and removed afterwards, since stage cleanup only restores the top terrain.
public static partial class TweaksScenarios
{
    private static async Task SubstructureUnderLowWallsScenario(
        ScenarioContext context,
        bool on
    )
    {
        var map = context.Map;
        var substructure = TerrainDefOf.Substructure;
        var engineCells = Enumerable.Range(-6, 5).SelectMany(x => Enumerable.Range(-2, 5).Select(z => context.Cell(x, z))).ToList();
        foreach (var cell in engineCells)
        {
            map.terrainGrid.SetFoundation(cell, substructure);
        }

        var built = new List<IntVec3>();
        try
        {
            context.Build(ThingDefOf.GravEngine, -4, 0);
            var walls = new List<Thing> { context.Build(ThingDefOf.Barricade, 1, 0) };
            if (DefDatabase<ThingDef>.GetNamedSilentFail("VFEM2_LowCastleWall") is { } lowCastleWall)
            {
                walls.Add(context.Build(lowCastleWall, 2, 0));
            }

            await WithSetting("SubstructureUnderLowWalls", on ? "true" : "false", async () =>
            {
                foreach (var wall in walls)
                {
                    var report = GenConstruct.CanPlaceBlueprintAt(substructure, wall.Position, Rot4.North, map);
                    if (on)
                        context.Check($"substructure can go under the {wall.def.label}: {report.Reason}", report.Accepted);
                    // Vanilla already allows it under a low wall that doesn't cover the floor, such as the barricade
                    else if (!wall.def.CoexistsWithFloors)
                        context.Check($"with the setting off, substructure under the {wall.def.label} is refused: {report.Reason}", !report.Accepted);
                }

                if (!on || walls.Any(wall => !GenConstruct.CanPlaceBlueprintAt(substructure, wall.Position, Rot4.North, map).Accepted))
                    return;

                foreach (var wall in walls)
                {
                    var offset = wall.Position - context.Cell(0, 0);
                    context.Blueprint(substructure, offset.x, offset.z);
                    built.Add(wall.Position);
                }

                context.Place(ThingDefOf.Steel, 0, 2, stackCount: 4 * walls.Count);
                context.Place(ThingDefOf.GravlitePanel, 1, 2, stackCount: walls.Count);
                var worker = context.Worker(-1, 2, WorkTypeDefOf.Construction);
                worker.skills.GetSkill(SkillDefOf.Construction).Level = 10;

                await context.Until("substructure is built under every low wall",
                    () => walls.All(wall => map.terrainGrid.FoundationAt(wall.Position) == substructure), 20000);

                foreach (var wall in walls)
                {
                    context.Check($"the {wall.def.label} still stands", wall.Spawned && !wall.Destroyed);
                }
            });
        }
        finally
        {
            foreach (var cell in engineCells.Concat(built).Where(cell => map.terrainGrid.FoundationAt(cell) != null))
            {
                map.terrainGrid.RemoveFoundation(cell, doLeavings: false);
            }
        }
    }
}
