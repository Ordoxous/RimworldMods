using System;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Ordo.BridgeTools.Scenarios;

// UnreachableConstructionAlert, rebuilt from the report: a wall lamp blueprint against a wall, on a cell an impassable building
// that doesn't fill it already covers (an ammo hub in the save; here a Core building picked by those traits). A builder delivers
// the materials, from beside it, and the frame then can't be built, since a wall attachment is built from its own cell. Beside
// it, a lamp on a free cell (reachable) and a stool walled in on all sides (no neighbour to stand on). The alert reaches Tweaks
// by name, so BridgeTools needs no reference to it.
public static partial class TweaksScenarios
{
    private const string UnreachableAlertType = "Ordo.Tweaks.Alert_UnreachableConstruction";

    private static async Task UnreachableConstructionScenario(
        ScenarioContext context,
        bool on
    )
    {
        var alertType = GenTypes.GetTypeInAnyAssembly(UnreachableAlertType);
        context.Check($"{UnreachableAlertType} exists", alertType != null);
        if (alertType == null)
            return;

        // No Core building is impassable without filling its cell (checked 2026-12-13), so the column, a quarter full and
        // normally pass-through, stands in for the modded one while the scenario runs
        var blocker = DefDatabase<ThingDef>.GetNamed("Column");
        var passability = blocker.passability;
        blocker.passability = Traversability.Impassable;
        Building column = null;
        try
        {
            column = await BuildBlockedLamp(context, alertType, on, blocker);
        }
        finally
        {
            if (column is { Destroyed: false })
                column.Destroy();
            blocker.passability = passability;
        }
    }

    private static async Task<Building> BuildBlockedLamp(
        ScenarioContext context,
        Type alertType,
        bool on,
        ThingDef blocker
    )
    {
        var lampDef = DefDatabase<ThingDef>.GetNamed("WallLamp");
        var stoolDef = DefDatabase<ThingDef>.GetNamed("Stool");
        var wallDef = ThingDefOf.Wall;
        var map = context.Map;

        // The reported case: wall to the west, the blocker in front of it, the lamp on the blocker facing the wall
        context.Build(wallDef, -1, 0);
        var column = context.Build(blocker, 0, 0);
        var placing = GenConstruct.CanPlaceBlueprintAt(lampDef, context.Cell(0, 0), Rot4.West, map);
        context.Check($"vanilla lets a wall lamp go on the impassable column's cell ({placing.Reason})", placing.Accepted);
        var blockedLamp = context.Blueprint(lampDef, 0, 0, rotation: Rot4.West);

        context.Build(wallDef, -1, 4);
        var freeLamp = context.Blueprint(lampDef, 0, 4, rotation: Rot4.West);

        var ring = CellRect.CenteredOn(context.Cell(6, -4), 1);
        var roofs = ring.Cells.ToDictionary(cell => cell, cell => cell.GetRoof(map));
        foreach (var cell in GenAdj.CellsAdjacent8Way(new TargetInfo(context.Cell(6, -4), map)))
        {
            var offset = cell - context.Cell(0, 0);
            context.Build(wallDef, offset.x, offset.z);
        }

        var walledStool = context.Blueprint(stoolDef, 6, -4, ThingDefOf.WoodLog);

        try
        {
            await AlertChecks(context, alertType, on, lampDef, blockedLamp, freeLamp, walledStool);
        }
        finally
        {
            // The walled-in cell is a room, which the game roofs
            foreach (var (cell, roof) in roofs)
            {
                map.roofGrid.SetRoof(cell, roof);
            }

            // Built during the scenario, so not in what the stage spawned and cleans up
            foreach (var built in new[] { context.Cell(0, 0), context.Cell(0, 4) }.SelectMany(cell => cell.GetThingList(map).Where(thing => thing.def == lampDef).ToList()))
            {
                built.Destroy();
            }
        }

        return column;
    }

    private static async Task AlertChecks(
        ScenarioContext context,
        Type alertType,
        bool on,
        ThingDef lampDef,
        Thing blockedLamp,
        Thing freeLamp,
        Thing walledStool
    )
    {
        var map = context.Map;
        var unreachable = alertType.GetMethod("Unreachable", BindingFlags.Public | BindingFlags.Static)!;
        var worker = context.Worker(3, 3, WorkTypeDefOf.Construction);
        worker.skills.GetSkill(SkillDefOf.Construction).Level = 10;
        context.Place(ThingDefOf.Steel, 4, 2, stackCount: 75);

        // The materials go in from beside it, so the blueprint becomes a frame; then nobody can stand in its cell
        await context.Until("the blocked lamp's materials are delivered and it's a frame", () => FrameAt(map, context.Cell(0, 0), lampDef) != null, 5000);
        var blockedFrame = FrameAt(map, context.Cell(0, 0), lampDef);
        // Not built: the builder keeps taking the blocked frame, nearer, failing and waiting, as in the report
        await context.Until("the free lamp's materials are delivered", () => FrameAt(map, context.Cell(0, 4), lampDef) != null || context.Cell(0, 4).GetThingList(map).Any(thing => thing.def == lampDef), 5000);
        var freeFrame = FrameAt(map, context.Cell(0, 4), lampDef);

        var found = ((System.Collections.Generic.IEnumerable<Thing>)unreachable.Invoke(null, new object[] { map })).ToList();
        context.Check($"the blocked lamp's frame can't be reached (found: {Describe(found)})", blockedFrame != null && found.Contains(blockedFrame));
        context.Check("the walled-in stool can't be reached", found.Contains(walledStool));
        context.Check($"the free lamp isn't listed (a frame now: {freeFrame != null})", !found.Contains(freeLamp) && !found.Any(thing => thing.Position == context.Cell(0, 4)));

        await WithSetting("UnreachableConstructionAlert", on ? "true" : "false", async () =>
        {
            var alert = (Alert)Activator.CreateInstance(alertType);
            var first = alert.GetReport();
            context.Check("the alert waits before reporting a build out of reach", !first.active);

            var wait = (int)alertType.GetField("ReportAfterTicks").GetValue(null);
            await context.Step(wait + 300);
            var report = alert.GetReport();
            var culprits = report.AllCulprits?.Where(target => target.HasThing).Select(target => target.Thing).ToList() ?? new System.Collections.Generic.List<Thing>();
            if (on)
            {
                context.Check($"the alert is up after {wait} ticks", report.active);
                context.Check($"it lists the blocked lamp and the walled-in stool (lists: {Describe(culprits)})", culprits.Contains(blockedFrame) && culprits.Contains(walledStool) && culprits.Count == 2);
                var explanation = alert.GetExplanation().Resolve();
                context.Check($"the explanation gives the lamp's reason: {explanation}", explanation.Contains("Ordo_Tweaks_UnreachableOwnCell".Translate().Resolve()));

                walledStool.SetForbidden(true);
                await context.Step(300);
                var afterForbid = alert.GetReport().AllCulprits?.Select(target => target.Thing).ToList();
                context.Check("forbidding the stool takes it off the list", afterForbid != null && !afterForbid.Contains(walledStool));

                blockedFrame?.Destroy(DestroyMode.Cancel);
                walledStool.Destroy();
                await context.Step(300);
                context.Check("with both gone, the alert clears", !alert.GetReport().active);
            }
            else
            {
                context.Check("with the setting off, the alert stays down", !report.active);
            }
        });
    }

    // MultiFloors: on a level above, a builder walled into a corner, a stool in the open by the stair's exit and a stool walled
    // in on all sides. The open one is out of the level builder's reach, but the ground builder can take the stairs to it, so
    // only the walled-in one is listed; once the ground builder is on "Lock floor" (MultiFloors' own gizmo), both are.
    private static Task LevelsUnreachableConstruction(
        ScenarioContext context
    )
    {
        var unreachable = GenTypes.GetTypeInAnyAssembly(UnreachableAlertType)?.GetMethod("Unreachable", BindingFlags.Public | BindingFlags.Static);
        context.Check($"{UnreachableAlertType}.Unreachable exists", unreachable != null);
        if (unreachable == null)
            return Task.CompletedTask;

        var stoolDef = DefDatabase<ThingDef>.GetNamed("Stool");
        var groundBuilder = context.Worker(3, 3, WorkTypeDefOf.Construction);
        using var level = new UpperLevel(context);
        if (level.Map == null)
            return Task.CompletedTask;

        var walls = ThingDefOf.Wall;
        foreach (var cell in GenAdj.CellsAdjacent8Way(new TargetInfo(context.Cell(12, 12), level.Map)))
        {
            level.Build(walls, cell);
        }

        var levelBuilder = context.Worker(4, 3, WorkTypeDefOf.Construction);
        level.MoveHere(levelBuilder, context.Cell(12, 12));

        foreach (var cell in GenAdj.CellsAdjacent8Way(new TargetInfo(context.Cell(4, 11), level.Map)))
        {
            level.Build(walls, cell);
        }

        var openStool = GenConstruct.PlaceBlueprintForBuild(stoolDef, context.Cell(9, 9), level.Map, Rot4.North, Faction.OfPlayer, ThingDefOf.WoodLog);
        var walledStool = GenConstruct.PlaceBlueprintForBuild(stoolDef, context.Cell(4, 11), level.Map, Rot4.North, Faction.OfPlayer, ThingDefOf.WoodLog);

        var found = ((System.Collections.Generic.IEnumerable<Thing>)unreachable.Invoke(null, new object[] { level.Map })).ToList();
        context.Check($"the walled-in stool upstairs is listed (found: {Describe(found)})", found.Contains(walledStool));
        context.Check("the open stool upstairs isn't: the ground builder can take the stairs to it", !found.Contains(openStool));

        var gizmo = (Command_Toggle)AccessTools.Method("MultiFloors.GizmoFactory:StayOnCurrentMap").Invoke(null, new object[] { groundBuilder, 1f });
        gizmo.toggleAction();
        context.Check("the ground builder is on Lock floor", gizmo.isActive());
        found = ((System.Collections.Generic.IEnumerable<Thing>)unreachable.Invoke(null, new object[] { level.Map })).ToList();
        context.Check($"with the ground builder on Lock floor, the open stool is listed too (found: {Describe(found)})", found.Contains(openStool) && found.Contains(walledStool));
        gizmo.toggleAction();
        return Task.CompletedTask;
    }

    private static Frame FrameAt(
        Map map,
        IntVec3 cell,
        ThingDef built
    ) => cell.GetThingList(map).OfType<Frame>().FirstOrDefault(frame => frame.def.entityDefToBuild == built);

    private static string Describe(
        System.Collections.Generic.IEnumerable<Thing> things
    ) => string.Join(", ", things.Select(thing => $"{thing.LabelShort} at {thing.Position}"));
}
