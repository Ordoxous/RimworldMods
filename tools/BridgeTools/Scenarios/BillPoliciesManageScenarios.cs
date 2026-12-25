using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Ordo.BillPolicies;
using RimWorld;
using Verse;

namespace Ordo.BridgeTools.Scenarios;

// New-bill scopes, the bulk picker, mismatches, editing values in the manage window, the library and Everybody Gets One
public static partial class BillPoliciesScenarios
{
    private static readonly List<(PolicyField field, string reason)> found = new();

    // A bench scope beats a kind scope, which beats "any"; a scope given to one policy is taken from another
    private static Task NewBillScopes(
        ScenarioContext context
    )
    {
        using var temp = new TempPolicies();
        var any = Policies.MakeNew("any test");
        var apparel = Policies.MakeNew("apparel test");
        var tailoring = Policies.MakeNew("tailoring test");
        Policies.SetScope(any, NewBillScope.Any, true);
        Policies.SetScope(apparel, NewBillScope.ForKind(ProductKind.Apparel), true);
        Policies.SetScope(tailoring, NewBillScope.ForBench(ThingDef.Named("HandTailoringBench")), true);

        var tailor = Tailor(context, -6);
        var smithy = Smithy(context, 0);
        var parka = AddBill(tailor, "Make_Apparel_Parka");
        context.Check($"a parka on the tailoring bench gets the bench's policy: {Policies.PolicyOf(parka)?.label}", Policies.PolicyOf(parka) == tailoring);
        var knife = AddBill(smithy, "Make_MeleeWeapon_Knife");
        context.Check($"a knife, with no weapons policy, gets the one for any bill: {Policies.PolicyOf(knife)?.label}", Policies.PolicyOf(knife) == any);

        Policies.SetScope(tailoring, NewBillScope.ForBench(ThingDef.Named("HandTailoringBench")), false);
        var duster = AddBill(tailor, "Make_Apparel_Duster");
        context.Check($"with the bench scope off, a duster gets the apparel policy: {Policies.PolicyOf(duster)?.label}", Policies.PolicyOf(duster) == apparel);

        Policies.SetScope(tailoring, NewBillScope.ForKind(ProductKind.Apparel), true);
        context.Check("giving apparel to another policy takes it from the first",
            Policies.ScopeOwner(NewBillScope.ForKind(ProductKind.Apparel)) == tailoring && !apparel.newBills.Contains(NewBillScope.ForKind(ProductKind.Apparel)));

        var meal = DefDatabase<RecipeDef>.GetNamed("CookMealSimple");
        var smelt = DefDatabase<RecipeDef>.GetNamed("SmeltWeapon");
        var knifeRecipe = DefDatabase<RecipeDef>.GetNamed("Make_MeleeWeapon_Knife");
        context.Check($"kinds: meal {NewBillScope.KindOf(meal)}, smelting {NewBillScope.KindOf(smelt)}, knife {NewBillScope.KindOf(knifeRecipe)}",
            NewBillScope.KindOf(meal) == ProductKind.Meals && NewBillScope.KindOf(smelt) == ProductKind.Other && NewBillScope.KindOf(knifeRecipe) == ProductKind.Weapons);
        return Task.CompletedTask;
    }

    // The bulk picker's list has each bench with its bills
    private static Task AddBillsList(
        ScenarioContext context
    )
    {
        using var temp = new TempPolicies();
        var tailor = Tailor(context, -6);
        var a = AddBill(tailor, "Make_Apparel_Parka");
        var b = AddBill(tailor, "Make_Apparel_Duster");
        var benches = Dialog_AddBills.Benches();
        var entry = benches.FirstOrDefault(group => group.bench == tailor);
        context.Check($"the tailoring bench is listed with its 2 bills: {entry.bills?.Count}", entry.bills != null && entry.bills.Contains(a) && entry.bills.Contains(b));
        tailor.BillStack.Delete(b);
        entry = Dialog_AddBills.Benches().FirstOrDefault(group => group.bench == tailor);
        context.Check("a deleted bill isn't", entry.bills != null && !entry.bills.Contains(b));
        return Task.CompletedTask;
    }

    // A smelting bill can't take "Do until X" and says why; a bill changed but not yet synced shows what differs,
    // and re-applying puts it back
    private static Task MismatchAndReapply(
        ScenarioContext context
    )
    {
        using var temp = new TempPolicies();
        var parka = AddBill(Tailor(context, -6), "Make_Apparel_Parka");
        parka.repeatMode = BillRepeatModeDefOf.TargetCount;
        var policy = Policies.MakeFromBill(parka);
        var smelt = AddBill((Building_WorkTable)context.Build(ThingDef.Named("ElectricSmelter"), 0, 0), "SmeltWeapon");
        Policies.Assign(smelt, policy);

        Policies.Mismatches(smelt, found);
        context.Check($"the smelting bill is flagged for its repeat mode: {string.Join("; ", found.Select(entry => entry.field + ": " + entry.reason))}",
            found.Count == 1 && found[0].field == PolicyField.RepeatMode && !found[0].reason.NullOrEmpty());
        Policies.Mismatches(parka, found);
        context.Check("the parka isn't", found.Count == 0);

        parka.hpRange = new FloatRange(0.3f, 1f);
        Policies.Mismatches(parka, found);
        context.Check($"changed and not synced, its hit points differ: {string.Join("; ", found.Select(entry => entry.field.ToString()))}",
            found.Any(entry => entry.field == PolicyField.HitPoints));
        Policies.Reapply(parka);
        Policies.Mismatches(parka, found);
        context.Check($"re-applied, it has the policy's again: {parka.hpRange}", parka.hpRange == FloatRange.ZeroToOne && found.Count == 0);
        return Task.CompletedTask;
    }

    // A value edited in the manage window goes to every bill; a per-bill one doesn't, and nothing bounces back
    private static Task EditInManageWindow(
        ScenarioContext context
    )
    {
        using var temp = new TempPolicies();
        var tailor = Tailor(context, -6);
        var a = AddBill(tailor, "Make_Apparel_Parka");
        var b = AddBill(tailor, "Make_Apparel_Duster");
        a.targetCount = 4;
        b.targetCount = 9;
        var policy = Policies.MakeFromBill(a);
        Policies.Assign(b, policy);

        var range = new QualityRange(QualityCategory.Excellent, QualityCategory.Legendary);
        policy.settings.qualityRange = range;
        Policies.SetValue(policy, PolicyField.Quality);
        context.Check($"quality set in the window reaches both bills: {a.qualityRange}, {b.qualityRange}", a.qualityRange == range && b.qualityRange == range);

        policy.settings.targetCount = 77;
        Policies.SetValue(policy, PolicyField.TargetCount);
        context.Check($"the per-bill target count doesn't: {a.targetCount}, {b.targetCount}", a.targetCount == 4 && b.targetCount == 9);

        Policies.Sync();
        context.Check($"after a sync the policy keeps its quality: {policy.settings.qualityRange}", policy.settings.qualityRange == range);
        return Task.CompletedTask;
    }

    // Saving to the library drops the stockpile and colonist; a policy made from it takes free scopes only; one marked
    // for new games is added when a game starts
    private static Task Library(
        ScenarioContext context
    )
    {
        using var temp = new TempPolicies();
        using var backup = new LibraryBackup();
        var zone = new Zone_Stockpile(StorageSettingsPreset.DefaultStockpile, context.Map.zoneManager);
        context.Map.zoneManager.RegisterZone(zone);
        try
        {
            foreach (var cell in CellRect.CenteredOn(context.Cell(-10, -10), 1))
                zone.AddCell(cell);
            var colonist = context.Colonist(-4, 4);
            var policy = Policies.MakeNew("library test");
            policy.settings.qualityRange = new QualityRange(QualityCategory.Good, QualityCategory.Legendary);
            policy.settings.storeMode = BillStoreModeDefOf.SpecificStockpile;
            policy.settings.storeGroup = zone.GetSlotGroup();
            policy.settings.worker = WorkerKind.Pawn;
            policy.settings.pawn = colonist;
            Policies.SetScope(policy, NewBillScope.ForKind(ProductKind.Weapons), true);

            BillPoliciesMod.Settings.Save(policy);
            var entry = BillPoliciesMod.Settings.library.FirstOrDefault(saved => saved.label == "library test");
            context.Check($"saved: store {entry?.settings.storeMode?.defName}, worker {entry?.settings.worker}, quality {entry?.settings.qualityRange}, new bills {string.Join(",", entry?.newBills ?? new List<string>())}",
                entry != null && entry.settings.storeMode == BillStoreModeDefOf.BestStockpile && entry.settings.storeGroup == null
                && entry.settings.worker == WorkerKind.Anyone && entry.settings.pawn == null
                && entry.settings.qualityRange == policy.settings.qualityRange && entry.newBills.Contains(NewBillScope.ForKind(ProductKind.Weapons)));
            context.Check("the policy itself keeps its stockpile and colonist", policy.settings.storeGroup != null && policy.settings.pawn == colonist);

            BillPoliciesMod.Settings.Save(policy);
            context.Check("saving again replaces the entry", BillPoliciesMod.Settings.library.Count(saved => saved.label == "library test") == 1);
            entry = BillPoliciesMod.Settings.library.First(saved => saved.label == "library test");

            var copy = Policies.AddFromLibrary(entry);
            context.Check($"a policy from the library is named apart, '{copy.label}', with its quality, but not the weapons scope the first still has",
                copy.label != policy.label && copy.settings.qualityRange == policy.settings.qualityRange && copy.newBills.Count == 0);

            entry!.addToNewGames = true;
            var before = Policies.All.Count;
            Policies.StartedNewGame();
            context.Check($"a new game adds the entries marked for it: {before} -> {Policies.All.Count}", Policies.All.Count == before + 1);
        }
        finally
        {
            zone.Delete(false);
        }

        return Task.CompletedTask;
    }

    // Everybody Gets One: a counter set on one bill reaches the policy and its other bills; per bill, it doesn't
    private static Task SharedCounter(
        ScenarioContext context
    )
    {
        using var temp = new TempPolicies();
        var tailor = Tailor(context, -6);
        var a = AddBill(tailor, "Make_Apparel_Parka");
        var b = AddBill(tailor, "Make_Apparel_Duster");
        var policy = Policies.MakeFromBill(a);
        Policies.Assign(b, policy);
        context.Check("the person counter is shared by default, and starts as EGO's default",
            policy.Shares(PolicyField.PersonCounter) && policy.settings.personCounter == null && Ego.Export(b) == null);

        Ego.EnsureCounter(a);
        Policies.CheckCounters();
        context.Check("a counter given to one bill goes into the policy and onto the other", policy.settings.personCounter != null && Ego.Export(b) != null);
        context.Check($"the policy describes it: {policy.settings.Describe(PolicyField.PersonCounter)}", !policy.settings.Describe(PolicyField.PersonCounter).NullOrEmpty());

        Policies.SetShared(policy, PolicyField.PersonCounter, false);
        Ego.Apply(b, null);
        Policies.CheckCounters();
        context.Check("per bill, taking it off one leaves the other", Ego.Export(a) != null && Ego.Export(b) == null);

        Policies.SetShared(policy, PolicyField.PersonCounter, true);
        context.Check("shared again, the other bill gets the policy's counter back", Ego.Export(b) != null);
        var opened = Policies.EditCounter(policy);
        var editor = Find.WindowStack.Windows.FirstOrDefault(window => window.GetType() == Ego.EditorType);
        context.Check("the manage window opens EGO's editor on the policy's counter", opened && editor != null);
        Policies.Sync();
        editor?.Close(false);
        Policies.Sync();
        context.Check("closed, the policy keeps a counter and its bills have it", policy.settings.personCounter != null && Ego.Export(a) != null && Ego.Export(b) != null);
        return Task.CompletedTask;
    }

    // EGO's "X per person" mode is shared like any repeat mode, and a bill that can't count is flagged for it
    private static Task PerPersonMode(
        ScenarioContext context
    )
    {
        using var temp = new TempPolicies();
        var perPerson = DefDatabase<BillRepeatModeDef>.GetNamed("TD_XPerPerson");
        var tailor = Tailor(context, -6);
        var a = AddBill(tailor, "Make_Apparel_Parka");
        a.repeatMode = perPerson;
        a.targetCount = 1;
        var policy = Policies.MakeFromBill(a);
        var b = AddBill(tailor, "Make_Apparel_Duster");
        Policies.Assign(b, policy);
        context.Check($"the duster takes X per person: {b.repeatMode.defName}", b.repeatMode == perPerson);
        var smelt = AddBill((Building_WorkTable)context.Build(ThingDef.Named("ElectricSmelter"), 0, 0), "SmeltWeapon");
        Policies.Assign(smelt, policy);
        Policies.Mismatches(smelt, found);
        context.Check($"a smelting bill keeps its mode and is flagged: {smelt.repeatMode.defName}, {found.Count}",
            smelt.repeatMode != perPerson && found.Any(entry => entry.field == PolicyField.RepeatMode));
        return Task.CompletedTask;
    }
}
