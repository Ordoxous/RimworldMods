using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using RimBridgeServer.Sdk;
using RimWorld;
using Verse;

namespace Ordo.BridgeTools.Scenarios;

public sealed class Scenario
{
    public readonly string Name;

    public readonly Func<ScenarioContext, Task> Run;

    // The scenario is skipped unless this ability is loaded, for abilities behind a DLC
    public readonly string RequiresAbility;

    // The scenario is skipped unless these mods (packageIds, separated by commas) are all active, for a mod's optional
    // integrations. A skip shows in the results, so a profile missing the mod can't pass for one that has it.
    public readonly string RequiresMod;

    // The scenario is skipped without a window, because all it checks is drawing or mouse events. One that also checks
    // something else runs headless too, and calls ScenarioContext.NotChecked for the part it leaves out.
    public readonly bool NeedsWindow;

    // The features it covers, so that ordo/run_scenarios can run just the suite for one of them
    public readonly string[] Suites;

    // What it may leave changed, separated by commas: the starts of LeakCheck's lines, such as "research, area 'Home'". Any other
    // change fails it, because every later scenario sees it.
    public readonly string[] MayLeak;

    public Scenario(
        string name,
        string suites,
        Func<ScenarioContext, Task> run,
        string requiresAbility = null,
        string requiresMod = null,
        bool needsWindow = false,
        string mayLeak = null
    )
    {
        Name = name;
        Suites = suites.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        Run = run;
        RequiresAbility = requiresAbility;
        RequiresMod = requiresMod;
        NeedsWindow = needsWindow;
        MayLeak = mayLeak?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) ?? Array.Empty<string>();
    }

    public bool InAnySuite(
        IReadOnlyCollection<string> suites
    )
    {
        return Suites.Any(suite => suites.Contains(suite, StringComparer.OrdinalIgnoreCase));
    }
}

public sealed class ScenarioResult
{
    public const string Pass = "pass";
    public const string Fail = "FAIL";
    public const string Skip = "skip";

    public string Name;
    public string Status;
    public List<string> Failures;
    public List<string> Leaks;
    public List<string> NotChecked;

    // How often it ran, and how many of those failed
    public int Runs = 1;
    public int FailedRuns;

    // How long all its runs took
    public double Seconds;

    // Why it was skipped, and what a profile needs to run it, for tools/test_matrix.ps1
    public string Reason;
    public string RequiresMod;
    public string RequiresAbility;
    public bool NeedsWindow;

    // Whether it says more than the counts do
    public bool Worth => Status == Fail || Leaks != null || NotChecked != null;

    // The result of a scenario this game can't run, or null when it can
    public static ScenarioResult SkipFor(
        Scenario scenario
    )
    {
        // Mods separated by commas are all needed; "a|b" needs either
        var missingMod = scenario.RequiresMod?.Split(',').Select(id => id.Trim())
            .FirstOrDefault(id => !id.Split('|').Any(alternative => ModsConfig.IsActive(alternative.Trim())));
        var missingAbility = scenario.RequiresAbility != null && DefDatabase<AbilityDef>.GetNamedSilentFail(scenario.RequiresAbility) == null;
        var reason = missingAbility ? $"{scenario.RequiresAbility} isn't loaded"
            : missingMod != null ? $"{missingMod} isn't active"
            : scenario.NeedsWindow && !ScenarioContext.HasWindow ? "it needs a window"
            : null;
        return reason == null
            ? null
            : new ScenarioResult
            {
                Name = scenario.Name,
                Status = Skip,
                Reason = reason,
                RequiresMod = scenario.RequiresMod,
                RequiresAbility = scenario.RequiresAbility,
                NeedsWindow = scenario.NeedsWindow
            };
    }

    // Only what applies, to keep long runs short
    public Dictionary<string, object> Report()
    {
        var report = new Dictionary<string, object> { ["name"] = Name, ["status"] = Status };
        if (Runs > 1)
        {
            report["runs"] = Runs;
            report["failedRuns"] = FailedRuns;
        }

        if (Status != Skip)
        {
            report["seconds"] = Math.Round(Seconds, 2);
        }

        foreach (var (key, value) in new (string, object)[]
                 {
                     ("failures", Failures), ("leaks", Leaks), ("notChecked", NotChecked), ("reason", Reason), ("requiresMod", RequiresMod),
                     ("requiresAbility", RequiresAbility), ("needsWindow", NeedsWindow ? true : null)
                 })
        {
            if (value != null)
            {
                report[key] = value;
            }
        }

        return report;
    }
}

public sealed class ScenarioRunner
{
    [Tool("ordo/list_scenarios", Description = "List each running mod's scenarios and the suites each belongs to, for choosing what to pass ordo/run_scenarios as suite")]
    public static object ListScenarios(
        [ToolParameter(Description = "Only this mod's scenarios, by packageId, name, folder or assembly name")] string mod = null
    )
    {
        var (sets, error) = ModTarget.Running(ScenarioSets.All, mod);
        if (error != null)
        {
            return new { success = false, message = error };
        }

        return new
        {
            success = true,
            mods = sets.Select(
                set => new
                {
                    mod = set.Mod.PackageId,
                    suites = set.Items
                        .SelectMany(scenario => scenario.Suites)
                        .Distinct()
                        .OrderBy(suite => suite, StringComparer.Ordinal)
                        .Select(suite => new { suite, scenarios = set.Items.Where(scenario => scenario.Suites.Contains(suite)).Select(scenario => scenario.Name) })
                }
            )
        };
    }

    // One running game is the fixture for every run: each scenario sets up its own site and cleans it up, so runs can follow one
    // another without restarting. Restart only to load a new build of the mod.
    [Tool("ordo/run_scenarios", Description = "Run the in-game scenarios of every running mod (or of mod) against the current map, cleaning up after each one, and report the counts, why scenarios were skipped, and each one that failed, leaked or left something unchecked. Pass suite to test one feature; ordo/list_scenarios lists the suites. Removes every pawn on the map first and mutates the running game, so only use it on a test save and don't save afterwards. The bridge stops it after 60 s unless the arguments include _rimBridgeTimeoutMs, such as 900000.")]
    public static async Task<object> RunScenarios(
        IRimBridgeContext bridge,
        CancellationToken cancellationToken,
        [ToolParameter(Description = "Only run this mod's scenarios, by packageId, name, folder or assembly name")] string mod = null,
        [ToolParameter(Description = "Only run scenarios in these suites, separated by spaces or commas, such as \"charge knockback\"")] string suite = null,
        [ToolParameter(Description = "Only run scenarios whose name contains this")] string filter = null,
        [ToolParameter(Description = "Only run scenarios with exactly these names, separated by spaces or commas")] string names = null,
        [ToolParameter(Description = "Run each scenario this many times, to find one that only fails now and then. It fails if any run does")] int repeat = 1,
        [ToolParameter(Description = "The seed of the game's random numbers for each scenario's first run; every repeat takes the next one. Failures say their seed, unless it's 1")] int seed = 1,
        [ToolParameter(Description = "List every scenario's result, passes and skips too, instead of only those worth a look")] bool details = false,
        [ToolParameter(Description = "Time every method of the mods under test with Dubs Performance Analyzer and report the totals. Needs DPA loaded and a window: without rendering DPA logs an error, which fails the scenarios.")] bool profile = false,
        [ToolParameter(Description = "A file to add a line of JSON to as each scenario starts and ends, for tools/test_matrix.ps1")] string progressFile = null
    )
    {
        if (Find.CurrentMap == null)
        {
            return new { success = false, message = "No map is loaded" };
        }

        var (sets, setsError) = ModTarget.Running(ScenarioSets.All, mod);
        if (setsError != null)
        {
            return new { success = false, message = setsError };
        }

        LoadErrors.Note();

        ScenarioProfiler profiler = null;
        if (profile)
        {
            string error;
            (profiler, error) = await ScenarioProfiler.Start(bridge, sets.Select(set => set.Mod));
            if (profiler == null)
            {
                return new { success = false, message = error };
            }
        }

        var map = Find.CurrentMap;
        StageSites.ClearOfVisitors(map);

        var sites = StageSites.FindAndClear(map);
        if (sites.Count == 0)
        {
            return new { success = false, message = $"No clear {StageSites.Radius * 2}-cell site" };
        }

        var suites = suite?.Split(new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries);
        var scenarios = sets.SelectMany(set => set.Items)
            .Where(scenario => suites == null || scenario.InAnySuite(suites))
            .Where(scenario => filter == null || scenario.Name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0)
            .ToList();
        if (scenarios.Count == 0)
        {
            return new { success = false, message = "No scenario matches; ordo/list_scenarios lists the suites" };
        }

        var wanted = names?.Split(new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries);
        var unknown = wanted?.Where(name => scenarios.All(scenario => scenario.Name != name)).ToList();
        if (wanted != null)
        {
            scenarios.RemoveAll(scenario => !wanted.Contains(scenario.Name));
        }

        if (scenarios.Count == 0)
        {
            return new { success = false, message = "No scenario matches; ordo/list_scenarios lists the suites" };
        }

        foreach (var set in sets)
        {
            if (ScenarioSets.Prepare.TryGetValue(set.Mod.PackageId, out var prepare))
            {
                prepare();
            }
        }

        var results = new List<ScenarioResult>();
        ScenarioResult unfinished = null;
        var clock = new System.Diagnostics.Stopwatch();
        var nextSite = 0;
        Dictionary<string, string> recorded;
        try
        {
            foreach (var scenario in scenarios)
            {
                if (ScenarioResult.SkipFor(scenario) is { } skip)
                {
                    results.Add(skip);
                    Progress(progressFile, skip.Report());
                    continue;
                }

                if (profiler != null)
                {
                    await profiler.BeforeScenario();
                }

                var result = new ScenarioResult { Name = scenario.Name, Status = ScenarioResult.Pass, Runs = Math.Max(1, repeat) };
                results.Add(result);
                unfinished = result;
                Progress(progressFile, new { name = scenario.Name, status = "running" });
                clock.Restart();
                for (var run = 1; run <= Math.Max(1, repeat); run++)
                {
                    result.Runs = run;
                    // No autosave during a run. It waits for its "Autosaving" box to be drawn, which a headless game never does, and the
                    // game passes no time until then
                    Find.Autosaver.ticksSinceSave = 0;

                    var number = seed + run - 1;
                    SteadyGame.Begin(scenario.Name, number);
                    var before = LeakCheck.Take(map);
                    var context = await RunOne(scenario, bridge, map, sites[nextSite++ % sites.Count], cancellationToken);
                    if (LeakCheck.Take(map).ChangedSince(before) is { Count: > 0 } leaks)
                    {
                        result.Leaks = (result.Leaks ?? new()).Union(leaks).ToList();
                        foreach (var leak in leaks.Where(leak => !scenario.MayLeak.Any(allowed => leak.StartsWith(allowed, StringComparison.Ordinal))))
                        {
                            context.Fail($"leaked, for every later scenario to see: {leak}");
                        }
                    }

                    if (context.Failures.Count > 0)
                    {
                        result.Status = ScenarioResult.Fail;
                        result.FailedRuns++;
                        (result.Failures ??= new()).AddRange(repeat > 1 || number != 1 ? context.Failures.Select(failure => $"seed {number}: {failure}") : context.Failures);
                    }

                    if (context.LeftOut.Count > 0)
                    {
                        result.NotChecked = context.LeftOut;
                    }
                }

                result.Seconds = clock.Elapsed.TotalSeconds;
                unfinished = null;
                Progress(progressFile, result.Report());
                if (profiler != null)
                {
                    await profiler.AfterScenario(scenario.Name);
                }
            }
        }
        finally
        {
            SteadyGame.End();
            if (unfinished != null)
            {
                unfinished.Seconds = clock.Elapsed.TotalSeconds;
                unfinished.Status = ScenarioResult.Fail;
                unfinished.FailedRuns++;
                (unfinished.Failures ??= new()).Add($"cut off after {unfinished.Seconds:F0} s, before it finished: the run was stopped or reached its time limit");
                Progress(progressFile, unfinished.Report());
            }

            // A run cut short by the bridge's timeout still records what it finished
            recorded = sets.ToDictionary(
                set => set.Mod.PackageId,
                set => ResultStore.Save(
                    set.Mod,
                    set.Items,
                    results.Where(result => set.Items.Any(scenario => scenario.Name == result.Name)).ToList()
                )
            );
        }

        if (profiler != null)
        {
            await profiler.Stop();
        }

        var failed = results.Count(result => result.Status == ScenarioResult.Fail);
        var skipped = results.Count(result => result.Status == ScenarioResult.Skip);
        return new
        {
            // A run that skipped everything tested nothing, so it isn't a success
            success = failed == 0 && skipped < results.Count,
            total = scenarios.Count,
            passed = results.Count - failed - skipped,
            failed,
            skipped,
            partial = results.Count(result => result.NotChecked != null),
            leaked = results.Count(result => result.Leaks != null),
            siteCount = sites.Count,
            unknownNames = unknown is { Count: > 0 } ? unknown : null,
            skippedBecause = results.Where(result => result.Status == ScenarioResult.Skip)
                .GroupBy(result => result.Reason)
                .ToDictionary(group => group.Key, group => group.Count()),
            results = results.Where(result => details || result.Worth).Select(result => result.Report()),
            recorded,
            profile = profiler?.Report()
        };
    }

    private static void Progress(
        string file,
        object line
    )
    {
        if (file != null)
        {
            File.AppendAllText(file, System.Text.Json.JsonSerializer.Serialize(line) + "\n");
        }
    }

    private static async Task<ScenarioContext> RunOne(
        Scenario scenario,
        IRimBridgeContext bridge,
        Map map,
        IntVec3 origin,
        CancellationToken cancellationToken
    )
    {
        var context = new ScenarioContext(bridge, map, origin, cancellationToken);
        var errorsBefore = LoggedErrorCount();
        try
        {
            await scenario.Run(context);
        }
        catch (OperationCanceledException)
        {
            context.RestoreKept();
            throw;
        }
        catch (Exception exception)
        {
            context.Fail($"threw {exception.GetType().Name}: {exception.Message}{Where(exception)}");
        }

        try
        {
            await context.CleanUp();
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            context.Fail($"cleanup threw {exception.GetType().Name}: {exception.Message}{Where(exception)}");
        }

        var newErrors = LoggedErrorCount() - errorsBefore;
        if (newErrors > 0)
        {
            var latest = Log.Messages.Last(message => message.type == LogMessageType.Error).text;
            context.Fail($"logged {newErrors} error(s), the latest: {latest}");
        }

        return context;
    }

    // The innermost calls of an exception, without file paths
    private static string Where(
        Exception exception
    )
    {
        var frames = (exception.GetBaseException().StackTrace ?? "").Split('\n').Select(line => line.Trim()).Where(line => line.StartsWith("at ")).Take(5).Select(line => line.Split(" in ")[0]);
        return " " + string.Join(" < ", frames);
    }

    // Counts repeats, because the log merges an error that's the same as the one before it into a single entry
    public static int LoggedErrorCount()
    {
        return Log.Messages.Where(message => message.type == LogMessageType.Error).Sum(message => message.repeats);
    }
}

public sealed class ScenarioContext : Stage
{
    // For the ordo/stage_* tools: clears the map and gives a stage on it, or null and what the tool should answer instead
    public static ScenarioContext OnClearedMap(
        IRimBridgeContext bridge,
        CancellationToken cancellationToken,
        out object problem
    )
    {
        problem = null;
        var map = Find.CurrentMap;
        if (map == null)
        {
            problem = new { success = false, message = "No map is loaded" };
            return null;
        }

        StageSites.ClearOfVisitors(map);
        var sites = StageSites.FindAndClear(map);
        if (sites.Count == 0)
        {
            problem = new { success = false, message = $"No clear {StageSites.Radius * 2}-cell site" };
            return null;
        }

        return new ScenarioContext(bridge, map, sites[0], cancellationToken);
    }

    public ScenarioContext(
        IRimBridgeContext bridge,
        Map map,
        IntVec3 origin,
        CancellationToken cancellationToken
    ) : base(bridge, map, origin, cancellationToken)
    {
        _windowsBefore = Find.WindowStack.Windows.ToList();
    }

    private readonly List<Window> _windowsBefore;

    // A headless game has no real screen: it draws nothing and handles no mouse events
    public static bool HasWindow => UI.screenHeight >= 480;

    public readonly List<string> LeftOut = new();

    // Says that the scenario left something out here, such as drawing without a window, so its pass isn't taken for more
    public void NotChecked(
        string what
    ) => LeftOut.Add(what);

    // Waits for something that happens by itself in real time, such as a window drawing, without game ticks passing. Fails if it
    // doesn't. Use this or Frames, not a fixed Task.Delay, which is too short on a busy computer and too long on any other.
    public async Task<bool> Soon(
        string description,
        Func<bool> condition,
        int seconds = 10
    )
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (!condition())
        {
            if (clock.Elapsed.TotalSeconds > seconds)
            {
                Fail($"didn't happen within {seconds} s: {description}");
                return false;
            }

            await Task.Delay(10, CancellationToken);
        }

        return true;
    }

    // Lets the game go through this many whole frames, each of which draws every open window once when there's a window
    public Task<bool> Frames(
        int count
    )
    {
        // The current frame may have drawn already
        var last = UnityEngine.Time.frameCount + count;
        return Soon($"{count} frames", () => UnityEngine.Time.frameCount > last, 30);
    }

    // Saves a picture of the window to the profile's Screenshots folder, to look at later, and fails the scenario if it isn't
    // written: the game only asks for the capture, and says nothing when none comes. The last run's picture is deleted first, so
    // it can't be taken for this one's. Only for a scenario that needs a window.
    public async Task Screenshot(
        string name
    )
    {
        var path = Path.Combine(GenFilePaths.ScreenshotFolderPath, name + ".png");
        File.Delete(path);
        var frame = UnityEngine.Time.frameCount;
        var suppress = ScreenshotTaker.suppressMessage;
        ScreenshotTaker.suppressMessage = true;
        try
        {
            ScreenshotTaker.TakeNonSteamShot(name);
            for (var i = 0; i < 100 && !Written(path); i++)
            {
                await Task.Delay(100, CancellationToken);
            }
        }
        finally
        {
            ScreenshotTaker.suppressMessage = suppress;
        }

        Check($"the screenshot {name} wasn't saved within 10 seconds, over {UnityEngine.Time.frameCount - frame} frames (a minimized window draws nothing)",
            Written(path));
    }

    // Whole, not still being written
    private static bool Written(
        string path
    )
    {
        try
        {
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None);
            return file.Length > 0;
        }
        catch (IOException)
        {
            return false;
        }
    }

    public override async Task Step(
        int ticks
    )
    {
        await StepTicks(ticks);
        SteadyGame.Reseed();
    }

    public override Task CleanUp()
    {
        // A dialog nobody answered would pause the game and stop the cast it's guarding, and a float menu or a mod's own dialog
        // would carry over into the next scenario. Every window is on the dialog layer unless it says otherwise.
        foreach (var window in Find.WindowStack.Windows.Where(window => !_windowsBefore.Contains(window)).ToList())
        {
            if (window is Dialog_MessageBox messageBox)
            {
                Fail($"left a dialog open: {messageBox.text}");
            }
            else if (window is FloatMenu || window.layer == WindowLayer.Dialog)
            {
                Fail($"left a {window.GetType().Name} open");
            }
            else
            {
                continue;
            }

            window.Close(false);
        }

        return base.CleanUp();
    }
}
