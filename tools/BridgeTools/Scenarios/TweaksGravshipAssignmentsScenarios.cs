using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace Ordo.BridgeTools.Scenarios;

// GravshipKeepsAssignments: a small ship really takes off and lands (the controller's own two steps, without the cutscene),
// back on the same map, carrying a building for each owner. One owner is aboard, one in flying transporters, as a shuttle's
// passengers are, one in a caravan, and one was left behind for good.
public static partial class TweaksScenarios
{
    private static Task GravshipAssignmentsScenario(
        ScenarioContext context,
        string building,
        bool on
    )
    {
        var def = Thing(context, building);
        if (def == null)
            return Task.CompletedTask;

        return WithSetting("GravshipKeepsAssignments", on ? "true" : "false", () =>
        {
            var map = context.Map;
            var ship = CellRect.FromLimits(context.Cell(0, 0), context.Cell(12, 12));
            Caravan caravan = null;
            TravellingTransporters flight = null;
            var passengers = new ActiveTransporterInfo();
            Pawn walker = null;
            try
            {
                LayDeck(map, ship);
                var engine = (Building_GravEngine)context.Build(ThingDefOf.GravEngine, 3, 9);
                context.Build(ThingDefOf.PilotConsole, 8, 10);
                engine.ForceSubstructureDirty();

                var aboard = context.Colonist(6, 6);
                var flying = context.Colonist(7, 6);
                walker = context.Colonist(8, 6);
                var lost = context.Colonist(9, 6);
                var owners = new[] { aboard, flying, walker, lost };
                var comps = owners.Select((_, i) => context.Build(def, 1 + i * 3, 2).TryGetComp<CompAssignableToPawn>()).ToList();
                for (var i = 0; i < owners.Length; i++)
                    comps[i].TryAssignPawn(owners[i]);
                context.Check("each building starts with its owner", owners.Select((p, i) => comps[i].AssignedPawns.SequenceEqual(new[] { p })).All(b => b));

                flying.DeSpawn();
                passengers.innerContainer.TryAddOrTransfer(flying);
                Find.WorldPawns.PassToWorld(flying);
                flight = (TravellingTransporters)WorldObjectMaker.MakeWorldObject(WorldObjectDefOf.TravellingTransporters);
                flight.Tile = map.Tile;
                flight.destinationTile = map.Tile;
                flight.SetFaction(Faction.OfPlayer);
                Find.WorldObjects.Add(flight);
                flight.AddTransporter(passengers, justLeftTheMap: false);

                walker.DeSpawn();
                caravan = CaravanMaker.MakeCaravan(new[] { walker }, Faction.OfPlayer, map.Tile, addToWorldPawnsIfNotAlready: true);

                lost.DeSpawn();
                Find.WorldPawns.PassToWorld(lost);

                var situations = owners.Select(p => Find.WorldPawns.GetSituation(p)).ToList();
                context.Check($"the owners are where they should be: {string.Join(", ", situations)}",
                    situations.SequenceEqual(new[] { WorldPawnSituation.None, WorldPawnSituation.InTravelingTransportPod, WorldPawnSituation.CaravanMember, WorldPawnSituation.Free }));

                FlyAndLand(context, engine);

                context.Check("the buildings landed", comps.All(c => c.parent.Spawned && c.parent.Map == map));
                context.Check("the one aboard keeps theirs", comps[0].AssignedPawns.Contains(aboard));
                context.Check($"the one in a shuttle {(on ? "keeps" : "loses")} theirs", comps[1].AssignedPawns.Contains(flying) == on);
                context.Check($"the one in a caravan {(on ? "keeps" : "loses")} theirs", comps[2].AssignedPawns.Contains(walker) == on);
                context.Check("the one left behind loses theirs", !comps[3].AssignedPawns.Any());
                if (on)
                    context.Check("the owners know it too", comps[1].AssignedAnything(flying) && comps[2].AssignedAnything(walker));
            }
            catch (Exception e)
            {
                context.Fail($"threw {e}");
            }
            finally
            {
                passengers.innerContainer.Clear();
                if (flight is { Destroyed: false })
                    flight.Destroy();
                if (caravan is { Destroyed: false })
                {
                    caravan.RemovePawn(walker);
                    caravan.Destroy();
                }
                EndShortFlight(map, ship);
            }

            return Task.CompletedTask;
        });
    }

    // The ground deck lands first, so an owner upstairs isn't on any map yet when its buildings check
    private static Task LevelsGravshipAssignments(
        ScenarioContext context,
        bool on
    ) => WithSetting("GravshipKeepsAssignments", on ? "true" : "false", () =>
    {
        var map = context.Map;
        var level = new UpperLevel(context);
        var ship = CellRect.FromLimits(context.Cell(2, 2), context.Cell(13, 13));
        try
        {
            LayDeck(map, ship);
            LayDeck(level.Map, ship);
            var engine = (Building_GravEngine)context.Build(ThingDefOf.GravEngine, 4, 11);
            context.Build(ThingDefOf.PilotConsole, 8, 12);
            level.Build(ThingDef.Named("MF_SubGravEngine"), engine.Position);
            engine.ForceSubstructureDirty();

            var owner = context.Colonist(9, 4);
            var comp = context.Build(ThingDefOf.Bed, 11, 4).TryGetComp<CompAssignableToPawn>();
            comp.TryAssignPawn(owner);
            level.MoveHere(owner, context.Cell(9, 4));

            FlyAndLand(context, engine);

            context.Check($"the owner landed upstairs: {owner.Map}", owner.Spawned && owner.Map != map);
            context.Check("the bed landed", comp.parent.Spawned);
            context.Check($"they {(on ? "keep" : "lose")} their bed on the ground deck", comp.AssignedPawns.Contains(owner) == on);
        }
        catch (Exception e)
        {
            context.Fail($"threw {e}");
        }
        finally
        {
            EndShortFlight(map, ship);
            level.Dispose();
        }

        return Task.CompletedTask;
    });

    private static void LayDeck(
        Map map,
        CellRect ship
    )
    {
        foreach (var cell in ship)
            map.terrainGrid.SetFoundation(cell, TerrainDefOf.Substructure);
    }

    // Off the map and back to the same place
    private static void FlyAndLand(
        ScenarioContext context,
        Building_GravEngine engine
    )
    {
        var controller = Find.World.GetComponent<WorldComponent_GravshipController>();
        var takeoff = engine.Position;
        var ship = AccessTools.Method(typeof(WorldComponent_GravshipController), "RemoveGravshipFromMap").Invoke(controller, new object[] { engine });
        context.Check("the ship took off", !engine.Spawned);
        AccessTools.Method(typeof(WorldComponent_GravshipController), "PlaceGravship").Invoke(controller, new[] { ship, takeoff, context.Map });
        context.Check("the ship landed", engine.Spawned);
    }

    private static void EndShortFlight(
        Map map,
        CellRect ship
    )
    {
        // Left on when a takeoff or landing throws
        GravshipUtility.generatingGravship = false;
        GravshipPlacementUtility.placingGravship = false;
        Current.Game.Gravship = null;
        foreach (var cell in ship.Where(c => map.terrainGrid.FoundationAt(c) != null))
            map.terrainGrid.RemoveFoundation(cell, doLeavings: false);
    }
}
