using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using HarmonyLib;
using Ordo.BillPolicies;
using Ordo.BillThings;
using RimWorld;
using UnityEngine;
using Verse;

namespace Ordo.BridgeTools.Scenarios;

// Each scenario builds its own benches and bills, works on policies of its own and deletes them after, and puts the
// default policy back as it was.
public static partial class ColonyRulesBillsPolicyScenarios
{
    // Suites: "setup" for patches, "sync" for sharing settings between bills, "bills" for copied, new and deleted
    // bills, "save" for saving a policy, "ui" for drawing the windows
    public static readonly List<Scenario> All = new()
    {
        new("setup_patches", "setup crafting", PatchesApplied),
        new("sync_shared_and_per_bill", "sync crafting", SharedAndPerBill),
        new("sync_switch_to_shared", "sync crafting", SwitchToShared),
        new("sync_not_applicable", "sync crafting", NotApplicable),
        new("sync_finished_iteration", "sync crafting", FinishedIteration),
        new("bills_copied_and_new", "bills crafting", CopiedAndNew),
        new("bills_pasted_bwm", "bills crafting", PastedWithBwm, requiresMod: "falconne.BWM"),
        new("bills_linked", "bills crafting", LinkedBills, requiresMod: "falconne.BWM"),
        new("bills_deleted", "bills crafting", Deleted),
        new("bills_new_bill_scopes", "bills crafting", NewBillScopes),
        new("bills_add_bills_list", "bills crafting", AddBillsList),
        new("bills_mismatch_and_reapply", "bills crafting", MismatchAndReapply),
        new("sync_edit_in_manage_window", "sync crafting", EditInManageWindow),
        new("save_policy", "save crafting", SavePolicy),
        new("save_library", "save crafting", SaveLibrary),
        new("ego_shared_counter", "ego crafting", SharedCounter, requiresMod: "Memegoddess.EverybodyGetsOne"),
        new("ego_per_person_mode", "ego crafting", PerPersonMode, requiresMod: "Memegoddess.EverybodyGetsOne"),
        new("ui_windows_draw", "ui crafting", WindowsDraw),
    };

    private const string ModId = BillThingsMod.HarmonyId;

    private static CraftingPolicies Policies => CraftingPolicies.Instance;

    // Policies made by a scenario, deleted with their bills unassigned; the others get their new-bill scopes back
    private sealed class TempPolicies : System.IDisposable
    {
        private readonly List<CraftingPolicy> before = Policies.All.ToList();
        private readonly Dictionary<CraftingPolicy, HashSet<string>> scopes = Policies.All.ToDictionary(policy => policy, policy => new HashSet<string>(policy.newBills));
        private readonly int nextId = Policies.NextId;

        public void Dispose()
        {
            foreach (var policy in Policies.All.Except(before).ToList())
                Policies.Delete(policy);
            foreach (var (policy, owned) in scopes)
                policy.newBills = owned;
            Policies.NextId = nextId;
        }
    }

    // The library as it was, put back and written out again
    private sealed class LibraryBackup : System.IDisposable
    {
        private readonly List<LibraryEntry> entries = BillThingsMod.Settings.library.ToList();

        public void Dispose()
        {
            BillThingsMod.Settings.library = entries;
            BillThingsMod.Settings.Write();
        }
    }

    private static Building_WorkTable Tailor(
        ScenarioContext context,
        int x
    ) => (Building_WorkTable)context.Build(ThingDef.Named("HandTailoringBench"), x, 0);

    private static Building_WorkTable Smithy(
        ScenarioContext context,
        int x
    ) => (Building_WorkTable)context.Build(ThingDef.Named("FueledSmithy"), x, 0);

    private static Task PatchesApplied(
        ScenarioContext context
    )
    {
        context.Check("the game has the policies component", Policies != null);
        foreach (var (type, name) in new[]
                 {
                     (typeof(Dialog_BillConfig), nameof(Dialog_BillConfig.DoWindowContents)),
                     (typeof(Bill_Production), nameof(Bill_Production.Clone)),
                     (typeof(BillStack), nameof(BillStack.AddBill)),
                     (typeof(Bill_Production), nameof(Bill_Production.Notify_IterationCompleted)),
                     (typeof(Bill), nameof(Bill.DoInterface)),
                 })
        {
            var info = Harmony.GetPatchInfo(AccessTools.Method(type, name));
            context.Check($"{type.Name}.{name} has the mod's postfix", info != null && info.Postfixes.Any(patch => patch.owner == ModId));
        }

        if (ModsConfig.IsActive("Andromeda.NiceBillTab"))
        {
            var drawer = AccessTools.TypeByName("NiceBillTab.TabBillsDrawer");
            var info = drawer == null ? null : Harmony.GetPatchInfo(AccessTools.Method(drawer, "DrawBillPreview"));
            context.Check("Nice Bill Tab's DrawBillPreview has the mod's postfix", info != null && info.Postfixes.Any(patch => patch.owner == ModId));
        }

        return Task.CompletedTask;
    }

    // A parka and a knife under one policy made from the parka's bill: the knife takes its shared settings, a shared
    // change on either goes to the other, and target counts stay per bill
    private static Task SharedAndPerBill(
        ScenarioContext context
    )
    {
        using var temp = new TempPolicies();
        var parka = Stage.AddBill(Tailor(context, -6), "Make_Apparel_Parka");
        var knife = Stage.AddBill(Smithy(context, 0), "Make_MeleeWeapon_Knife");
        parka.repeatMode = BillRepeatModeDefOf.TargetCount;
        parka.targetCount = 3;
        parka.qualityRange = new QualityRange(QualityCategory.Normal, QualityCategory.Legendary);
        parka.includeEquipped = true;
        parka.allowedSkillRange = new IntRange(6, 20);
        knife.targetCount = 10;

        var policy = Policies.MakeFromBill(parka);
        Policies.Assign(knife, policy);
        context.Check($"the knife takes the policy's mode, quality, equipped and skill: {knife.repeatMode.defName}, {knife.qualityRange}, {knife.includeEquipped}, {knife.allowedSkillRange}",
            knife.repeatMode == BillRepeatModeDefOf.TargetCount && knife.qualityRange == parka.qualityRange && knife.includeEquipped
            && knife.allowedSkillRange == new IntRange(6, 20));
        context.Check($"but keeps its own target count: {knife.targetCount}", knife.targetCount == 10);

        parka.hpRange = new FloatRange(0.5f, 1f);
        parka.targetCount = 4;
        Policies.Sync();
        context.Check($"a hit point change on the parka reaches the knife: {knife.hpRange}", knife.hpRange == new FloatRange(0.5f, 1f));
        context.Check($"and into the policy: {policy.settings.hpRange}", policy.settings.hpRange == new FloatRange(0.5f, 1f));
        context.Check($"the parka's new target count doesn't: {knife.targetCount}", knife.targetCount == 10 && parka.targetCount == 4);

        knife.SetStoreMode(BillStoreModeDefOf.DropOnFloor);
        knife.ingredientSearchRadius = 30f;
        Policies.Sync();
        context.Check($"changes on the knife reach the parka: {parka.GetStoreMode().defName}, radius {parka.ingredientSearchRadius}",
            parka.GetStoreMode() == BillStoreModeDefOf.DropOnFloor && parka.ingredientSearchRadius == 30f);

        Policies.Sync();
        context.Check("with nothing changed, a second sync changes nothing", knife.ingredientSearchRadius == 30f && parka.hpRange == knife.hpRange);

        Policies.Assign(knife, null);
        parka.ingredientSearchRadius = 50f;
        Policies.Sync();
        context.Check($"off the policy, the knife keeps its settings and stops following: radius {knife.ingredientSearchRadius}, store {knife.GetStoreMode().defName}",
            knife.ingredientSearchRadius == 30f && knife.GetStoreMode() == BillStoreModeDefOf.DropOnFloor && Policies.PolicyOf(knife) == null);
        return Task.CompletedTask;
    }

    // Switching target count to shared gives every bill the policy's count, and from then on it follows
    private static Task SwitchToShared(
        ScenarioContext context
    )
    {
        using var temp = new TempPolicies();
        var a = Stage.AddBill(Tailor(context, -6), "Make_Apparel_Parka");
        var b = Stage.AddBill(Tailor(context, 0), "Make_Apparel_Parka");
        a.repeatMode = b.repeatMode = BillRepeatModeDefOf.TargetCount;
        a.targetCount = 2;
        b.targetCount = 7;
        var policy = Policies.MakeFromBill(a);
        Policies.Assign(b, policy);
        context.Check($"target count starts per bill: {a.targetCount}, {b.targetCount}", !policy.Shares(PolicyField.TargetCount) && b.targetCount == 7);

        Policies.SetShared(policy, PolicyField.TargetCount, true);
        context.Check($"shared, both take the policy's 2: {a.targetCount}, {b.targetCount}", a.targetCount == 2 && b.targetCount == 2);
        b.targetCount = 5;
        Policies.Sync();
        context.Check($"and a change on one reaches the other: {a.targetCount}", a.targetCount == 5);

        Policies.SetShared(policy, PolicyField.Quality, false);
        b.qualityRange = new QualityRange(QualityCategory.Good, QualityCategory.Masterwork);
        Policies.Sync();
        context.Check($"quality switched to per bill doesn't follow: {a.qualityRange}", a.qualityRange == QualityRange.All);
        return Task.CompletedTask;
    }

    // A policy set to "Do until X" can't put a smelting bill, which can't count its products, on it. The smelting bill
    // keeps its own mode, and that doesn't bounce back into the policy on the next sync.
    private static Task NotApplicable(
        ScenarioContext context
    )
    {
        using var temp = new TempPolicies();
        var parka = Stage.AddBill(Tailor(context, -6), "Make_Apparel_Parka");
        parka.repeatMode = BillRepeatModeDefOf.TargetCount;
        var policy = Policies.MakeFromBill(parka);
        var smelt = Stage.AddBill((Building_WorkTable)context.Build(ThingDef.Named("ElectricSmelter"), 0, 0), "SmeltWeapon");
        context.Check("the smelting bill can't count its products", !smelt.recipe.WorkerCounter.CanCountProducts(smelt));
        Policies.Assign(smelt, policy);
        context.Check($"it keeps its own mode: {smelt.repeatMode.defName}", smelt.repeatMode == BillRepeatModeDefOf.RepeatCount);
        Policies.Sync();
        Policies.Sync();
        context.Check($"and the policy keeps Do until X: {policy.settings.repeatMode.defName}, parka {parka.repeatMode.defName}",
            policy.settings.repeatMode == BillRepeatModeDefOf.TargetCount && parka.repeatMode == BillRepeatModeDefOf.TargetCount);

        smelt.repeatMode = BillRepeatModeDefOf.Forever;
        Policies.Sync();
        context.Check($"but the player choosing Forever on it is a change, and reaches the parka: {parka.repeatMode.defName}",
            parka.repeatMode == BillRepeatModeDefOf.Forever);
        return Task.CompletedTask;
    }

    // With a shared repeat count, finishing one bill lowers only its own count
    private static Task FinishedIteration(
        ScenarioContext context
    )
    {
        using var temp = new TempPolicies();
        var a = Stage.AddBill(Tailor(context, -6), "Make_Apparel_Parka");
        var b = Stage.AddBill(Tailor(context, 0), "Make_Apparel_Parka");
        a.repeatCount = 5;
        var policy = Policies.MakeFromBill(a);
        Policies.SetShared(policy, PolicyField.RepeatCount, true);
        Policies.Assign(b, policy);
        context.Check($"both repeat 5: {a.repeatCount}, {b.repeatCount}", a.repeatCount == 5 && b.repeatCount == 5);
        a.Notify_IterationCompleted(null, new List<Thing>());
        Policies.Sync();
        context.Check($"after one is finished, it repeats 4 and the other still 5: {a.repeatCount}, {b.repeatCount}", a.repeatCount == 4 && b.repeatCount == 5);
        b.repeatCount = 8;
        Policies.Sync();
        context.Check($"the player setting 8 on one still reaches the other: {a.repeatCount}", a.repeatCount == 8);
        return Task.CompletedTask;
    }

    // A copied and pasted bill keeps its policy; a new bill gets the default policy, a pasted one doesn't
    private static Task CopiedAndNew(
        ScenarioContext context
    )
    {
        using var temp = new TempPolicies();
        var bench = Tailor(context, -6);
        var a = Stage.AddBill(bench, "Make_Apparel_Parka");
        var policy = Policies.MakeFromBill(a);
        // As the bill tab's copy and paste do: copy to the clipboard, paste a copy of that
        var clipboard = (Bill_Production)a.Clone();
        var pasted = (Bill_Production)clipboard.Clone();
        bench.BillStack.AddBill(pasted);
        context.Check("the pasted bill is under the copied bill's policy", Policies.PolicyOf(pasted) == policy);
        context.Check("the clipboard copy itself isn't", Policies.PolicyOf(clipboard) == null && !policy.bills.Contains(clipboard));

        var other = Policies.MakeNew();
        Policies.SetScope(other, NewBillScope.Any, true);
        var fresh = Stage.AddBill(bench, "Make_Apparel_Parka");
        context.Check("a new bill gets the policy for any new bill", Policies.PolicyOf(fresh) == other);
        var loose = Stage.AddBill(bench, "Make_Apparel_Parka");
        Policies.Assign(loose, null);
        var looseCopy = (Bill_Production)loose.Clone();
        bench.BillStack.AddBill(looseCopy);
        context.Check("a copy of a bill with no policy doesn't get the policy for new bills", Policies.PolicyOf(looseCopy) == null);
        return Task.CompletedTask;
    }

    // Better Workbench Management's "paste and link": the linked bill takes the copied bill's policy, or none, over the
    // one for new bills, and a policy given to one linked bill later goes to all of them until the link is broken
    private static Task LinkedBills(
        ScenarioContext context
    )
    {
        using var temp = new TempPolicies();
        var a = Stage.AddBill(Tailor(context, -6), "Make_Apparel_Parka");
        Policies.Assign(a, null);
        a.ingredientSearchRadius = 25f;
        var forNew = Policies.MakeNew();
        forNew.settings.ingredientSearchRadius = 70f;
        Policies.SetScope(forNew, NewBillScope.Any, true);

        var b = PasteWithBwm(a, Tailor(context, 0), true);
        Policies.Sync();
        context.Check($"linked to a bill with no policy, the new one has none: {Policies.PolicyOf(b)?.label}", Policies.PolicyOf(a) == null && Policies.PolicyOf(b) == null);
        context.Check($"and the policy for new bills keeps its own settings: radius {forNew.settings.ingredientSearchRadius}", forNew.settings.ingredientSearchRadius == 70f);

        var policy = Policies.MakeFromBill(a);
        context.Check("a policy given to one goes to the linked bill", Policies.PolicyOf(b) == policy);
        var c = PasteWithBwm(b, Tailor(context, 6), true);
        Policies.Sync();
        context.Check("a bill linked to one with a policy joins it", Policies.PolicyOf(c) == policy && policy.bills.Count == 3);
        context.Check($"with its settings: radius {c.ingredientSearchRadius}", c.ingredientSearchRadius == 25f);

        Policies.Assign(c, forNew);
        context.Check($"changing the policy of the last one changes it for all: radius {a.ingredientSearchRadius}, {b.ingredientSearchRadius}",
            Policies.PolicyOf(a) == forNew && Policies.PolicyOf(b) == forNew && a.ingredientSearchRadius == 70f && b.ingredientSearchRadius == 70f);

        var storage = Find.World.components.First(component => component.GetType().FullName == "ImprovedWorkbenches.ExtendedBillDataStorage");
        AccessTools.Method(storage.GetType(), "RemoveBillFromLinkSets").Invoke(storage, new object[] { c });
        Policies.Assign(c, null);
        Policies.Sync();
        context.Check("with its link broken, one can leave the policy alone",
            Policies.PolicyOf(c) == null && Policies.PolicyOf(a) == forNew && Policies.PolicyOf(b) == forNew);

        // As in a save from before linked bills shared a policy: linked, with a policy only on the second
        var d = Stage.AddBill(Tailor(context, 12), "Make_Apparel_Parka");
        Policies.Assign(d, null);
        Policies.Assign(c, policy);
        AccessTools.Method(storage.GetType(), "LinkBills").Invoke(storage, new object[] { d, c });
        AccessTools.Field(typeof(CraftingPolicies), "linksChecked").SetValue(Policies, false);
        Policies.Sync();
        context.Check("bills linked before take the policy one of them has", Policies.PolicyOf(c) == policy && Policies.PolicyOf(d) == policy);
        return Task.CompletedTask;
    }

    // Better Workbench Management's plain paste: the new bill keeps the copied bill's policy, or none, over the one for new
    // bills, which keeps its own settings
    private static Task PastedWithBwm(
        ScenarioContext context
    )
    {
        using var temp = new TempPolicies();
        var bench = Tailor(context, -6);
        var a = Stage.AddBill(bench, "Make_Apparel_Parka");
        Policies.Assign(a, null);
        a.ingredientSearchRadius = 25f;
        var forNew = Policies.MakeNew();
        forNew.settings.ingredientSearchRadius = 70f;
        Policies.SetScope(forNew, NewBillScope.Any, true);

        var loose = PasteWithBwm(a, bench, false);
        Policies.Sync();
        context.Check($"pasted from a bill with no policy, it has none: {Policies.PolicyOf(loose)?.label}", Policies.PolicyOf(loose) == null);
        context.Check($"and keeps the copied settings: radius {loose.ingredientSearchRadius}", loose.ingredientSearchRadius == 25f);
        context.Check($"while the policy for new bills keeps its own: radius {forNew.settings.ingredientSearchRadius}", forNew.settings.ingredientSearchRadius == 70f);

        var policy = Policies.MakeFromBill(a);
        var pasted = PasteWithBwm(a, bench, false);
        Policies.Sync();
        context.Check("pasted from a bill with a policy, it's under that policy", Policies.PolicyOf(pasted) == policy);
        Policies.Assign(pasted, null);
        context.Check("they aren't linked: one can leave the policy alone", Policies.PolicyOf(a) == policy && Policies.PolicyOf(pasted) == null);
        return Task.CompletedTask;
    }

    private static Bill_Production PasteWithBwm(
        Bill_Production bill,
        Building_WorkTable bench,
        bool link
    )
    {
        var type = AccessTools.TypeByName("ImprovedWorkbenches.BillCopyPaste");
        var clipboard = System.Activator.CreateInstance(type);
        AccessTools.Method(type, "DoCopy", new[] { typeof(Bill_Production) }).Invoke(clipboard, new object[] { bill });
        AccessTools.Method(type, "DoPasteInto", new[] { typeof(Building_WorkTable), typeof(bool) }).Invoke(clipboard, new object[] { bench, link });
        return (Bill_Production)bench.BillStack.Bills.Last();
    }

    // A deleted bill leaves its policy; a deleted policy leaves its bills as they are
    private static Task Deleted(
        ScenarioContext context
    )
    {
        using var temp = new TempPolicies();
        var bench = Tailor(context, -6);
        var a = Stage.AddBill(bench, "Make_Apparel_Parka");
        var b = Stage.AddBill(bench, "Make_Apparel_Parka");
        a.ingredientSearchRadius = 25f;
        var policy = Policies.MakeFromBill(a);
        Policies.Assign(b, policy);
        bench.BillStack.Delete(a);
        Policies.Sync();
        context.Check($"the deleted bill is off the policy: {policy.bills.Count} left", !policy.bills.Contains(a) && policy.bills.Contains(b));

        Policies.Delete(policy);
        context.Check($"after the policy is deleted, the other bill is on none and keeps radius {b.ingredientSearchRadius}",
            Policies.PolicyOf(b) == null && b.ingredientSearchRadius == 25f && !Policies.All.Contains(policy));
        return Task.CompletedTask;
    }

    private static Task SavePolicy(
        ScenarioContext context
    )
    {
        var policy = new CraftingPolicy(990, "saved test");
        policy.settings.repeatMode = BillRepeatModeDefOf.TargetCount;
        policy.settings.qualityRange = new QualityRange(QualityCategory.Good, QualityCategory.Legendary);
        policy.settings.allowedSkillRange = new IntRange(4, 18);
        policy.settings.worker = WorkerKind.Slaves;
        policy.perBill.Remove(PolicyField.TargetCount);
        policy.perBill.Add(PolicyField.StoreMode);

        var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ordo_billpolicies_test.xml");
        try
        {
            Scribe.saver.InitSaving(path, "test");
            Scribe_Deep.Look(ref policy, "policy");
            Scribe.saver.FinalizeSaving();

            CraftingPolicy loaded = null;
            Scribe.loader.InitLoading(path);
            Scribe_Deep.Look(ref loaded, "policy");
            Scribe.loader.FinalizeLoading();
            context.Check($"saved and loaded: {loaded?.label}, {loaded?.settings.repeatMode?.defName}, {loaded?.settings.qualityRange}, {loaded?.settings.allowedSkillRange}, {loaded?.settings.worker}",
                loaded != null && loaded.label == "saved test" && loaded.settings.repeatMode == BillRepeatModeDefOf.TargetCount
                && loaded.settings.qualityRange == policy.settings.qualityRange && loaded.settings.allowedSkillRange == new IntRange(4, 18)
                && loaded.settings.worker == WorkerKind.Slaves);
            context.Check($"with its per-bill settings: {string.Join(", ", loaded?.perBill ?? new HashSet<PolicyField>())}",
                loaded != null && loaded.perBill.SetEquals(policy.perBill));

            var copy = new CraftingPolicy(991, "copy");
            copy.CopyFrom(loaded);
            copy.settings.allowedSkillRange = new IntRange(0, 3);
            context.Check("a copy has its own settings", loaded!.settings.allowedSkillRange == new IntRange(4, 18) && copy.perBill.SetEquals(loaded.perBill));
        }
        finally
        {
            System.IO.File.Delete(path);
        }

        return Task.CompletedTask;
    }

    // Opens a bill's window and the manage window and waits for them to draw, then checks that nothing logged an error
    private static async Task WindowsDraw(
        ScenarioContext context
    )
    {
        using var temp = new TempPolicies();
        var bench = Tailor(context, -6);
        var a = Stage.AddBill(bench, "Make_Apparel_Parka");
        var policy = Policies.MakeFromBill(a);
        Policies.Assign(Stage.AddBill(bench, "Make_Apparel_Parka"), policy);
        var errorsBefore = ScenarioRunner.LoggedErrorCount();

        var billWindow = new Dialog_BillConfig(a, bench.Position);
        Find.WindowStack.Add(billWindow);
        await context.Frames(5);
        context.Check("the bill window drew without errors", ScenarioRunner.LoggedErrorCount() == errorsBefore);
        billWindow.Close(false);

        var manage = new Dialog_ManageCraftingPolicies(policy);
        Find.WindowStack.Add(manage);
        foreach (var page in new[] { Dialog_ManageCraftingPolicies.Page.Settings, Dialog_ManageCraftingPolicies.Page.Bills, Dialog_ManageCraftingPolicies.Page.NewBills })
        {
            manage.page = page;
            await context.Frames(5);
            context.Check($"the manage window's {page} page drew without errors", ScenarioRunner.LoggedErrorCount() == errorsBefore);
        }

        manage.Close(false);

        var picker = new Dialog_AddBills(policy);
        Find.WindowStack.Add(picker);
        await context.Frames(5);
        context.Check("the add bills window drew without errors", ScenarioRunner.LoggedErrorCount() == errorsBefore);
        picker.Close(false);
    }
}
