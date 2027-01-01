using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Defaults.WorkbenchBills;
using NiceBillTab;
using Ordo.BillThings;
using RimWorld;
using Verse;

namespace Ordo.BridgeTools.Scenarios;

// Bill Things' default bills, which 1trickPwnyta's Defaults keeps. Each scenario puts the smithy's list back, and none but
// defaults_saved writes Defaults' settings file.
public static class ColonyRulesBillsDefaultsScenarios
{
    private const string DefaultsId = "defaults.1trickPwnyta";

    public static readonly List<Scenario> All = new()
    {
        new("defaults_compare", "defaults crafting", Comparing, requiresMod: DefaultsId + ",Andromeda.NiceBillTab"),
        new("defaults_update", "defaults crafting", Updating, requiresMod: DefaultsId + ",Andromeda.NiceBillTab"),
        new("defaults_replace", "defaults crafting", Replacing, requiresMod: DefaultsId + ",Andromeda.NiceBillTab"),
        new("defaults_new_bench", "defaults crafting", NewBench, requiresMod: DefaultsId + ",Andromeda.NiceBillTab"),
        new("defaults_menu", "defaults crafting", Menu, requiresMod: DefaultsId + ",Andromeda.NiceBillTab"),
        new("defaults_bills_saved", "defaults save crafting", Saved, requiresMod: DefaultsId + ",Andromeda.NiceBillTab"),
        new("defaults_bills_draws", "defaults ui crafting", Draws, requiresMod: DefaultsId + ",Andromeda.NiceBillTab", needsWindow: true),
    };

    private static Building_WorkTable Smithy(
        ScenarioContext context,
        int x = 0
    ) => (Building_WorkTable)context.Build(ThingDef.Named("FueledSmithy"), x, 0);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WorkbenchBillStore Store() => WorkbenchBillStore.Get(DefaultBills.GroupOf(ThingDef.Named("FueledSmithy")));

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static List<BillTemplate> Bills() => Store().bills;

    private static string Show(
        List<DefaultRow> rows
    ) => string.Join(", ", rows.Select(row => DefaultBills.Label(row) + " " + row.State));

    private static void Expect(
        ScenarioContext context,
        string when,
        Building_WorkTable bench,
        string expected
    )
    {
        var shown = Show(DefaultBills.Compare(bench));
        context.Check($"{when}: {expected}, is {shown}", shown == expected);
    }

    private static Bill_Production Named(
        Building_WorkTable bench,
        string recipe,
        string name
    )
    {
        var bill = Stage.AddBill(bench, recipe);
        bill.RenamableLabel = name;
        return bill;
    }

    private static Task Comparing(
        ScenarioContext context
    ) => WithList(async () =>
    {
        var bench = Smithy(context);
        var knife = Named(bench, "Make_MeleeWeapon_Knife", "Knife");
        Expect(context, "with no defaults", bench, "Knife NoDefault");
        DefaultBills.Update(DefaultBills.Compare(bench)[0], bench);
        Expect(context, "made a default", bench, "Knife Same");

        knife.repeatCount = 0;
        Expect(context, "a count worked down isn't a change", bench, "Knife Same");
        knife.repeatCount = 5;
        Expect(context, "a count raised is", bench, "Knife Differs");
        knife.repeatCount = 1;
        knife.targetCount = 77;
        Expect(context, "a target the repeat mode doesn't use isn't", bench, "Knife Same");
        knife.repeatMode = BillRepeatModeDefOf.TargetCount;
        var differences = DefaultBills.Compare(bench)[0].Differences;
        context.Check($"the mode and the target differ: {string.Join("; ", differences)}", differences.Count == 2 && differences[1].Contains("77"));
        knife.repeatMode = BillRepeatModeDefOf.RepeatCount;

        knife.ingredientFilter.SetAllow(ThingDefOf.Plasteel, !knife.ingredientFilter.Allows(ThingDefOf.Plasteel));
        differences = DefaultBills.Compare(bench)[0].Differences;
        context.Check($"an ingredient differs, by name: {string.Join("; ", differences)}", differences.Count == 1 && differences[0].Contains(ThingDefOf.Plasteel.label));
        knife.ingredientFilter.SetAllow(ThingDefOf.Plasteel, !knife.ingredientFilter.Allows(ThingDefOf.Plasteel));

        // Another of the same recipe, above it: each default keeps to its own bill
        var other = Named(bench, "Make_MeleeWeapon_Knife", "Other knife");
        BillGroups.Move(bench.BillStack, [other], knife, false);
        knife.repeatCount = 5;
        var row = DefaultBills.Compare(bench)[0];
        context.Check($"paired by name, not by place: {row.Bill?.RenamableLabel}", row.Bill == knife);
        bench.BillStack.Delete(knife);
        bench.BillStack.Delete(other);
        Expect(context, "without a bill", bench, "Knife NoBill");
        await Task.CompletedTask;
    });

    private static Task Updating(
        ScenarioContext context
    ) => WithList(async () =>
    {
        var bench = Smithy(context);
        var knife = Named(bench, "Make_MeleeWeapon_Knife", "Knife");
        Named(bench, "Make_MeleeWeapon_LongSword", "Sword");
        DefaultBills.UpdateAll(bench);
        Expect(context, "both made defaults at once", bench, "Knife Same, Sword Same");
        Bills()[0].use = false;
        Bills()[0].locked = true;
        knife.repeatMode = BillRepeatModeDefOf.TargetCount;
        knife.targetCount = 12;
        knife.qualityRange = new QualityRange(QualityCategory.Good, QualityCategory.Legendary);
        DefaultBills.Update(DefaultBills.Compare(bench)[0], bench);
        Expect(context, "updated, in its place", bench, "Knife Same, Sword Same");
        context.Check("the default has the bill's settings", Bills()[0].targetCount == 12 && Bills()[0].qualityRange.min == QualityCategory.Good);
        context.Check("and is still off and locked", !Bills()[0].use && Bills()[0].locked);

        // Another bench's bills leave the default it has no bill for
        var second = Smithy(context, 6);
        second.BillStack.Clear();
        Named(second, "Make_MeleeWeapon_LongSword", "Sword").repeatCount = 4;
        Named(second, "Make_MeleeWeapon_Mace", "Mace");
        context.Check("two of the three change", DefaultBills.UpdateAll(second) == 2);
        Expect(context, "updated from another bench", second, "Knife NoBill, Sword Same, Mace Same");
        await Task.CompletedTask;
    });

    private static Task Replacing(
        ScenarioContext context
    ) => WithList(async () =>
    {
        var bench = Smithy(context);
        var knife = Named(bench, "Make_MeleeWeapon_Knife", "Knife");
        Named(bench, "Make_MeleeWeapon_LongSword", "Sword");
        DefaultBills.UpdateAll(bench);
        Bills()[1].use = false;
        bench.BillStack.Delete(knife);
        BillGroups.Move(bench.BillStack, [Named(bench, "Make_MeleeWeapon_Mace", "Mace")], bench.BillStack[0], false);
        DefaultBills.Replace(bench);
        Expect(context, "the defaults are the bench's bills, in its order", bench, "Mace Same, Sword Same");
        context.Check("one that stays keeps being off", Bills()[0].use && !Bills()[1].use);
        DefaultBills.Remove(DefaultBills.Compare(bench)[0]);
        Expect(context, "one removed", bench, "Sword Same, Mace NoDefault");
        await Task.CompletedTask;
    });

    // Through Defaults itself: what was saved is what the next bench gets
    private static Task NewBench(
        ScenarioContext context
    ) => WithList(async () =>
    {
        var bench = Smithy(context);
        var knife = Named(bench, "Make_MeleeWeapon_Knife", "Knife");
        knife.repeatMode = BillRepeatModeDefOf.TargetCount;
        knife.targetCount = 9;
        DefaultBills.UpdateAll(bench);
        var next = (Building_WorkTable)ThingMaker.MakeThing(ThingDef.Named("FueledSmithy"));
        next.SetFactionDirect(Faction.OfPlayer);
        context.Check($"a new smithy gets it: {next.BillStack.Count}", next.BillStack.Count == 1 && next.BillStack[0] is Bill_Production { targetCount: 9 });
        bench.BillStack.Clear();
        DefaultBills.AddBill(DefaultBills.Compare(bench)[0], bench);
        Expect(context, "added to the bench from the list", bench, "Knife Same");
        await Task.CompletedTask;
    });

    private static Task Menu(
        ScenarioContext context
    ) => WithList(async () =>
    {
        var bench = Smithy(context);
        var knife = Named(bench, "Make_MeleeWeapon_Knife", "Knife");
        var sword = Named(bench, "Make_MeleeWeapon_LongSword", "Sword");
        string Options(
            params Bill[] clicked
        ) => string.Join(" / ", DefaultBillsUi.BillOptions(clicked.ToList(), bench).Select(option => option.Label));

        context.Check($"a bill that's no default can become one: {Options(knife)}", Options(knife) == "Ordo_BillThings_AddDefault".Translate());
        DefaultBills.Update(DefaultBills.Compare(bench).First(row => row.Bill == knife), bench);
        context.Check($"one that's the same has no option: {Options(knife)}", Options(knife) == "");
        knife.repeatCount = 8;
        context.Check($"one that differs updates: {Options(knife)}", Options(knife) == "Ordo_BillThings_UpdateDefault".Translate());
        context.Check($"both selected: {Options(knife, sword)}", DefaultBillsUi.BillOptions([knife, sword], bench).Count() == 2);
        await Task.CompletedTask;
    });

    private static Task Saved(
        ScenarioContext context
    ) => WithList(async () =>
    {
        var bench = Smithy(context);
        Named(bench, "Make_MeleeWeapon_Knife", "Knife written to the file");
        DefaultBills.UpdateAll(bench);
        DefaultBills.Save();
        var file = Directory.GetFiles(GenFilePaths.ConfigFolderPath, "Mod_*DefaultsMod.xml").FirstOrDefault();
        context.Check($"it's in Defaults' settings file: {file}", file != null && File.ReadAllText(file).Contains("Knife written to the file"));
        await Task.CompletedTask;
    }, save: true);

    private static Task Draws(
        ScenarioContext context
    ) => WithList(async () =>
    {
        var bench = Smithy(context);
        var errors = ScenarioRunner.LoggedErrorCount();
        Stage.Select(bench);
        Find.MainTabsRoot.SetCurrentTab(MainButtonDefOf.Inspect, false);
        InspectPaneUtility.OpenTab(typeof(ITab_Bills));
        var window = new Dialog_DefaultBills(bench);
        try
        {
            await context.Frames(5);
            context.Check("the tab of a bench without bills drew", ScenarioRunner.LoggedErrorCount() == errors);
            Find.WindowStack.Add(window);
            var knife = Named(bench, "Make_MeleeWeapon_Knife", "Knife");
            Named(bench, "Make_MeleeWeapon_LongSword", "Sword");
            DefaultBills.Update(DefaultBills.Compare(bench)[0], bench);
            knife.repeatCount = 5;
            Named(bench, "Make_MeleeWeapon_Mace", "Mace");
            TabBillsDrawer.shouldRefreshFilter = true;
            DefaultBills.Forget();
            await context.Frames(5);
            context.Check("the tab and the window drew with bills", ScenarioRunner.LoggedErrorCount() == errors);
        }
        finally
        {
            window.Close(false);
            Find.Selector.ClearSelection();
        }
    });

    // Runs with an empty list for the smithies, and puts the list back
    private static async Task WithList(
        System.Func<Task> run,
        bool save = false
    )
    {
        var store = Store();
        var before = store.bills.ToList();
        store.bills.Clear();
        DefaultBills.Forget();
        try
        {
            await run();
        }
        finally
        {
            store.bills.Clear();
            store.bills.AddRange(before);
            DefaultBills.Forget();
            if (save)
                DefaultBills.Save();
        }
    }
}
