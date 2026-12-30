using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Verse;

namespace Ordo.BridgeTools.Scenarios;

// The errors logged before any scenario ran, while the game and the test save loaded: a scenario only fails for those logged
// while it runs. Every mod has a setup_no_load_errors that looks through them for its own.
public static class LoadErrors
{
    private static List<string> atLoad;
    private static bool dropped;

    // Before the first run's scenarios
    public static void Note()
    {
        if (atLoad == null)
        {
            atLoad = Log.Messages.Where(message => message.type == LogMessageType.Error).Select(message => message.text).Distinct().ToList();
            dropped = Log.reachedMaxMessagesLimit;
        }
    }

    // None that names the mod, its assemblies, one of its defs with a prefix (Ordo_Something), or any of these other words
    public static Task Check(
        ScenarioContext context,
        string packageId,
        params string[] others
    )
    {
        var mod = LoadedModManager.RunningModsListForReading.First(running => string.Equals(running.PackageId, packageId, StringComparison.OrdinalIgnoreCase));
        var words = mod.assemblies.loadedAssemblies.Select(assembly => assembly.GetName().Name)
            .Concat(mod.AllDefs.Select(def => def.defName).Where(name => name?.Contains('_') == true))
            .Concat(others)
            .Append(mod.Name)
            .Append(mod.PackageId)
            .Distinct()
            .ToList();
        var errors = atLoad.Where(text => words.Any(word => text.Contains(word, StringComparison.OrdinalIgnoreCase))).ToList();
        context.Check($"no load error is about {mod.Name}: {errors.Count}, [{string.Join(" | ", errors.Take(4).Select(text => text.Split('\n')[0]))}]", errors.Count == 0);
        context.Check("the log still held its first messages, so nothing from startup was dropped", !dropped);
        return Task.CompletedTask;
    }

    // None that contains this text and any of these
    public static List<string> With(
        string text,
        IEnumerable<string> any
    ) => atLoad.Where(error => error.Contains(text) && any.Any(error.Contains)).ToList();
}
