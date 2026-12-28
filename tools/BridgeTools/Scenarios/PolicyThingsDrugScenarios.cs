using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using HarmonyLib;
using Ordo.DrugPolicyUi;
using Ordo.PolicyThings;
using RimWorld;
using Verse;
using Verse.AI;
using Patches = Ordo.DrugPolicyUi.Patches;

namespace Ordo.BridgeTools.Scenarios;

// Core has few drugs, so most scenarios make a group of their own from Core's (beer, smokeleaf, psychite tea). Every scenario
// that changes the groups puts the saved settings back in a finally, and works on a policy of its own that it deletes after.
public static class PolicyThingsDrugScenarios
{
    // Suites: "setup" for defs and patches, "groups" for editing groups, "policy" for per-policy settings and saving,
    // "schedule" for the shared cooldown, pick order and tolerance limit, "carry" for group carry counts, "ui" for the
    // window's rows and the Assign tab readout
    public static readonly List<Scenario> All = new()
    {
        new("setup_defs_and_patches", "setup", DefsAndPatches),
        new("groups_edit_and_save", "groups", EditAndSave),
        new("groups_ready_made_changes", "groups", ReadyMadeChanges),
        new("policy_sync_into_entries", "policy", SyncIntoEntries),
        new("policy_starts_from_entries", "policy", StartsFromEntries),
        new("policy_saved_and_copied", "policy", SavedAndCopied),
        new("schedule_shared_cooldown", "schedule", SharedCooldown),
        new("schedule_several_a_day", "schedule", SeveralADay),
        new("schedule_pick_order", "schedule", PickOrder),
        new("schedule_tolerance_limit", "schedule", ToleranceLimit),
        new("carry_group_count", "carry", GroupCarryCount),
        new("ui_rows", "ui", Rows),
        new("ui_readout", "ui", Readout)
    };

    private static ThingDef Beer => ThingDefOf.Beer;
    private static ThingDef Smokeleaf => DefDatabase<ThingDef>.GetNamed("SmokeleafJoint");
    private static ThingDef PsychiteTea => DefDatabase<ThingDef>.GetNamed("PsychiteTea");

    private static string Names(
        IEnumerable<ThingDef> drugs
    ) => string.Join(", ", drugs.Select(drug => drug.defName));

    // The groups' saved settings as they were, put back by Dispose
    private sealed class SettingsBackup : IDisposable
    {
        private readonly List<SavedGroup> groups;
        private readonly int nextCustomId;

        public SettingsBackup()
        {
            var settings = PolicyThingsMod.Settings;
            groups = settings.groups.Select(Clone).ToList();
            nextCustomId = settings.nextCustomId;
        }

        private static SavedGroup Clone(
            SavedGroup group
        ) => new()
        {
            id = group.id,
            label = group.label,
            members = new List<string>(group.members),
            removed = new List<string>(group.removed),
            deleted = group.deleted
        };

        public void Dispose()
        {
            var settings = PolicyThingsMod.Settings;
            settings.groups = groups;
            settings.nextCustomId = nextCustomId;
            settings.Write();
            DrugGroups.Rebuild();
        }
    }

    // A policy of the scenario's own, deleted after
    private sealed class TempPolicy : IDisposable
    {
        public readonly DrugPolicy Policy = Current.Game.drugPolicyDatabase.MakeNewDrugPolicy();

        public void Dispose()
        {
            foreach (var pawn in PawnsFinder.AllMapsCaravansAndTravellingTransporters_Alive.Where(pawn => pawn.drugs?.CurrentPolicy == Policy))
                pawn.drugs.CurrentPolicy = Current.Game.drugPolicyDatabase.DefaultDrugPolicy();
            Current.Game.drugPolicyDatabase.AllPolicies.Remove(Policy);
        }
    }

    // A group of Core drugs, made with the mod's own calls
    private static DrugGroup TestGroup(
        params ThingDef[] drugs
    )
    {
        var group = DrugGroups.Create("test group", drugs[0]);
        foreach (var drug in drugs.Skip(1))
            DrugGroups.Add(group, drug);
        return DrugGroups.Get(group.id);
    }

    // A colonist who will take any drug: no teetotaler or drug-desire trait, undrafted
    private static Pawn DrugTaker(
        ScenarioContext context,
        DrugPolicy policy
    )
    {
        var pawn = context.Colonist(0, 0);
        pawn.drafter.Drafted = false;
        var trait = pawn.story?.traits?.GetTrait(TraitDefOf.DrugDesire);
        if (trait != null)
            pawn.story.traits.RemoveTrait(trait);
        pawn.drugs.CurrentPolicy = policy;
        return pawn;
    }

    private static void Took(
        Pawn pawn,
        ThingDef drug
    ) => pawn.drugs.Notify_DrugIngested(ThingMaker.MakeThing(drug));

    private static void Schedule(
        DrugPolicy policy,
        DrugGroup group,
        float daysFrequency
    )
    {
        var settings = PolicyGroups.For(policy, group);
        settings.allowScheduled = true;
        settings.daysFrequency = daysFrequency;
        settings.onlyIfMoodBelow = 1f;
        settings.onlyIfJoyBelow = 1f;
        settings.disabled.Clear();
        PolicyGroups.Sync(policy, group);
    }

    private static Task DefsAndPatches(
        ScenarioContext context
    )
    {
        var defs = DefDatabase<DrugGroupDef>.AllDefsListForReading;
        context.Check($"nine ready-made groups: {string.Join(", ", defs.Select(def => def.defName))}", defs.Count == 9);
        var light = DrugGroups.Get("Ordo_DrugGroup_LightDrugs");
        context.Check($"Light drugs holds Core's smokeleaf first and psychite tea: {(light == null ? "missing" : Names(light.members))}",
            light != null && light.members.FirstOrDefault() == Smokeleaf && light.members.Contains(PsychiteTea));
        var cocktails = DefDatabase<DrugGroupDef>.GetNamedSilentFail("Ordo_DrugGroup_Cocktails");
        var alcoholDef = DefDatabase<DrugGroupDef>.GetNamedSilentFail("Ordo_DrugGroup_Alcohol");
        context.Check($"Cocktails comes before Alcohol, so it claims the cocktails Alcohol's chemical would take: {cocktails?.order} < {alcoholDef?.order}",
            cocktails != null && alcoholDef != null && cocktails.order < alcoholDef.order && cocktails.drugs.Count == 4);
        context.Check($"Alcohol leaves out the corpse rums: [{string.Join(",", alcoholDef?.exclude ?? new List<string>())}]",
            alcoholDef != null && alcoholDef.exclude.Contains("AM_CorpseRumBasic") && alcoholDef.exclude.Contains("AM_CorpseRumFine"));
        var alcohol = DrugGroups.Get("Ordo_DrugGroup_Alcohol");
        context.Check($"Alcohol holds beer, from Core: {(alcohol == null ? "missing" : Names(alcohol.members))}", alcohol != null && alcohol.members.Contains(Beer));
        context.Check("beer's group is Alcohol", DrugGroups.GroupOf(Beer) == alcohol);
        var confections = DrugGroups.Get("Ordo_DrugGroup_Confections");
        context.Check($"Confections has no members without VCE Bakery: {(confections == null ? "missing" : Names(confections.members))}",
            confections != null && (confections.members.Count == 0 || ModsConfig.IsActive("vanillaexpanded.vcookebakery")));
        context.Check($"every patch applied: failed [{string.Join(", ", Patches.Failed)}]", Patches.Failed.Count == 0);

        var patched = new[]
        {
            AccessTools.Method(typeof(Pawn_DrugPolicyTracker), nameof(Pawn_DrugPolicyTracker.AllowedToTakeScheduledNow)),
            AccessTools.Method(typeof(JobGiver_TakeDrugsForDrugPolicy), "TryGiveJob"),
            AccessTools.Method(typeof(Dialog_ManageDrugPolicies), "DoContentsRect"),
            AccessTools.Method(typeof(DrugPolicy), nameof(DrugPolicy.ExposeData))
        };
        foreach (var method in patched)
        {
            var info = Harmony.GetPatchInfo(method);
            context.Check($"{method.DeclaringType?.Name}.{method.Name} has the mod's patch",
                info != null && info.Prefixes.Concat(info.Postfixes).Any(patch => patch.owner == PolicyThingsMod.HarmonyId));
        }

        return Task.CompletedTask;
    }

    private static Task EditAndSave(
        ScenarioContext context
    )
    {
        using var backup = new SettingsBackup();
        var group = TestGroup(Smokeleaf, PsychiteTea);
        context.Check($"a new group holds what was added, in order: {Names(group.members)}", group.members.SequenceEqual(new[] { Smokeleaf, PsychiteTea }));
        context.Check("its drugs report it as their group", DrugGroups.GroupOf(Smokeleaf) == group && DrugGroups.GroupOf(PsychiteTea) == group);
        var saved = PolicyThingsMod.Settings.groups.FirstOrDefault(change => change.id == group.id);
        context.Check($"saved as a custom group: {saved?.id} [{string.Join(",", saved?.members ?? new List<string>())}]",
            saved != null && saved.Custom && saved.members.SequenceEqual(new[] { "SmokeleafJoint", "PsychiteTea" }));

        PolicyWindow.Reorder(group, group.members.ToList(), 1, 0);
        group = DrugGroups.Get(group.id);
        context.Check($"dragging the second up puts it first: {Names(group.members)}", group.members.SequenceEqual(new[] { PsychiteTea, Smokeleaf }));

        DrugGroups.Rename(group, "smokes and tea");
        context.Check("renamed, and saved", DrugGroups.Get(group.id).label == "smokes and tea" && saved.label == "smokes and tea");

        // Beer moves from Alcohol into this group, and out of Alcohol
        DrugGroups.Add(DrugGroups.Get(group.id), Beer);
        var alcohol = DrugGroups.Get("Ordo_DrugGroup_Alcohol");
        context.Check($"beer moved in: {Names(DrugGroups.Get(group.id).members)}; Alcohol: {Names(alcohol.members)}",
            DrugGroups.GroupOf(Beer).id == group.id && !alcohol.members.Contains(Beer));

        DrugGroups.Remove(Smokeleaf);
        context.Check("a removed drug is in no group", DrugGroups.GroupOf(Smokeleaf) == null);

        DrugGroups.Delete(DrugGroups.Get(group.id));
        context.Check("a deleted custom group is gone, settings and all",
            DrugGroups.Get(group.id) == null && PolicyThingsMod.Settings.groups.All(change => change.id != group.id) && DrugGroups.GroupOf(PsychiteTea) == null);
        return Task.CompletedTask;
    }

    private static Task ReadyMadeChanges(
        ScenarioContext context
    )
    {
        using var backup = new SettingsBackup();
        var def = DefDatabase<DrugGroupDef>.GetNamed("Ordo_DrugGroup_Alcohol");
        var alcohol = DrugGroups.Get(def.defName);
        DrugGroups.Add(alcohol, Smokeleaf);
        alcohol = DrugGroups.Get(def.defName);
        context.Check($"a drug added to a ready-made group goes on the end: {Names(alcohol.members)}", alcohol.members.Last() == Smokeleaf && alcohol.members[0] == Beer);
        context.Check("the add menu lists Alcohol but no group without loaded drugs",
            PolicyWindow.AddToGroupOptions(PsychiteTea).Any(option => option.Label == alcohol.LabelCap)
            && (ModsConfig.IsActive("vanillaexpanded.vcookebakery") || PolicyWindow.AddToGroupOptions(PsychiteTea).All(option => option.Label != "Confections")));
        DrugGroups.Remove(Smokeleaf);
        DrugGroups.Remove(Beer);
        var saved = PolicyThingsMod.Settings.groups.FirstOrDefault(change => change.id == def.defName);
        context.Check($"taking beer out of Alcohol records it as removed: [{string.Join(",", saved?.removed ?? new List<string>())}]",
            saved != null && saved.removed.Contains("Beer") && DrugGroups.GroupOf(Beer) == null);

        DrugGroups.Add(DrugGroups.Get(def.defName), Beer);
        context.Check("putting it back clears that", !saved.removed.Contains("Beer") && DrugGroups.GroupOf(Beer)?.id == def.defName);

        DrugGroups.Delete(DrugGroups.Get(def.defName));
        context.Check("a deleted ready-made group is gone, and kept as deleted so the def doesn't bring it back",
            DrugGroups.Get(def.defName) == null && PolicyThingsMod.Settings.groups.Any(change => change.id == def.defName && change.deleted));

        DrugGroups.Reset(def);
        alcohol = DrugGroups.Get(def.defName);
        context.Check($"reset brings it back as the def has it: {(alcohol == null ? "missing" : Names(alcohol.members))}",
            alcohol != null && alcohol.members.Contains(Beer) && PolicyThingsMod.Settings.groups.All(change => change.id != def.defName));
        return Task.CompletedTask;
    }

    private static Task SyncIntoEntries(
        ScenarioContext context
    )
    {
        using var backup = new SettingsBackup();
        using var temp = new TempPolicy();
        var policy = temp.Policy;
        var group = TestGroup(Beer, Smokeleaf);
        var settings = PolicyGroups.For(policy, group);
        settings.allowScheduled = true;
        settings.allowedForJoy = true;
        settings.daysFrequency = 3f;
        settings.onlyIfMoodBelow = 0.4f;
        settings.takeToInventory = 2;
        PolicyGroups.Sync(policy, group);
        var beer = policy[Beer];
        var smokeleaf = policy[Smokeleaf];
        context.Check($"members take the group's schedule: beer {beer.allowScheduled}/{beer.daysFrequency}/{beer.onlyIfMoodBelow}, smokeleaf {smokeleaf.allowScheduled}/{smokeleaf.daysFrequency}",
            beer.allowScheduled && smokeleaf.allowScheduled && beer.daysFrequency == 3f && smokeleaf.daysFrequency == 3f && smokeleaf.onlyIfMoodBelow == 0.4f);
        context.Check($"and recreation: beer {beer.allowedForJoy}, smokeleaf {smokeleaf.allowedForJoy}", beer.allowedForJoy && smokeleaf.allowedForJoy);
        context.Check($"the carry count goes on the first member alone: beer {beer.takeToInventory}, smokeleaf {smokeleaf.takeToInventory}",
            beer.takeToInventory == 2 && smokeleaf.takeToInventory == 0);

        settings.SetEnabled(Beer, false);
        PolicyGroups.Sync(policy, group);
        context.Check($"a member switched off isn't scheduled, used for recreation or carried; the carry count moves on: beer {beer.allowScheduled}/{beer.allowedForJoy}/{beer.takeToInventory}, smokeleaf {smokeleaf.takeToInventory}",
            !beer.allowScheduled && !beer.allowedForJoy && beer.takeToInventory == 0 && smokeleaf.takeToInventory == 2 && smokeleaf.allowScheduled);
        return Task.CompletedTask;
    }

    private static Task StartsFromEntries(
        ScenarioContext context
    )
    {
        using var backup = new SettingsBackup();
        // The group exists before the policy has seen it, as when a save from before the mod loads: a policy made outside the
        // database, so no patch has given it group settings yet
        var group = TestGroup(Beer, Smokeleaf, PsychiteTea);
        var policy = new DrugPolicy(9999, "from an old save");
        // Set per drug: smokeleaf scheduled every 2 days, beer allowed for recreation, tea unused
        policy[Smokeleaf].allowScheduled = true;
        policy[Smokeleaf].daysFrequency = 2f;
        policy[Beer].allowScheduled = false;
        policy[Beer].allowedForJoy = true;
        policy[PsychiteTea].allowScheduled = false;
        policy[PsychiteTea].allowedForJoy = false;
        policy[PsychiteTea].takeToInventory = 0;

        var settings = PolicyGroups.For(policy, group);
        PolicyGroups.Sync(policy, group);
        context.Check($"the group starts from its first scheduled member: scheduled {settings.allowScheduled}, every {settings.daysFrequency} days",
            settings.allowScheduled && settings.daysFrequency == 2f);
        context.Check($"members the policy didn't use start off: [{string.Join(",", settings.disabled)}]",
            settings.disabled.SequenceEqual(new[] { "PsychiteTea" }));
        context.Check("so psychite tea stays unscheduled", !policy[PsychiteTea].allowScheduled);
        return Task.CompletedTask;
    }

    private static Task SavedAndCopied(
        ScenarioContext context
    )
    {
        using var backup = new SettingsBackup();
        using var temp = new TempPolicy();
        var policy = temp.Policy;
        var group = TestGroup(Beer, Smokeleaf);
        var settings = PolicyGroups.For(policy, group);
        settings.allowScheduled = true;
        settings.daysFrequency = 4f;
        settings.onlyIfToleranceBelow = 0.3f;
        settings.takeToInventory = 3;
        settings.SetEnabled(Smokeleaf, false);
        PolicyGroups.Sync(policy, group);

        using var copyTemp = new TempPolicy();
        copyTemp.Policy.CopyFrom(policy);
        var copied = PolicyGroups.For(copyTemp.Policy, group);
        context.Check($"a copied policy has its own copy of the group settings: every {copied.daysFrequency} days, tolerance {copied.onlyIfToleranceBelow}, off [{string.Join(",", copied.disabled)}]",
            copied != settings && copied.daysFrequency == 4f && copied.onlyIfToleranceBelow == 0.3f && copied.disabled.SequenceEqual(new[] { "SmokeleafJoint" }));
        copied.daysFrequency = 9f;
        context.Check("changing the copy leaves the original", settings.daysFrequency == 4f);

        var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ordo_drugpolicyui_test.xml");
        try
        {
            Scribe.saver.InitSaving(path, "test");
            Scribe_Deep.Look(ref policy, "policy");
            Scribe.saver.FinalizeSaving();

            DrugPolicy loaded = null;
            Scribe.loader.InitLoading(path);
            Scribe_Deep.Look(ref loaded, "policy");
            Scribe.loader.FinalizeLoading();
            var loadedSettings = loaded == null ? null : PolicyGroups.For(loaded, group);
            context.Check($"saved and loaded: every {loadedSettings?.daysFrequency} days, tolerance {loadedSettings?.onlyIfToleranceBelow}, carry {loadedSettings?.takeToInventory}, off [{string.Join(",", loadedSettings?.disabled ?? new List<string>())}]",
                loadedSettings != null && loadedSettings.allowScheduled && loadedSettings.daysFrequency == 4f && loadedSettings.onlyIfToleranceBelow == 0.3f
                && loadedSettings.takeToInventory == 3 && loadedSettings.disabled.SequenceEqual(new[] { "SmokeleafJoint" }));
        }
        finally
        {
            System.IO.File.Delete(path);
        }

        return Task.CompletedTask;
    }

    private static Task SharedCooldown(
        ScenarioContext context
    )
    {
        using var backup = new SettingsBackup();
        using var temp = new TempPolicy();
        var policy = temp.Policy;
        var group = TestGroup(Beer, Smokeleaf);
        Schedule(policy, group, 2f);
        var pawn = DrugTaker(context, policy);

        context.Check("before any dose, smokeleaf is allowed", pawn.drugs.AllowedToTakeScheduledNow(Smokeleaf));
        Took(pawn, Beer);
        context.Check("a beer today blocks smokeleaf too: they share the group's every-2-days schedule", !pawn.drugs.AllowedToTakeScheduledNow(Smokeleaf));
        context.Check("and blocks beer itself", !pawn.drugs.AllowedToTakeScheduledNow(Beer));

        DrugGroups.Remove(Smokeleaf);
        policy[Smokeleaf].allowScheduled = true;
        policy[Smokeleaf].daysFrequency = 2f;
        context.Check("taken out of the group, smokeleaf is timed on its own again", pawn.drugs.AllowedToTakeScheduledNow(Smokeleaf));
        return Task.CompletedTask;
    }

    private static Task SeveralADay(
        ScenarioContext context
    )
    {
        using var backup = new SettingsBackup();
        using var temp = new TempPolicy();
        var policy = temp.Policy;
        var group = TestGroup(Beer, Smokeleaf);
        Schedule(policy, group, 0.5f);
        var pawn = DrugTaker(context, policy);

        Took(pawn, Beer);
        context.Check("one of two daily doses taken: another is allowed", pawn.drugs.AllowedToTakeScheduledNow(Smokeleaf));
        Took(pawn, Smokeleaf);
        context.Check("a beer and a joint make two: no more of either today",
            !pawn.drugs.AllowedToTakeScheduledNow(Beer) && !pawn.drugs.AllowedToTakeScheduledNow(Smokeleaf));
        return Task.CompletedTask;
    }

    private static Task PickOrder(
        ScenarioContext context
    )
    {
        using var backup = new SettingsBackup();
        using var temp = new TempPolicy();
        var policy = temp.Policy;
        var group = TestGroup(Smokeleaf, Beer);
        Schedule(policy, group, 1f);
        var pawn = DrugTaker(context, policy);
        context.Place(Beer, 2, 0);
        context.Place(Smokeleaf, 3, 0);
        var giver = new JobGiver_TakeDrugsForDrugPolicy();

        var policyOrder = Enumerable.Range(0, policy.Count).Select(i => policy[i].drug).Where(drug => drug == Beer || drug == Smokeleaf).ToList();
        var job = giver.TryGiveJob(pawn);
        context.Check($"the group's first member is taken (policy lists {Names(policyOrder)}): {job?.targetA.Thing?.def.defName ?? "no job"}",
            job?.targetA.Thing?.def == Smokeleaf);

        PolicyWindow.Reorder(DrugGroups.Get(group.id), DrugGroups.Get(group.id).members.ToList(), 1, 0);
        job = giver.TryGiveJob(pawn);
        context.Check($"after reordering, beer is first: {job?.targetA.Thing?.def.defName ?? "no job"}", job?.targetA.Thing?.def == Beer);

        var settings = PolicyGroups.For(policy, DrugGroups.Get(group.id));
        settings.SetEnabled(Beer, false);
        PolicyGroups.Sync(policy, DrugGroups.Get(group.id));
        job = giver.TryGiveJob(pawn);
        context.Check($"with beer switched off, smokeleaf: {job?.targetA.Thing?.def.defName ?? "no job"}", job?.targetA.Thing?.def == Smokeleaf);

        // A carried member wins over a first member that's a walk away
        settings.SetEnabled(Beer, true);
        PolicyGroups.Sync(policy, DrugGroups.Get(group.id));
        var carried = ThingMaker.MakeThing(Smokeleaf);
        pawn.inventory.innerContainer.TryAdd(carried);
        job = giver.TryGiveJob(pawn);
        context.Check($"a carried smokeleaf beats beer on the floor: {job?.targetA.Thing?.def.defName ?? "no job"} carried={job?.targetA.Thing == carried}",
            job?.targetA.Thing == carried);
        return Task.CompletedTask;
    }

    private static Task ToleranceLimit(
        ScenarioContext context
    )
    {
        using var backup = new SettingsBackup();
        using var temp = new TempPolicy();
        var policy = temp.Policy;
        var group = TestGroup(Beer, Smokeleaf);
        Schedule(policy, group, 1f);
        var settings = PolicyGroups.For(policy, group);
        settings.allowedForJoy = true;
        settings.onlyIfToleranceBelow = 0.2f;
        PolicyGroups.Sync(policy, group);
        var pawn = DrugTaker(context, policy);

        var toleranceDef = Tolerance.HediffFor(Beer);
        context.Check($"beer builds a tolerance: {toleranceDef?.defName ?? "none"}", toleranceDef != null);
        if (toleranceDef == null)
            return Task.CompletedTask;
        context.Check("with no tolerance, beer is allowed", pawn.drugs.AllowedToTakeScheduledNow(Beer));
        var hediff = HediffMaker.MakeHediff(toleranceDef, pawn);
        hediff.Severity = 0.5f;
        pawn.health.AddHediff(hediff);
        context.Check($"at tolerance {Tolerance.Of(pawn, Beer):F2}, over the 0.2 limit, beer isn't taken on schedule", !pawn.drugs.AllowedToTakeScheduledNow(Beer));
        context.Check("smokeleaf, a different tolerance, still is", pawn.drugs.AllowedToTakeScheduledNow(Smokeleaf));

        var beer = context.Place(Beer, 2, 0);
        var joyGiver = (JoyGiver_Ingest)DefDatabase<JoyGiverDef>.GetNamed("TakeDrug").Worker;
        context.Check("nor for recreation", !joyGiver.CanIngestForJoy(pawn, beer));
        settings.onlyIfToleranceBelow = 1f;
        context.Check("with no limit, recreation is allowed again", joyGiver.CanIngestForJoy(pawn, beer));
        return Task.CompletedTask;
    }

    private static Task GroupCarryCount(
        ScenarioContext context
    )
    {
        using var backup = new SettingsBackup();
        using var temp = new TempPolicy();
        var policy = temp.Policy;
        var group = TestGroup(Beer, Smokeleaf);
        var settings = PolicyGroups.For(policy, group);
        settings.takeToInventory = 2;
        PolicyGroups.Sync(policy, group);
        var pawn = DrugTaker(context, policy);
        context.Place(Beer, 2, 0, stackCount: 5);
        context.Place(Smokeleaf, 3, 0, stackCount: 5);
        var giver = new JobGiver_MoveDrugsToInventory();

        context.Check("the game's own carrying is off for a grouped drug", !pawn.drugs.AllowedToTakeToInventory(Beer));
        context.Check($"short of the group's 2, the carry job has priority: {giver.GetPriority(pawn)}", giver.GetPriority(pawn) > 0f);
        var job = giver.TryGiveJob(pawn);
        context.Check($"it fetches 2 of the first member: {job?.def.defName} {job?.targetA.Thing?.def.defName} x{job?.count}",
            job?.def == JobDefOf.TakeInventory && job.targetA.Thing?.def == Beer && job.count == 2);

        var carried = ThingMaker.MakeThing(Smokeleaf);
        carried.stackCount = 2;
        pawn.inventory.innerContainer.TryAdd(carried);
        context.Check($"carrying 2 smokeleaf fills the group: carried {GroupCarry.Carried(pawn, group)}, job {giver.TryGiveJob(pawn)?.def.defName ?? "none"}",
            GroupCarry.Carried(pawn, group) == 2 && giver.TryGiveJob(pawn) == null);

        Schedule(policy, group, 1f);
        var ingest = DrugAIUtility.IngestAndTakeToInventoryJob(context.Map.listerThings.ThingsOfDef(Beer).First(), pawn);
        context.Check($"a scheduled dose picks up no extras: {ingest.takeExtraIngestibles}", ingest.takeExtraIngestibles == 0);
        return Task.CompletedTask;
    }

    private static Task Rows(
        ScenarioContext context
    )
    {
        using var backup = new SettingsBackup();
        using var temp = new TempPolicy();
        var policy = temp.Policy;
        var group = TestGroup(Smokeleaf, PsychiteTea);
        PolicyWindow.SetExpanded(group, false);
        PolicyWindow.BuildRows(policy);
        var rows = PolicyWindow.RowsForTest;
        string Describe() => string.Join(" ", PolicyWindow.RowsForTest.Select(row => $"{row.kind}:{row.label}"));
        context.Check($"a closed group is one row, members hidden: {Describe()}",
            rows.Any(row => row.kind == "Group" && row.label == group.id) && rows.All(row => row.label != "SmokeleafJoint"));
        context.Check("Alcohol shows, as beer is loaded", rows.Any(row => row.kind == "Group" && row.label == "Ordo_DrugGroup_Alcohol"));
        context.Check("Confections doesn't, without its mod",
            ModsConfig.IsActive("vanillaexpanded.vcookebakery") || rows.All(row => row.label != "Ordo_DrugGroup_Confections"));
        context.Check("grouped drugs aren't listed on their own; others are, after a section row",
            rows.All(row => !(row.kind == "Single" && (row.label == "SmokeleafJoint" || row.label == "Beer")))
            && rows.Any(row => row.kind == "Section") && rows.Any(row => row.kind == "Single" && row.label == "Yayo"));

        PolicyWindow.SetExpanded(group, true);
        PolicyWindow.BuildRows(policy);
        var members = PolicyWindow.RowsForTest.SkipWhile(row => row.label != group.id).Skip(1).TakeWhile(row => row.kind == "Member").Select(row => row.label).ToList();
        context.Check($"opened, its members follow it in order: {string.Join(", ", members)}", members.SequenceEqual(new[] { "SmokeleafJoint", "PsychiteTea" }));
        PolicyWindow.SetExpanded(group, false);
        return Task.CompletedTask;
    }

    private static Task Readout(
        ScenarioContext context
    )
    {
        using var backup = new SettingsBackup();
        using var temp = new TempPolicy();
        var policy = temp.Policy;
        var group = TestGroup(Beer, Smokeleaf);
        DrugGroups.Rename(group, "evening");
        group = DrugGroups.Get(group.id);
        Schedule(policy, group, 3f);
        var pawn = DrugTaker(context, policy);

        var text = CooldownReadout.Text(pawn);
        context.Check($"a scheduled group never taken is due now: {text}", text.Contains("Evening") && text.Contains("due now"));
        Took(pawn, Smokeleaf);
        text = CooldownReadout.Text(pawn);
        context.Check($"after a joint, due in 3 days, naming the last: {text}", text.Contains("due in 3 days") && text.IndexOf("smokeleaf joint", StringComparison.OrdinalIgnoreCase) >= 0);
        return Task.CompletedTask;
    }
}
