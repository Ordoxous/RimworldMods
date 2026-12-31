using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace Ordo.BridgeTools.Scenarios;

// KeepConvertingAway: Keep Converting's own check runs while one guide is in flying transporters, one in a caravan and one
// left behind for good. Then the first comes back and the check has them convert again.
public static partial class TweaksScenarios
{
    private static Task KeepConvertingAwayScenario(
        ScenarioContext context,
        bool on
    ) => WithSetting("KeepConvertingAway", on ? "true" : "false", () =>
    {
        var map = context.Map;
        var watcherType = AccessTools.TypeByName("KeepConverting.GameComponent_ConvertWatcher");
        var compType = AccessTools.TypeByName("KeepConverting.CompConvertAuto");
        var watcher = Current.Game.components.First(c => c.GetType() == watcherType);
        var tracked = (List<Pawn>)AccessTools.Field(watcherType, "trackedGuides").GetValue(watcher);
        var targetField = AccessTools.Field(compType, "convertTarget");
        var passengers = new ActiveTransporterInfo();
        TravellingTransporters flight = null;
        Caravan caravan = null;
        Pawn walker = null;
        Ideo other = null;
        var guides = new List<Pawn>();

        void Check()
        {
            AccessTools.Field(watcherType, "tickNow").SetValue(null, true);
            watcher.GameComponentTick();
        }

        try
        {
            var ideo = Faction.OfPlayer.ideos.PrimaryIdeo;
            other = IdeoGenerator.GenerateIdeo(new IdeoGenerationParms(Faction.OfPlayer.def));
            Find.IdeoManager.Add(other);
            var target = context.Colonist(6, 8);
            target.ideo.SetIdeo(other);
            var convert = DefDatabase<AbilityDef>.GetNamed("Convert");
            for (var i = 0; i < 3; i++)
            {
                var guide = context.Colonist(4 + i, 5);
                guide.ideo.SetIdeo(ideo);
                guide.abilities.GainAbility(convert);
                var comp = guide.AllComps.First(c => c.GetType() == compType);
                targetField.SetValue(comp, target);
                AccessTools.Field(compType, "convertIdeo").SetValue(comp, ideo);
                AccessTools.Method(watcherType, "RegisterPawn").Invoke(watcher, new object[] { guide });
                guides.Add(guide);
            }

            Pawn Target(Pawn guide) => (Pawn)targetField.GetValue(guide.AllComps.First(c => c.GetType() == compType));

            var flying = guides[0];
            walker = guides[1];
            var lost = guides[2];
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

            Check();
            Check();

            context.Check($"the guide in a shuttle {(on ? "keeps" : "loses")} the target", Target(flying) == target == on && tracked.Contains(flying) == on);
            context.Check($"the guide in a caravan {(on ? "keeps" : "loses")} the target", Target(walker) == target == on && tracked.Contains(walker) == on);
            context.Check("the guide left behind loses the target", Target(lost) == null && !tracked.Contains(lost));
            context.Check("each guide is listed once", tracked.Distinct().Count() == tracked.Count);

            passengers.innerContainer.Remove(flying);
            Find.WorldPawns.RemovePawn(flying);
            GenSpawn.Spawn(flying, context.Cell(4, 5), map);
            Check();
            var converting = flying.jobs.AllJobs().Any(job => job.ability?.def == convert && job.targetA.Thing == target);
            context.Check($"back on the map, the guide {(on ? "goes on converting" : "does nothing")}: {flying.CurJob}", converting == on);
        }
        catch (Exception e)
        {
            context.Fail($"threw {e}");
        }
        finally
        {
            foreach (var guide in guides)
                tracked.Remove(guide);
            passengers.innerContainer.Clear();
            if (flight is { Destroyed: false })
                flight.Destroy();
            if (caravan is { Destroyed: false })
            {
                caravan.RemovePawn(walker);
                caravan.Destroy();
            }
            if (other != null)
            {
                foreach (var pawn in map.mapPawns.AllPawnsSpawned.Where(p => p.Ideo == other).ToList())
                    pawn.ideo.SetIdeo(Faction.OfPlayer.ideos.PrimaryIdeo);
                Find.IdeoManager.Remove(other);
            }
        }

        return Task.CompletedTask;
    });
}
