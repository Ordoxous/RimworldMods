using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Xml;
using Ordo.Tweaks;
using RimWorld;
using Verse;

namespace Ordo.BridgeTools.Scenarios;

// BoxedBuildings: every loaded building that Tweaks' patches make minifiable, read from the deployed patches, lies in its box on the
// map for 600 ticks: once never spawned, as when it's loaded in its box, and once boxed while it was powered and fueled.
public static partial class TweaksScenarios
{
    private static async Task BoxedBuildingsIdle(ScenarioContext context)
    {
        var defs = DefsMadeMinifiable();
        context.Check($"there are buildings to box: {defs.Count}", defs.Count > 0);
        var unmarked = defs.Where(def => !def.HasModExtension<IdleWhileBoxed>()).Select(def => def.defName).ToList();
        context.Check($"all are marked as idle in their box: {(unmarked.Count == 0 ? "yes" : "not " + string.Join(", ", unmarked))}", unmarked.Count == 0);
        foreach (var problem in await BoxedProblems(context, defs))
            context.Fail(problem);
    }

    private static List<ThingDef> DefsMadeMinifiable()
    {
        var names = new SortedSet<string>();
        var mod = LoadedModManager.RunningMods.First(pack => pack.PackageId == "ordo.tweaks");
        foreach (var path in Directory.GetFiles(Path.Combine(mod.RootDir, "Patches"), "*.xml", SearchOption.AllDirectories))
        {
            var doc = new XmlDocument();
            doc.Load(path);
            foreach (XmlNode operation in doc.SelectNodes("//Operation[value/minifiedDef]"))
                names.UnionWith(DefNames(operation.SelectSingleNode("xpath").InnerText));
        }

        return names.Select(DefDatabase<ThingDef>.GetNamedSilentFail).Where(def => def is { Minifiable: true }).ToList();
    }

    // What went wrong in the boxes: errors while they ticked, fuel used, or one that's gone
    private static async Task<List<string>> BoxedProblems(ScenarioContext context, List<ThingDef> defs)
    {
        var problems = new List<string>();
        var boxes = new List<(string Name, MinifiedThing Box, float Fuel)>();
        float Fuel(Thing thing) => thing?.TryGetComp<CompRefuelable>()?.Fuel ?? 0f;

        void Put(string name, Func<Building> make)
        {
            Building building = null;
            try
            {
                building = make();
                var box = building.MakeMinified();
                GenSpawn.Spawn(box, context.Cell(-12 + boxes.Count % 25, -13 + boxes.Count / 25), context.Map);
                boxes.Add((name, box, Fuel(building)));
            }
            catch (Exception e)
            {
                DestroyIfLeft(building);
                problems.Add($"{name}: can't be boxed, {e.GetType().Name}: {e.Message}");
            }
        }

        foreach (var def in defs)
        {
            Put($"{def.defName}, never placed", () => (Building)ThingMaker.MakeThing(def, GenStuff.DefaultStuffFor(def)));
            Put($"{def.defName}, boxed while running", () =>
            {
                var building = context.Build(def, 0, 4);
                if (building.TryGetComp<CompRefuelable>() is { } refuelable)
                    refuelable.Refuel(refuelable.Props.fuelCapacity);
                if (building.TryGetComp<CompPowerTrader>() is { } power)
                    power.PowerOn = true;
                return building;
            });
        }

        await context.Step(600);
        foreach (var (name, box, fuel) in boxes)
        {
            var error = Log.Messages.FirstOrDefault(message => message.type == LogMessageType.Error && message.text.Contains(box.ThingID + " "))?.text;
            if (error != null)
            {
                var at = error.Split('\n').Select(line => line.Trim()).FirstOrDefault(line => line.StartsWith("at "));
                problems.Add($"{name}: {error.Split('\n')[0]} {at}");
            }

            if (box.Destroyed)
                problems.Add($"{name}: gone");
            else if (Fuel(box.InnerThing) < fuel)
                problems.Add($"{name}: fuel went from {fuel} to {Fuel(box.InnerThing)}");
            // Not destroyed: Dubs Bad Hygiene's septic tank throws when one that was never placed is
            if (box.Spawned)
                box.DeSpawn();
        }

        return problems;
    }
}
