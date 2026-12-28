using System;
using System.Linq;
using System.Threading.Tasks;
using HarmonyLib;
using Ordo.BridgeTools.Showcase;
using RimWorld;
using Verse;

namespace Ordo.BridgeTools.Scenarios;

// WorkstationsBeforeWallMounted: a wall lamp hangs over a stove's middle cell. With the virtual cursor on that cell, the game's
// own click handler selects the stove, then the lamp, then the stove again; with the setting off, the lamp comes first (vanilla).
// A lamp with no workstation in its cell is still selected.
public static partial class TweaksScenarios
{
    private static async Task WallMountedClickScenario(
        ScenarioContext context,
        bool on
    )
    {
        var lampDef = Thing(context, "WallLamp");
        var stoveDef = Thing(context, "FueledStove");
        if (lampDef == null || stoveDef == null)
            return;

        var stove = context.Build(stoveDef, 0, 0);
        context.Build(ThingDefOf.Wall, 0, 1);
        context.Build(ThingDefOf.Wall, 4, 1);
        // Facing north: its wall is the cell north of it
        var lamp = GenSpawn.Spawn(ThingMaker.MakeThing(lampDef), context.Cell(0, 0), context.Map, Rot4.North);
        lamp.SetFaction(Faction.OfPlayer);
        var alone = GenSpawn.Spawn(ThingMaker.MakeThing(lampDef), context.Cell(4, 0), context.Map, Rot4.North);
        alone.SetFaction(Faction.OfPlayer);
        context.Check("the lamp and the stove share the cell", stove.OccupiedRect().Contains(lamp.Position));

        var click = AccessTools.Method(typeof(Selector), "SelectUnderMouse");
        await WithSetting("WorkstationsBeforeWallMounted", on ? "true" : "false", async () =>
        {
            try
            {
                Find.Selector.ClearSelection();
                await PointAt(context, lamp);
                Thing first = on ? stove : lamp, second = on ? lamp : stove;
                foreach (var expected in new[] { first, second, first })
                {
                    click.Invoke(Find.Selector, null);
                    var selected = string.Join(", ", Find.Selector.SelectedObjects);
                    context.Check($"the click selects {expected} alone (selected: {selected})",
                        Find.Selector.SelectedObjects.Count == 1 && Find.Selector.IsSelected(expected));
                }

                await PointAt(context, alone);
                click.Invoke(Find.Selector, null);
                context.Check("a lamp away from any workstation is selected", Find.Selector.SelectedObjects.SequenceEqual(new object[] { alone }));
            }
            catch (Exception e)
            {
                context.Check($"no exception: {e}", false);
            }
            finally
            {
                ShowcaseStage.ClearHover();
                Find.Selector.ClearSelection();
            }
        });
    }

    private static async Task PointAt(
        ScenarioContext context,
        Thing thing
    )
    {
        Find.CameraDriver.JumpToCurrentMapLoc(thing.Position);
        await context.Step(2);
        var target = thing.Position.ToVector3Shifted();
        var position = target.MapToUIPosition();
        context.Check("RimBridge's virtual cursor is there", ShowcaseStage.SetHover(position));
        // Headless, the screen and the camera disagree on their height, which puts the cursor off by a fixed amount. UI y runs
        // down the screen, map z up it
        var cellsPerPixel = UI.UIToMapPosition(0f, 1f).z - UI.UIToMapPosition(0f, 0f).z;
        position.y += (UI.MouseMapPosition().z - target.z) / cellsPerPixel;
        ShowcaseStage.SetHover(position);
        context.Check($"the cursor is over {thing} (over {UI.MouseCell()}, wanted {thing.Position})", UI.MouseCell() == thing.Position);
    }
}
