using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace Ordo.MechUpgradesUi;

/// <summary>
/// Policies kept outside any save, in the mod's settings, to reuse in every game. Each entry is one policy as
/// <see cref="PolicySharing.ExportOne"/> writes it, with the mech types it's the default for, so an entry naming upgrades
/// from a mod that isn't loaded keeps them for when it is. Entries go by label: saving a policy replaces the entry of
/// the same label. New games, and a save the mod is added to, start with the library's policies (a setting), in its order,
/// so its first is the default policy.
/// </summary>
public static class PolicyLibrary
{
    private static MechUpgradesUiSettings Settings => MechUpgradesUiMod.Settings;

    public static List<string> Entries => Settings.Library;

    public static int Count => Entries.Count;

    public static IEnumerable<string> Labels => Entries.Select(PolicySharing.LabelOf);

    public static bool Contains(string label) => Labels.Contains(PolicySharing.CleanLabel(label));

    /// <summary>Saves policies into the library with their type defaults in this game, replacing entries of the same labels.</summary>
    public static void Save(IEnumerable<UpgradePolicy> policies, WorldComponent_UpgradeDatabase database)
    {
        foreach (var policy in policies)
        {
            var entry = PolicySharing.ExportOne(policy, database.TypesDefaultingTo(policy));
            var index = Entries.FindIndex(e => PolicySharing.LabelOf(e) == PolicySharing.LabelOf(entry));
            if (index >= 0)
                Entries[index] = entry;
            else
                Entries.Add(entry);
        }

        MechUpgradesUiMod.Instance.WriteSettings();
    }

    public static void Remove(string label)
    {
        Entries.RemoveAll(e => PolicySharing.LabelOf(e) == label);
        MechUpgradesUiMod.Instance.WriteSettings();
    }

    /// <summary>Moves an entry up or down one place. The first entry is a new game's default policy.</summary>
    public static void Move(int index, int by)
    {
        var to = index + by;
        if (index < 0 || index >= Entries.Count || to < 0 || to >= Entries.Count)
            return;

        (Entries[index], Entries[to]) = (Entries[to], Entries[index]);
        MechUpgradesUiMod.Instance.WriteSettings();
    }

    /// <summary>The library's policies as read in this game, with how many upgrade names aren't loaded.</summary>
    public static List<PolicySharing.SharedPolicy> Read(out int unknown, IEnumerable<string> entries = null)
    {
        var missing = new HashSet<string>();
        var policies = (entries ?? Entries)
            .Select(entry => PolicySharing.TryParseOne(entry, missing))
            .Where(policy => policy != null)
            .ToList();
        unknown = missing.Count;
        return policies;
    }

    /// <summary>
    /// Adds library policies to this game as new ones, with a message. Their type defaults aren't applied, since that could
    /// change mechs. Returns the first added, or null.
    /// </summary>
    public static UpgradePolicy AddToGame(WorldComponent_UpgradeDatabase database, IEnumerable<string> entries)
    {
        var shared = Read(out var unknown, entries);
        if (shared.Count == 0)
            return null;

        var added = PolicySharing.Add(database, shared);
        var text = "MU_Upgrades_Ui_Library_Added".Translate(added.Count, string.Join(", ", added.Select(policy => policy.label)));
        if (unknown > 0)
            text += " " + "MU_Upgrades_Ui_Share_Unknown".Translate(unknown);
        Messages.Message(text, MessageTypeDefOf.NeutralEvent, false);
        return added.FirstOrDefault();
    }

    /// <summary>
    /// Fills a game with no policies from the library. In a new game the type defaults come too; in a save the mod was just
    /// added to they don't, since its mechs already have upgrades they could lose.
    /// </summary>
    public static void Seed(WorldComponent_UpgradeDatabase database, bool newGame)
    {
        if (!Settings.StartWithLibrary || Count == 0 || database.GetPolicies().Count > 0)
            return;

        PolicySharing.Add(database, Read(out _), applyTypeDefaults: newGame);
    }
}
