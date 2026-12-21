using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using RimWorld;
using Verse;

namespace Ordo.DrugPolicyUi;

// One policy's settings for one group: the drug policy columns, plus what the game has no column for
public class GroupSettings : IExposable
{
    public string group;

    public bool allowedForAddiction = true;
    public bool allowedForJoy;
    public bool allowScheduled;
    public float daysFrequency = 1f;
    public float onlyIfMoodBelow = 1f;
    public float onlyIfJoyBelow = 1f;

    // Scheduled and recreational use only while the pawn's tolerance to the drug is below this; 1 for no limit
    public float onlyIfToleranceBelow = 1f;

    // How many of the group's drugs, of any kind, a pawn keeps in inventory
    public int takeToInventory;
    public string takeToInventoryBuffer;

    // Members switched off for this policy, by defName: never taken on schedule or for recreation
    public List<string> disabled = new();

    public bool Enabled(
        ThingDef drug
    ) => !disabled.Contains(drug.defName);

    public void SetEnabled(
        ThingDef drug,
        bool enabled
    )
    {
        if (enabled)
            disabled.Remove(drug.defName);
        else if (!disabled.Contains(drug.defName))
            disabled.Add(drug.defName);
    }

    // Starts from a member's own settings, so a save that had them set per drug keeps them
    public static GroupSettings From(
        string group,
        DrugPolicyEntry entry
    ) => new()
    {
        group = group,
        allowedForAddiction = entry?.allowedForAddiction ?? true,
        allowedForJoy = entry?.allowedForJoy ?? false,
        allowScheduled = entry?.allowScheduled ?? false,
        daysFrequency = entry?.daysFrequency ?? 1f,
        onlyIfMoodBelow = entry?.onlyIfMoodBelow ?? 1f,
        onlyIfJoyBelow = entry?.onlyIfJoyBelow ?? 1f,
        takeToInventory = entry?.takeToInventory ?? 0
    };

    public GroupSettings Copy()
    {
        var copy = (GroupSettings)MemberwiseClone();
        copy.takeToInventoryBuffer = null;
        copy.disabled = new List<string>(disabled);
        return copy;
    }

    // Everything the window can change, to tell whether a frame changed anything
    public (bool, bool, bool, float, float, float, float, int, int) State =>
        (allowedForAddiction, allowedForJoy, allowScheduled, daysFrequency, onlyIfMoodBelow, onlyIfJoyBelow, onlyIfToleranceBelow, takeToInventory,
            disabled.Count);

    public void ExposeData()
    {
        Scribe_Values.Look(ref group, "group");
        Scribe_Values.Look(ref allowedForAddiction, "allowedForAddiction", true);
        Scribe_Values.Look(ref allowedForJoy, "allowedForJoy");
        Scribe_Values.Look(ref allowScheduled, "allowScheduled");
        Scribe_Values.Look(ref daysFrequency, "daysFrequency", 1f);
        Scribe_Values.Look(ref onlyIfMoodBelow, "onlyIfMoodBelow", 1f);
        Scribe_Values.Look(ref onlyIfJoyBelow, "onlyIfJoyBelow", 1f);
        Scribe_Values.Look(ref onlyIfToleranceBelow, "onlyIfToleranceBelow", 1f);
        Scribe_Values.Look(ref takeToInventory, "takeToInventory");
        Scribe_Collections.Look(ref disabled, "disabled", LookMode.Value);
        disabled ??= new List<string>();
    }
}

// The group settings of every policy. They're saved inside the policy (see Patches), and copied into each member's own entry
// whenever they change, so the game, other mods and a save without this mod all see sensible per-drug settings.
public static class PolicyGroups
{
    private class Data
    {
        public List<GroupSettings> groups = new();
    }

    private static readonly ConditionalWeakTable<DrugPolicy, Data> table = new();

    private static List<GroupSettings> List(
        DrugPolicy policy
    ) => table.GetValue(policy, _ => new Data()).groups;

    // The policy's settings for a group, made from its members' entries the first time
    public static GroupSettings For(
        DrugPolicy policy,
        DrugGroup group
    )
    {
        var list = List(policy);
        foreach (var settings in list)
        {
            if (settings.group == group.id)
                return settings;
        }

        var entries = Entries(policy);
        var members = group.members.Where(entries.ContainsKey).Select(drug => entries[drug]).ToList();
        var lead = members.FirstOrDefault(entry => entry.allowScheduled) ?? members.FirstOrDefault(InUse) ?? members.FirstOrDefault();
        var made = GroupSettings.From(group.id, lead);
        // Members the policy didn't use start switched off, so taking up the group's settings doesn't start pawns on drugs the
        // player never allowed (the Social drugs policy allows beer for recreation, but not every other alcohol)
        if (lead != null && InUse(lead))
            made.disabled.AddRange(members.Where(entry => !InUse(entry)).Select(entry => entry.drug.defName));
        list.Add(made);
        return made;

        static bool InUse(
            DrugPolicyEntry entry
        ) => entry.allowScheduled || (entry.allowedForJoy && entry.drug.IsPleasureDrug) || entry.takeToInventory > 0;
    }

    // The policy's settings for a drug's group, or null if it isn't in one
    public static GroupSettings ForDrug(
        DrugPolicy policy,
        ThingDef drug,
        out DrugGroup group
    )
    {
        group = DrugGroups.GroupOf(drug);
        return group == null || policy == null ? null : For(policy, group);
    }

    public static Dictionary<ThingDef, DrugPolicyEntry> Entries(
        DrugPolicy policy
    )
    {
        var entries = new Dictionary<ThingDef, DrugPolicyEntry>();
        for (var i = 0; i < policy.Count; i++)
        {
            if (policy[i]?.drug != null)
                entries[policy[i].drug] = policy[i];
        }

        return entries;
    }

    public static void Expose(
        DrugPolicy policy
    )
    {
        var data = table.GetValue(policy, _ => new Data());
        Scribe_Collections.Look(ref data.groups, "ordoDrugGroups", LookMode.Deep);
        data.groups ??= new List<GroupSettings>();
        data.groups.RemoveAll(settings => settings?.group == null);
    }

    public static void CopyFrom(
        DrugPolicy policy,
        DrugPolicy other
    )
    {
        var list = List(policy);
        list.Clear();
        list.AddRange(List(other).Select(settings => settings.Copy()));
        Sync(policy);
    }

    // Copies every group's settings into its members' entries
    public static void Sync(
        DrugPolicy policy
    )
    {
        if (policy == null || DrugGroups.All.Count == 0)
            return;
        var entries = Entries(policy);
        foreach (var group in DrugGroups.All)
        {
            if (group.members.Any(entries.ContainsKey))
                Sync(policy, group, entries);
        }
    }

    public static void Sync(
        DrugPolicy policy,
        DrugGroup group
    ) => Sync(policy, group, Entries(policy));

    private static void Sync(
        DrugPolicy policy,
        DrugGroup group,
        Dictionary<ThingDef, DrugPolicyEntry> entries
    )
    {
        var settings = For(policy, group);
        var carrier = true;
        foreach (var drug in group.members)
        {
            if (!entries.TryGetValue(drug, out var entry))
                continue;
            var enabled = settings.Enabled(drug);
            entry.allowedForAddiction = settings.allowedForAddiction;
            entry.allowedForJoy = enabled && settings.allowedForJoy && drug.IsPleasureDrug;
            entry.allowScheduled = enabled && settings.allowScheduled;
            entry.daysFrequency = settings.daysFrequency;
            entry.onlyIfMoodBelow = settings.onlyIfMoodBelow;
            entry.onlyIfJoyBelow = settings.onlyIfJoyBelow;
            // The group's carry count goes on its first enabled member alone: the mod carries for the whole group itself,
            // and without the mod that member keeps the count
            var take = enabled && carrier ? settings.takeToInventory : 0;
            if (enabled)
                carrier = false;
            if (entry.takeToInventory != take)
            {
                entry.takeToInventory = take;
                entry.takeToInventoryTempBuffer = null;
            }
        }
    }

    public static void SyncAllPolicies()
    {
        var policies = Current.Game?.drugPolicyDatabase?.AllPolicies;
        if (policies == null)
            return;
        foreach (var policy in policies)
            Sync(policy);
    }
}

public static class Tolerance
{
    private static readonly Dictionary<ThingDef, HediffDef> hediffs = new();

    // The tolerance hediff a drug builds, or null
    public static HediffDef HediffFor(
        ThingDef drug
    )
    {
        if (!hediffs.TryGetValue(drug, out var hediff))
            hediffs[drug] = hediff = DrugStatsUtility.GetToleranceGiver(drug)?.hediffDef;
        return hediff;
    }

    public static float Of(
        Pawn pawn,
        ThingDef drug
    )
    {
        var hediff = HediffFor(drug);
        return hediff == null ? 0f : pawn.health?.hediffSet?.GetFirstHediffOfDef(hediff)?.Severity ?? 0f;
    }

    // Whether the group's tolerance limit stops the pawn taking this drug now
    public static bool Blocks(
        Pawn pawn,
        ThingDef drug,
        GroupSettings settings
    ) => settings != null && settings.onlyIfToleranceBelow < 1f && Of(pawn, drug) >= settings.onlyIfToleranceBelow;
}
