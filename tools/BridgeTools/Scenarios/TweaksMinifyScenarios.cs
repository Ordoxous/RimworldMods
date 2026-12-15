using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Xml;
using RimWorld;
using Verse;

namespace Ordo.BridgeTools.Scenarios;

// MinifiableModBuildings.xml: the buildings it lists for one setting, read from the deployed patch file so the list isn't kept
// twice. Each that's loaded is minifiable in the category the patch gives it, has a mass, and (except small decor) can't be
// stolen once uninstalled. Then each is built, uninstalled and reinstalled on the test map; the runner fails the scenario on
// any error that logs. The patches apply at load, so there's no "off" scenario.
public static partial class TweaksScenarios
{
    private static async Task MinifiableModBuildings(
        ScenarioContext context,
        string key
    )
    {
        var listed = MinifyPatchDefs(context, key);
        if (listed == null)
        {
            return;
        }

        var loaded = listed.Where(entry => DefDatabase<ThingDef>.GetNamedSilentFail(entry.DefName) != null).ToList();
        // A mod list without these mods has nothing to check; the full one has them all
        context.Check($"{key} lists buildings: {loaded.Count} of {listed.Count} are loaded", listed.Count > 0);
        foreach (var (defName, category, notStealable) in loaded)
        {
            var def = DefDatabase<ThingDef>.GetNamed(defName);
            var categories = def.thingCategories?.Select(thingCategory => thingCategory.defName).ToList() ?? new List<string>();
            context.Check($"{defName} can be uninstalled: minifiedDef={def.minifiedDef?.defName ?? "none"}", def.Minifiable);
            context.Check($"{defName} is in {category} once: [{string.Join(", ", categories)}]", categories.Count(c => c == category) == 1);
            context.Check($"{defName} has a mass: {def.GetStatValueAbstract(StatDefOf.Mass)}", def.statBases?.Any(stat => stat.stat == StatDefOf.Mass && stat.value > 0f) == true);
            if (notStealable)
            {
                context.Check($"{defName} can't be stolen", !def.stealable);
            }

            if (!def.Minifiable)
            {
                continue;
            }

            Building building = null;
            MinifiedThing minified = null;
            try
            {
                building = context.Build(def, 0, 0);
                var rotation = building.Rotation;
                minified = building.Uninstall();
                context.Check($"{defName} uninstalled into a {minified?.def.defName ?? "nothing"}", minified is { Spawned: true } && minified.InnerThing == building);
                if (minified == null)
                {
                    continue;
                }

                minified.InnerThing = null;
                minified.Destroy();
                minified = null;
                GenSpawn.Spawn(building, context.Cell(0, 0), context.Map, rotation);
                context.Check($"{defName} reinstalled", building.Spawned);
                await context.Step(1);
            }
            catch (System.Exception exception) when (exception is not System.OperationCanceledException)
            {
                context.Fail($"{defName} threw {exception.GetType().Name}: {exception.Message} at {exception.StackTrace?.Split('\n').FirstOrDefault()?.Trim()}");
            }
            finally
            {
                DestroyIfLeft(minified);
                DestroyIfLeft(building);
            }
        }
    }

    private static void DestroyIfLeft(
        Thing thing
    )
    {
        if (thing is { Destroyed: false })
        {
            thing.Destroy();
        }
    }

    // (defName, category, can't be stolen) for each building the setting's patch lists
    private static List<(string DefName, string Category, bool NotStealable)> MinifyPatchDefs(
        ScenarioContext context,
        string key
    )
    {
        var mod = LoadedModManager.RunningMods.FirstOrDefault(pack => pack.PackageId == "ordo.tweaks");
        var path = mod == null ? null : Directory.GetFiles(mod.RootDir, "MinifiableModBuildings.xml", SearchOption.AllDirectories).FirstOrDefault();
        context.Check($"found Tweaks' MinifiableModBuildings.xml: {path ?? "no"}", path != null);
        if (path == null)
        {
            return null;
        }

        var doc = new XmlDocument();
        doc.Load(path);
        var group = doc.SelectSingleNode($"//Operation[key='{key}']");
        context.Check($"the patch has a {key} section", group != null);
        if (group == null)
        {
            return null;
        }

        var notStealable = group.SelectNodes(".//Operation[value/stealable]/xpath").Cast<XmlNode>()
            .SelectMany(node => DefNames(node.InnerText)).ToHashSet();
        return group.SelectNodes(".//Operation[value/minifiedDef]").Cast<XmlNode>()
            .SelectMany(operation =>
            {
                var category = operation.SelectSingleNode("value/thingCategories/li").InnerText.Trim();
                return DefNames(operation.SelectSingleNode("xpath").InnerText).Select(defName => (defName, category, notStealable.Contains(defName)));
            })
            .ToList();
    }

    private static IEnumerable<string> DefNames(
        string xpath
    ) =>
        System.Text.RegularExpressions.Regex.Matches(xpath, "defName=\"([^\"]+)\"").Cast<System.Text.RegularExpressions.Match>().Select(match => match.Groups[1].Value);
}
