using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace Ordo.DrugPolicyUi;

// One group as it stands: the def's members with the player's changes applied
public class DrugGroup : IRenameable
{
    public readonly string id;
    public readonly DrugGroupDef def;
    public string label;

    // Members in the order pawns take them. Only drugs that are loaded, and each in this group alone.
    public readonly List<ThingDef> members = new();

    public DrugGroup(
        string id,
        DrugGroupDef def,
        string label
    )
    {
        this.id = id;
        this.def = def;
        this.label = label;
    }

    public bool Custom => def == null;

    public string LabelCap => label.CapitalizeFirst();

    public bool AnyAddictive => members.Any(drug => drug.IsAddictiveDrug);
    public bool AnyForJoy => members.Any(drug => drug.IsPleasureDrug);
    public bool AnyBuildsTolerance => members.Any(drug => Tolerance.HediffFor(drug) != null);

    public string RenamableLabel
    {
        get => label;
        set => DrugGroups.Rename(this, value);
    }

    public string BaseLabel => def?.LabelCap ?? label;
    public string InspectLabel => LabelCap;

    public override string ToString() => id;
}

// Every group, rebuilt from the defs and the saved changes whenever either changes. Edits save the settings at once.
public static class DrugGroups
{
    public const string CustomPrefix = "Custom_";

    private static List<DrugGroup> groups;
    private static DrugGroup[] groupByDrug;
    private static List<ThingDef> allPolicyDrugs;

    // Goes up with every change to groups or members, for caches that depend on them
    public static int Version { get; private set; }

    public static DrugGroupsSettings Settings => PolicyThings.PolicyThingsMod.Settings;

    // What the game puts in a drug policy (DrugPolicy.InitializeIfNeeded)
    public static bool IsPolicyDrug(
        ThingDef def
    ) => def.category == ThingCategory.Item && def.IsDrug;

    public static List<ThingDef> AllPolicyDrugs => allPolicyDrugs ??= DefDatabase<ThingDef>.AllDefsListForReading
        .Where(IsPolicyDrug)
        .OrderBy(drug => drug.GetCompProperties<CompProperties_Drug>()?.listOrder ?? float.MaxValue)
        .ThenBy(drug => drug.label)
        .ToList();

    public static IReadOnlyList<DrugGroup> All
    {
        get
        {
            EnsureBuilt();
            return groups;
        }
    }

    public static DrugGroup GroupOf(
        ThingDef drug
    )
    {
        if (drug == null)
            return null;
        EnsureBuilt();
        return drug.index < groupByDrug.Length ? groupByDrug[drug.index] : null;
    }

    public static DrugGroup Get(
        string id
    ) => All.FirstOrDefault(group => group.id == id);

    // Forgets everything worked out from defs, after a def reload
    public static void Rebuild()
    {
        allPolicyDrugs = null;
        groups = null;
        Version++;
        EnsureBuilt();
        PolicyGroups.SyncAllPolicies();
    }

    private static void EnsureBuilt()
    {
        if (groups != null)
            return;

        groups = new List<DrugGroup>();
        groupByDrug = new DrugGroup[DefDatabase<ThingDef>.DefCount];
        var saved = Settings.groups.ToDictionary(group => group.id);

        foreach (var def in DefDatabase<DrugGroupDef>.AllDefsListForReading.OrderBy(def => def.order).ThenBy(def => def.defName))
        {
            saved.TryGetValue(def.defName, out var change);
            if (change?.deleted == true)
                continue;
            var group = new DrugGroup(def.defName, def, change?.label ?? def.label);
            if (change != null)
                AddMembers(group, change.members.Select(DefDatabase<ThingDef>.GetNamedSilentFail));
            AddMembers(group, def.DefaultMembers().Where(drug => change == null || !change.removed.Contains(drug.defName)));
            groups.Add(group);
        }

        foreach (var change in Settings.groups.Where(group => group.Custom && !group.deleted))
        {
            var group = new DrugGroup(change.id, null, change.label ?? change.id);
            AddMembers(group, change.members.Select(DefDatabase<ThingDef>.GetNamedSilentFail));
            groups.Add(group);
        }
    }

    // Adds the drugs no earlier group has claimed
    private static void AddMembers(
        DrugGroup group,
        IEnumerable<ThingDef> drugs
    )
    {
        foreach (var drug in drugs)
        {
            if (drug == null || !IsPolicyDrug(drug) || drug.index >= groupByDrug.Length || groupByDrug[drug.index] != null)
                continue;
            groupByDrug[drug.index] = group;
            group.members.Add(drug);
        }
    }

    // The saved change for a group, made if there isn't one yet. A new one for a ready-made group starts from its members as
    // they are, so changing one thing keeps the rest.
    private static SavedGroup Change(
        DrugGroup group
    )
    {
        var change = Settings.groups.FirstOrDefault(saved => saved.id == group.id);
        if (change != null)
            return change;
        change = new SavedGroup { id = group.id, members = group.members.Select(drug => drug.defName).ToList() };
        Settings.groups.Add(change);
        return change;
    }

    private static void Changed()
    {
        Settings.Write();
        groups = null;
        Version++;
        PolicyGroups.SyncAllPolicies();
    }

    public static DrugGroup Create(
        string label,
        ThingDef firstMember = null
    )
    {
        var id = CustomPrefix + Settings.nextCustomId++;
        Settings.groups.Add(new SavedGroup { id = id, label = label });
        if (firstMember != null)
            TakeOut(firstMember);
        var change = Settings.groups.First(saved => saved.id == id);
        if (firstMember != null)
            change.members.Add(firstMember.defName);
        Changed();
        return Get(id);
    }

    public static void Rename(
        DrugGroup group,
        string label
    )
    {
        if (label.NullOrEmpty() || label == group.label)
            return;
        Change(group).label = label;
        Changed();
    }

    public static void Delete(
        DrugGroup group
    )
    {
        if (group.Custom)
            Settings.groups.RemoveAll(saved => saved.id == group.id);
        else
            Change(group).deleted = true;
        Changed();
    }

    // Puts a ready-made group back as its def has it, or brings it back if deleted
    public static void Reset(
        DrugGroupDef def
    )
    {
        Settings.groups.RemoveAll(saved => saved.id == def.defName);
        Changed();
    }

    public static void ResetAll()
    {
        Settings.groups.Clear();
        Changed();
    }

    // Moves a drug into a group, at the end, out of any group it was in
    public static void Add(
        DrugGroup group,
        ThingDef drug
    )
    {
        if (GroupOf(drug) == group)
            return;
        TakeOut(drug);
        var change = Change(group);
        change.removed.Remove(drug.defName);
        change.members.RemoveAll(name => name == drug.defName);
        change.members.Add(drug.defName);
        Changed();
    }

    public static void Remove(
        ThingDef drug
    )
    {
        if (GroupOf(drug) == null)
            return;
        TakeOut(drug);
        Changed();
    }

    // Takes a drug out of its group's saved change, without saving
    private static void TakeOut(
        ThingDef drug
    )
    {
        var group = GroupOf(drug);
        if (group == null)
            return;
        var change = Change(group);
        change.members.RemoveAll(name => name == drug.defName);
        if (group.def != null && group.def.DefaultMembers().Contains(drug) && !change.removed.Contains(drug.defName))
            change.removed.Add(drug.defName);
    }

    // Gives a group its members in a new order. Members not listed keep their places after the listed ones.
    public static void Reorder(
        DrugGroup group,
        List<ThingDef> order
    )
    {
        var members = order.Where(group.members.Contains).Concat(group.members.Where(drug => !order.Contains(drug))).ToList();
        if (members.SequenceEqual(group.members))
            return;
        Change(group).members = members.Select(drug => drug.defName).ToList();
        Changed();
    }
}
