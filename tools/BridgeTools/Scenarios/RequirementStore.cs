using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using RimWorld;
using Verse;

namespace Ordo.BridgeTools.Scenarios;

// Writes what each scenario of the running mods needs to ~/.gabs/rimworld/requirements/<packageId>.json as a test game
// starts, so tools/test_matrix.ps1 can choose the profiles before starting any, and name what no profile can run. A mod that
// isn't running is left as it was: its scenarios can't be listed without its types.
public static class RequirementStore
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static string Directory => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".gabs", "rimworld", "requirements");

    // Once the defs are loaded, since an ability's mod is known only from its def
    public static void Start() => LongEventHandler.ExecuteWhenFinished(Write);

    private static void Write()
    {
        foreach (var (packageId, scenarios) in ScenarioSets.All)
        {
            if (!ModsConfig.IsActive(packageId))
            {
                continue;
            }

            try
            {
                System.IO.Directory.CreateDirectory(Directory);
                using var turn = FileTurn.Take();
                var path = Path.Combine(Directory, $"{packageId.ToLowerInvariant()}.json");
                var known = AbilityMods(path);
                var list = scenarios().Select(scenario => new
                {
                    scenario.Name,
                    scenario.Suites,
                    scenario.RequiresMod,
                    scenario.RequiresAbility,
                    // Kept from an earlier game when this one lacks it
                    AbilityMod = scenario.RequiresAbility == null
                        ? null
                        : DefDatabase<AbilityDef>.GetNamedSilentFail(scenario.RequiresAbility)?.modContentPack?.PackageId ?? known(scenario.RequiresAbility),
                    scenario.NeedsWindow
                }).ToList();
                var temporary = path + $".{Environment.ProcessId}.tmp";
                File.WriteAllText(temporary, JsonSerializer.Serialize(new { Mod = packageId, Scenarios = list }, Json));
                File.Move(temporary, path, true);
            }
            catch (Exception exception)
            {
                Log.Warning($"[BridgeTools] {packageId}'s scenario requirements weren't written: {exception.Message}");
            }
        }
    }

    private static Func<string, string> AbilityMods(
        string path
    )
    {
        if (!File.Exists(path))
        {
            return _ => null;
        }

        using var saved = JsonDocument.Parse(File.ReadAllText(path));
        var mods = saved.RootElement.GetProperty("Scenarios").EnumerateArray()
            .Where(scenario => scenario.GetProperty("AbilityMod").ValueKind == JsonValueKind.String)
            .GroupBy(scenario => scenario.GetProperty("RequiresAbility").GetString())
            .ToDictionary(group => group.Key, group => group.First().GetProperty("AbilityMod").GetString());
        return ability => mods.TryGetValue(ability, out var mod) ? mod : null;
    }
}
