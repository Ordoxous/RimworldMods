using System;
using System.Collections.Generic;
using System.Linq;
using MU;
using RimWorld;
using UnityEngine;
using Verse;

namespace Ordo.MechUpgradesUi;

/// <summary>
/// Policies as one line of text, to copy into another save or share with someone. Upgrades are named by defName, so a
/// policy reads the same in any game with the same mods; upgrades from a mod that isn't loaded are skipped on paste.
/// The text is "MechUpgradePolicies1:" then each policy as "label|replace|allowed,...|ranked,...", separated by ";". The
/// policy library adds a fifth field, "|mechtype,...", the mech types the policy is the default for; it's only written
/// when there are some, so text without type defaults still reads in older versions.
/// </summary>
public static class PolicySharing
{
    public const string Prefix = "MechUpgradePolicies1:";

    private const char PolicySeparator = ';';

    private const char FieldSeparator = '|';

    private const char ListSeparator = ',';

    /// <summary>A policy read from text, not yet added to the game.</summary>
    public sealed class SharedPolicy
    {
        public string Label;
        public bool ReplaceLowerRanked;
        public List<ThingDef> Allowed = [];
        public List<MechUpgradeDef> Ranking = [];

        /// <summary>The mech types it's the default for. Only the policy library writes these.</summary>
        public List<ThingDef> DefaultFor = [];
    }

    public static string Export(IEnumerable<UpgradePolicy> policies) =>
        Prefix + string.Join(PolicySeparator.ToString(), policies.Select(policy => ExportOne(policy)));

    /// <summary>One policy's entry, without the prefix. With <paramref name="defaultFor"/>, the mech types it's the default for.</summary>
    public static string ExportOne(UpgradePolicy policy, IEnumerable<ThingDef> defaultFor = null)
    {
        var allowed = policy.Filter.AllowedThingDefs
            .Where(def => UpgradePlanner.UpgradeDefOf(def) != null)
            .Select(def => def.defName)
            .OrderBy(name => name, StringComparer.Ordinal);
        var ranked = policy.Ranking.Select(def => def.defName);
        var fields = new List<string>
        {
            CleanLabel(policy.label),
            policy.ReplaceLowerRanked ? "1" : "0",
            string.Join(ListSeparator.ToString(), allowed),
            string.Join(ListSeparator.ToString(), ranked)
        };

        var types = defaultFor?.Select(def => def.defName).OrderBy(name => name, StringComparer.Ordinal).ToList();
        if (types is { Count: > 0 })
            fields.Add(string.Join(ListSeparator.ToString(), types));

        return string.Join(FieldSeparator.ToString(), fields);
    }

    /// <summary>The label of an entry from <see cref="ExportOne"/>, read without looking anything up.</summary>
    public static string LabelOf(string entry) => entry.Split(FieldSeparator)[0].Trim();

    // The separators can't appear in a label, and neither can a line break, so the text stays one line
    public static string CleanLabel(string label)
    {
        var chars = (label ?? "").Where(c => c != PolicySeparator && c != FieldSeparator && !char.IsControl(c)).ToArray();
        return new string(chars).Trim();
    }

    /// <summary>
    /// Reads policies from text. False if it isn't policy text at all; true with the policies otherwise, and how many
    /// upgrade names weren't found (a mod that isn't loaded, or a typo), which are left out.
    /// </summary>
    public static bool TryParse(string text, out List<SharedPolicy> policies, out int unknown)
    {
        policies = [];
        unknown = 0;
        text = text?.Trim();
        if (string.IsNullOrEmpty(text) || !text.StartsWith(Prefix, StringComparison.Ordinal))
            return false;

        var missing = new HashSet<string>();
        foreach (var entry in text.Substring(Prefix.Length).Split(PolicySeparator))
        {
            if (entry.Trim().Length == 0)
                continue;

            var policy = TryParseOne(entry, missing);
            if (policy == null)
                return false;

            policies.Add(policy);
        }

        unknown = missing.Count;
        return policies.Count > 0;
    }

    /// <summary>
    /// Reads one entry from <see cref="ExportOne"/>. Null if it isn't one. Names that aren't loaded go into
    /// <paramref name="missing"/> and are left out; mech types that aren't loaded are left out silently.
    /// </summary>
    public static SharedPolicy TryParseOne(string entry, HashSet<string> missing)
    {
        var fields = entry.Split(FieldSeparator);
        if (fields.Length is not (4 or 5) || fields[0].Trim().Length == 0 || fields[1] is not ("0" or "1"))
            return null;

        var policy = new SharedPolicy
        {
            Label = fields[0].Trim(),
            ReplaceLowerRanked = fields[1] == "1",
        };
        foreach (var name in Names(fields[2]))
        {
            var def = DefDatabase<ThingDef>.GetNamedSilentFail(name);
            if (def != null && UpgradePlanner.UpgradeDefOf(def) != null)
                policy.Allowed.Add(def);
            else
                missing?.Add(name);
        }

        foreach (var name in Names(fields[3]))
        {
            var def = DefDatabase<MechUpgradeDef>.GetNamedSilentFail(name);
            if (def != null)
                policy.Ranking.Add(def);
            else
                missing?.Add(name);
        }

        if (fields.Length == 5)
        {
            policy.DefaultFor = Names(fields[4])
                .Select(name => DefDatabase<ThingDef>.GetNamedSilentFail(name))
                .Where(def => def?.race is { IsMechanoid: true })
                .ToList();
        }

        policy.Allowed = policy.Allowed.Distinct().ToList();
        policy.Ranking = policy.Ranking.Distinct().ToList();
        policy.DefaultFor = policy.DefaultFor.Distinct().ToList();
        return policy;
    }

    private static IEnumerable<string> Names(string list) =>
        list.Split(ListSeparator).Select(name => name.Trim()).Where(name => name.Length > 0);

    /// <summary>
    /// Adds the policies as new ones, after the existing ones. A label already taken gets a number. Nothing existing is
    /// changed, so no mech's upgrades change.
    /// </summary>
    public static List<UpgradePolicy> Add(WorldComponent_UpgradeDatabase database, IEnumerable<SharedPolicy> shared) =>
        Add(database, shared, applyTypeDefaults: false);

    /// <summary>
    /// As <see cref="Add(WorldComponent_UpgradeDatabase, IEnumerable{SharedPolicy})"/>, and with
    /// <paramref name="applyTypeDefaults"/> each policy also becomes the default for its mech types, which can change mechs.
    /// </summary>
    public static List<UpgradePolicy> Add(WorldComponent_UpgradeDatabase database, IEnumerable<SharedPolicy> shared, bool applyTypeDefaults)
    {
        var added = new List<UpgradePolicy>();
        foreach (var source in shared)
        {
            var policy = database.TryCreate();
            policy.label = FreeLabel(database, policy, source.Label);
            policy.Filter.SetDisallowAll();
            foreach (var def in source.Allowed)
                policy.Filter.SetAllow(def, true);

            policy.Ranking = [.. source.Ranking];
            policy.ReplaceLowerRanked = source.ReplaceLowerRanked;
            if (applyTypeDefaults)
            {
                foreach (var mechDef in source.DefaultFor)
                    database.SetTypeDefault(mechDef, policy);
            }

            added.Add(policy);
        }

        return added;
    }

    private static string FreeLabel(WorldComponent_UpgradeDatabase database, UpgradePolicy policy, string label)
    {
        bool Taken(string candidate) => database.GetPolicies().Any(other => other != policy && other.label == candidate);
        if (!Taken(label))
            return label;

        for (var n = 2; ; n++)
        {
            var candidate = $"{label} {n}";
            if (!Taken(candidate))
                return candidate;
        }
    }

    /// <summary>Copies the policies to the clipboard, with a message.</summary>
    public static void CopyToClipboard(List<UpgradePolicy> policies)
    {
        GUIUtility.systemCopyBuffer = Export(policies);
        Messages.Message("MU_Upgrades_Ui_Share_Copied".Translate(policies.Count), MessageTypeDefOf.NeutralEvent, false);
    }

    /// <summary>Adds the policies on the clipboard, with a message. Returns the first one added, or null.</summary>
    public static UpgradePolicy PasteFromClipboard(WorldComponent_UpgradeDatabase database)
    {
        if (!TryParse(GUIUtility.systemCopyBuffer, out var shared, out var unknown))
        {
            Messages.Message("MU_Upgrades_Ui_Share_PasteFailed".Translate(), MessageTypeDefOf.RejectInput, false);
            return null;
        }

        var added = Add(database, shared);
        var text = "MU_Upgrades_Ui_Share_Pasted".Translate(added.Count, string.Join(", ", added.Select(policy => policy.label)));
        if (unknown > 0)
            text += " " + "MU_Upgrades_Ui_Share_Unknown".Translate(unknown);

        Messages.Message(text, MessageTypeDefOf.NeutralEvent, false);
        return added.FirstOrDefault();
    }
}
