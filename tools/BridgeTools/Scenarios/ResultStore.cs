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
// version, the profile and a fingerprint of the mod's files. One profile never runs a whole suite, so this is what tells
// whether everything has passed on the current builds; tools/test_matrix.ps1 -Report reads it.
public static class ResultStore
{
    public sealed class Run
    {
        public DateTime At { get; set; }
        public string Status { get; set; }
        public string Game { get; set; }
        public string Fingerprint { get; set; }
        public string Profile { get; set; }
        public List<string> Failures { get; set; }

        // What a pass left out, such as drawing in a headless game
        public List<string> NotChecked { get; set; }
    }

    public sealed class Entry
    {
        public Run LastRun { get; set; }
        public Run LastPass { get; set; }

        // Why it was last skipped. Kept apart, since a skip in one profile says nothing about a pass in another.
        public string LastSkip { get; set; }
    }

    public sealed class ModResults
    {
        public string Mod { get; set; }

        // Every scenario the mod had at the last run, whether or not it ran, so removed ones drop out of the report
        public List<string> Scenarios { get; set; } = new();
        public Dictionary<string, Entry> Results { get; set; } = new();
    }

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    private static Task<Dictionary<string, string>> fingerprints;

    // Assemblies changed by hot reload no longer match the files the fingerprint was taken from
    private static readonly HashSet<string> HotReloaded = new(StringComparer.OrdinalIgnoreCase);

    public static string Directory => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".gabs", "rimworld", "results");

    // Taken as the bridge starts, because a deploy during the session replaces the files the game loaded
    public static void Start()
    {
        var mods = LoadedModManager.RunningModsListForReading
            .Where(mod => ScenarioSets.All.Any(set => string.Equals(set.PackageId, mod.PackageId, StringComparison.OrdinalIgnoreCase)))
            .Select(mod => (mod.PackageId, mod.RootDir))
            .ToList();
        fingerprints = Task.Run(() => mods.ToDictionary(mod => mod.PackageId, mod => Fingerprint(mod.RootDir), StringComparer.OrdinalIgnoreCase));
    }

    public static void MarkHotReloaded(
        string assemblyName
    ) => HotReloaded.Add(assemblyName);

    // Test-Fingerprint in tools/test_matrix.ps1 must compute the same
    private static string Fingerprint(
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

    // Adds a run's results to the mod's file. Results are only a record, so a problem here is reported and the run stands.
    public static string Save(
        ModContentPack mod,
        IEnumerable<string> scenarios,
        IReadOnlyCollection<ScenarioResult> results
    )
    {
        if (fingerprints == null)
        {
            return "not recorded: the fingerprints weren't taken at startup";
        }

        try
        {
            var fingerprint = fingerprints.Result[mod.PackageId];
            if (mod.assemblies.loadedAssemblies.Any(assembly => HotReloaded.Contains(assembly.GetName().Name)))
            {
                fingerprint += "+hot";
            }

            System.IO.Directory.CreateDirectory(Directory);
            var path = Path.Combine(Directory, $"{mod.PackageId.ToLowerInvariant()}.json");
            var saved = File.Exists(path) ? JsonSerializer.Deserialize<ModResults>(File.ReadAllText(path)) : new ModResults();
            saved.Mod = mod.PackageId;
            saved.Scenarios = scenarios.ToList();
            foreach (var gone in saved.Results.Keys.Except(saved.Scenarios).ToList())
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
                    Profile = Path.GetFileName(GenFilePaths.SaveDataFolderPath.TrimEnd('/', '\\')),
                    Failures = result.Failures,
                    NotChecked = result.NotChecked
                };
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
