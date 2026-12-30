using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using RimWorld;
using Verse;

namespace Ordo.BridgeTools.Scenarios;

// Remembers each scenario's last run and last pass across games, in ~/.gabs/rimworld/results/<packageId>.json, with the game
// version, the profile, fingerprints of the mod's files and of the mods it needs, and hashes of the test code. One profile never
// runs a whole suite, so this is what tells whether everything has passed on the current builds; tools/test_matrix.ps1 -Report
// reads it.
public static class ResultStore
{
    public sealed class Run
    {
        public DateTime At { get; set; }
        public string Status { get; set; }
        public string Game { get; set; }
        public string Fingerprint { get; set; }
        public string Profile { get; set; }

        // The mod's scenario files and the helpers they share, from the scenarios.json that tools/deploy.ps1 writes
        public string Scenarios { get; set; }
        public string Helpers { get; set; }

        // The mods the result depends on (the mod's dependencies, and those the scenario requires), each with its fingerprint
        public Dictionary<string, string> Needs { get; set; }
        public List<string> Failures { get; set; }

        // What a pass left out, such as drawing in a headless game
        public List<string> NotChecked { get; set; }

        // How long one run took on average, and whether the game had a window, which makes it slower. Nothing under a debugger,
        // where it includes the time spent at breakpoints.
        public double? Seconds { get; set; }
        public bool Windowed { get; set; }

        // How often it passed and failed on this build with this test code, and the last failure. Both above zero is a flake:
        // a rerun that passes adds to the count and doesn't replace the failure.
        public int Passes { get; set; }
        public int Fails { get; set; }
        public Failure LastFailure { get; set; }
    }

    public sealed class Failure
    {
        public DateTime At { get; set; }
        public string Profile { get; set; }
        public List<string> Messages { get; set; }
    }

    public sealed class Entry
    {
        public Run LastRun { get; set; }
        public Run LastPass { get; set; }

        // The last run on each of the last few builds, newest first. Sessions test different builds side by side, and one's
        // runs shouldn't hide the other's.
        public List<Run> Runs { get; set; } = new();

        // Why it was last skipped. Kept apart, since a skip in one profile says nothing about a pass in another.
        public string LastSkip { get; set; }
    }

    public sealed class ModResults
    {
        public string Mod { get; set; }

        // Every scenario the mod had at the last run, whether or not it ran, so removed ones drop out of the report
        public List<string> Scenarios { get; set; } = new();

        // The same by the hash of the mod's scenario code, for sessions with different scenarios
        public Dictionary<string, ScenarioList> ScenarioLists { get; set; } = new();
        public Dictionary<string, Entry> Results { get; set; } = new();
    }

    public sealed class ScenarioList
    {
        public DateTime At { get; set; }
        public List<string> Names { get; set; }
    }

    // Builds remembered per scenario, and scenario lists per mod
    private const int BuildsKept = 8;

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    private static Task<Dictionary<string, string>> fingerprints;

    private static Dictionary<string, string> testCode = new();

    // Names of the assemblies changed by hot reload in this game
    private static readonly HashSet<string> HotReloaded = new(StringComparer.OrdinalIgnoreCase);

    public static string Directory => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".gabs", "rimworld", "results");

    // Taken as the bridge starts, because a deploy during the session replaces the files the game loaded
    public static void Start()
    {
        var tested = LoadedModManager.RunningModsListForReading.Where(mod => ScenarioSets.All.Any(set => Same(set.PackageId, mod.PackageId))).ToList();
        var needed = tested.SelectMany(mod => ScenarioSets.All.First(set => Same(set.PackageId, mod.PackageId)).Scenarios().SelectMany(scenario => Needs(mod, scenario)))
            .Concat(tested.Select(mod => mod.PackageId))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var mods = LoadedModManager.RunningModsListForReading.Where(mod => needed.Contains(mod.PackageId)).Select(mod => (mod.PackageId, mod.RootDir)).ToList();
        fingerprints = Task.Run(() => mods.ToDictionary(mod => mod.PackageId, mod => IsOurs(mod.PackageId) ? ContentFingerprint(mod.RootDir) : StampFingerprint(mod.RootDir), StringComparer.OrdinalIgnoreCase));

        // Beside the companion DLL. RimBridgeServer may load that from a copy, so it's looked up from the game's folder.
        var file = Path.Combine(AppContext.BaseDirectory, "BridgeTools", "Ordo", "scenarios.json");
        if (File.Exists(file))
        {
            testCode = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(file));
        }
    }

    private static bool Same(
        string a,
        string b
    ) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    // Must match Test-OurMod in tools/common.ps1
    private static bool IsOurs(
        string packageId
    ) => packageId.StartsWith(ModTarget.OurPrefix, StringComparison.OrdinalIgnoreCase) || Same(packageId, "telardo.MultiFloors");

    // The running mods a scenario's result depends on, besides its own mod: DLCs come with the game version
    private static IEnumerable<string> Needs(
        ModContentPack mod,
        Scenario scenario
    ) => (scenario.RequiresMod?.Split(',', '|') ?? Array.Empty<string>())
        .Concat(mod.ModMetaData.Dependencies.Select(dependency => dependency.packageId))
        .Select(id => id.Trim())
        .Where(id => !id.StartsWith("ludeon.", StringComparison.OrdinalIgnoreCase) && !Same(id, mod.PackageId) && ModsConfig.IsActive(id))
        .Distinct(StringComparer.OrdinalIgnoreCase);

    public static void MarkHotReloaded(
        string assemblyName
    ) => HotReloaded.Add(assemblyName);

    // Other people's mods, which can be huge: names, sizes and times only. Get-StampFingerprint in tools/common.ps1 must compute the same
    private static string StampFingerprint(
        string root
    )
    {
        var lines = new DirectoryInfo(root).GetFiles("*", SearchOption.AllDirectories)
            .Select(file => $"{Path.GetRelativePath(root, file.FullName).Replace('\\', '/').ToLowerInvariant()}|{file.Length}|{file.LastWriteTimeUtc.Ticks}")
            .OrderBy(line => line, StringComparer.Ordinal);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("\n", lines))))[..16].ToLowerInvariant();
    }

    // Get-Fingerprint in tools/common.ps1 must compute the same
    private static string ContentFingerprint(
        string root
    )
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var files = System.IO.Directory.GetFiles(root, "*", SearchOption.AllDirectories)
            .Select(file => (Path: file, Name: Path.GetRelativePath(root, file).Replace('\\', '/').ToLowerInvariant()))
            .OrderBy(file => file.Name, StringComparer.Ordinal);
        foreach (var file in files)
        {
            hash.AppendData(Encoding.UTF8.GetBytes(file.Name + "\n"));
            hash.AppendData(File.ReadAllBytes(file.Path));
        }

        return Convert.ToHexString(hash.GetHashAndReset())[..16].ToLowerInvariant();
    }

    // The hash of a mod's scenario code in this game's bridge tools, or null when they weren't deployed with one
    public static string ScenarioCode(
        string packageId
    ) => testCode.GetValueOrDefault(packageId.ToLowerInvariant());

    private static bool SameBuild(
        Run a,
        Run b
    ) => a.Game == b.Game && a.Fingerprint == b.Fingerprint && a.Scenarios == b.Scenarios
        && (a.Needs ?? new()).OrderBy(need => need.Key, StringComparer.Ordinal).SequenceEqual((b.Needs ?? new()).OrderBy(need => need.Key, StringComparer.Ordinal));

    // Counts what the same build and test code did before. Hot reloaded code goes by one name whatever it holds, so it isn't counted.
    private static void AddEarlier(
        Run run,
        Run earlier
    )
    {
        if (earlier == null || earlier.Helpers != run.Helpers || $"{run.Fingerprint}{run.Scenarios}{run.Helpers}{string.Concat((run.Needs ?? new()).Values)}".Contains("+hot"))
        {
            return;
        }

        run.Passes += earlier.Passes;
        run.Fails += earlier.Fails;
        run.LastFailure ??= earlier.LastFailure;
    }

    // Adds a run's results to the mod's file. Results are only a record, so a problem here is reported and the run stands.
    public static string Save(
        ModContentPack mod,
        IReadOnlyCollection<Scenario> scenarios,
        IReadOnlyCollection<ScenarioResult> results
    )
    {
        if (fingerprints == null)
        {
            return "not recorded: the fingerprints weren't taken at startup";
        }

        try
        {
            // Hot reloaded code no longer matches the files the fingerprint was taken from
            string Current(ModContentPack running) => fingerprints.Result.GetValueOrDefault(running.PackageId) + (running.assemblies.loadedAssemblies.Any(assembly => HotReloaded.Contains(assembly.GetName().Name)) ? "+hot" : "");
            var fingerprint = Current(mod);
            var testsHot = HotReloaded.Contains(typeof(ResultStore).Assembly.GetName().Name) ? "+hot" : "";

            System.IO.Directory.CreateDirectory(Directory);
            using var turn = FileTurn.Take();
            var path = Path.Combine(Directory, $"{mod.PackageId.ToLowerInvariant()}.json");
            var saved = File.Exists(path) ? JsonSerializer.Deserialize<ModResults>(File.ReadAllText(path)) : new ModResults();
            saved.Mod = mod.PackageId;
            saved.Scenarios = scenarios.Select(scenario => scenario.Name).ToList();
            if (ScenarioCode(mod.PackageId) is { } code)
            {
                saved.ScenarioLists[code] = new ScenarioList { At = DateTime.UtcNow, Names = saved.Scenarios };
                foreach (var old in saved.ScenarioLists.OrderByDescending(list => list.Value.At).Skip(BuildsKept).Select(list => list.Key).ToList())
                {
                    saved.ScenarioLists.Remove(old);
                }
            }

            foreach (var gone in saved.Results.Keys.Except(saved.Scenarios).Except(saved.ScenarioLists.Values.SelectMany(list => list.Names)).ToList())
            {
                saved.Results.Remove(gone);
            }

            foreach (var result in results)
            {
                if (!saved.Results.TryGetValue(result.Name, out var entry))
                {
                    saved.Results[result.Name] = entry = new Entry();
                }

                if (result.Status == ScenarioResult.Skip)
                {
                    entry.LastSkip = result.Reason;
                    continue;
                }

                entry.LastRun = new Run
                {
                    At = DateTime.UtcNow,
                    Status = result.Status,
                    Game = VersionControl.CurrentVersionStringWithRev,
                    Fingerprint = fingerprint,
                    Scenarios = testCode.GetValueOrDefault(mod.PackageId.ToLowerInvariant()) + testsHot,
                    Helpers = testCode.GetValueOrDefault("shared") + testsHot,
                    Needs = Needs(mod, scenarios.First(scenario => scenario.Name == result.Name))
                        .ToDictionary(id => id.ToLowerInvariant(), id => LoadedModManager.RunningModsListForReading.FirstOrDefault(running => Same(running.PackageId, id)) is { } needed ? Current(needed) : null),
                    Profile = Path.GetFileName(GenFilePaths.SaveDataFolderPath.TrimEnd('/', '\\')),
                    Failures = result.Failures,
                    NotChecked = result.NotChecked,
                    Seconds = System.Diagnostics.Debugger.IsAttached ? null : Math.Round(result.Seconds / result.Runs, 2),
                    Windowed = ScenarioContext.HasWindow,
                    Passes = result.Runs - result.FailedRuns,
                    Fails = result.FailedRuns
                };
                if (result.FailedRuns > 0)
                {
                    entry.LastRun.LastFailure = new Failure { At = entry.LastRun.At, Profile = entry.LastRun.Profile, Messages = result.Failures };
                }

                AddEarlier(entry.LastRun, entry.Runs.FirstOrDefault(run => SameBuild(run, entry.LastRun)));
                entry.Runs.RemoveAll(run => SameBuild(run, entry.LastRun));
                entry.Runs.Insert(0, entry.LastRun);
                if (entry.Runs.Count > BuildsKept)
                {
                    entry.Runs.RemoveRange(BuildsKept, entry.Runs.Count - BuildsKept);
                }

                if (result.Status == ScenarioResult.Pass)
                {
                    entry.LastPass = entry.LastRun;
                }
            }

            var temporary = path + $".{Environment.ProcessId}.tmp";
            File.WriteAllText(temporary, JsonSerializer.Serialize(saved, Json));
            File.Move(temporary, path, true);
            return path;
        }
        catch (Exception exception)
        {
            return $"not recorded: {exception.GetType().Name}: {exception.Message}";
        }
    }
}
