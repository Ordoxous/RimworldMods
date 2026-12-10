using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace Ordo.BridgeTools.Scenarios;

// KeepInspectTabAcrossMaps: with a colonist's Gear tab open, selecting a colonist on another map switches maps and the Gear tab
// is still open; the pane's own per-frame check, run by hand, keeps it. With the setting off, vanilla's map switch closes it.
// The second map is an empty pocket map, as in NatureTab's scenarios.
public static partial class TweaksScenarios
{
    private static Task KeepInspectTabAcrossMapsScenario(
        ScenarioContext context,
        bool on
    )
    {
        var first = context.Map;
        var generator = new MapGeneratorDef
        {
            defName = "Ordo_TweaksInspectTabTestMap",
            genSteps = new List<GenStepDef>(),
            pocketMapProperties = new PocketMapProperties { biome = first.Biome }
        };
        foreach (var left in Find.Maps.Where(map => map.generatorDef?.defName == generator.defName).ToList())
        {
            Current.Game.DeinitAndRemoveMap(left, false);
        }

        var here = context.Colonist(0, 0);
        here.drafter.Drafted = false;
        Map second = null;
        Pawn there = null;
        return WithSetting("KeepInspectTabAcrossMaps", on ? "true" : "false", () =>
        {
            try
            {
                var parent = (PocketMapParent)WorldObjectMaker.MakeWorldObject(WorldObjectDefOf.PocketMap);
                parent.sourceMap = first;
                parent.Tile = first.Tile;
                parent.mapGenerator = generator;
                second = MapGenerator.GenerateMap(new IntVec3(15, 1, 15), parent, generator, null, null, isPocketMap: true);
                Find.World.pocketMaps.Add(parent);
                Current.Game.CurrentMap = first;

                there = PawnGenerator.GeneratePawn(PawnKindDefOf.Colonist, Faction.OfPlayer);
                GenSpawn.Spawn(there, second.Center, second);

                Find.Selector.ClearSelection();
                Find.Selector.Select(here, playSound: false);
                InspectPaneUtility.OpenTab(typeof(ITab_Pawn_Gear));
                var before = (MainTabWindow_Inspect)MainButtonDefOf.Inspect.TabWindow;
                context.Check($"the Gear tab is open on the first colonist (open: {before.OpenTabType?.Name ?? "none"})", before.OpenTabType == typeof(ITab_Pawn_Gear));

                Find.Selector.Select(there, playSound: false);
                context.Check("selecting the other colonist switched to their map", Find.CurrentMap == second && Find.Selector.IsSelected(there));
                var pane = (MainTabWindow_Inspect)MainButtonDefOf.Inspect.TabWindow;
                context.Check("the switch made a new inspect pane, as vanilla does", pane != before);
                // What the pane does each frame while it's open: closes a tab the selection doesn't have
                InspectPaneUtility.UpdateTabs(pane);
                var open = pane.OpenTabType?.Name ?? "none";
                if (on)
                {
                    context.Check($"the Gear tab is still open on the other map's colonist (open: {open})", pane.OpenTabType == typeof(ITab_Pawn_Gear));
                }
                else
                {
                    context.Check($"with the setting off, no tab is open (open: {open})", pane.OpenTabType == null);
                }
            }
            catch (Exception e)
            {
                context.Check($"the scenario threw {e}", false);
            }
            finally
            {
                Find.Selector.ClearSelection();
                if (second != null)
                {
                    Current.Game.CurrentMap = first;
                    if (there is { Destroyed: false })
                    {
                        there.Destroy();
                    }

                    PocketMapUtility.DestroyPocketMap(second);
                }

                (MainButtonDefOf.Inspect.TabWindow as MainTabWindow_Inspect)?.Reset();
                Find.MainTabsRoot.EscapeCurrentTab(false);
            }

            return Task.CompletedTask;
        });
    }
}
