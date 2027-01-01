using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using NiceBillTab;
using Ordo.BillPolicies;
using Ordo.BillThings;
using RimWorld;
using Verse;

namespace Ordo.BridgeTools.Scenarios;

public static class ColonyRulesBillsTabScenarios
{
    // Suites: "setup" for patches, "state" for why a bill isn't worked on, "recipes" for the recipe list, "ui" for
    // drawing the tab
    public static readonly List<Scenario> All = new()
    {
        new("setup_tab_patches", "setup crafting", PatchesApplied, requiresMod: "Andromeda.NiceBillTab"),
        new("state_suspended_satisfied_paused", "state crafting", SuspendedSatisfiedPaused, requiresMod: "Andromeda.NiceBillTab"),
        new("state_workers", "state crafting", WorkerReasons, requiresMod: "Andromeda.NiceBillTab"),
        new("state_ingredients", "state crafting", IngredientReasons, requiresMod: "Andromeda.NiceBillTab"),
        new("state_ingredients_other_level", "state crafting", IngredientsOnOtherLevel, requiresMod: "telardo.MultiFloors,Andromeda.NiceBillTab"),
        new("state_bench", "state crafting", BenchReasons, requiresMod: "Andromeda.NiceBillTab"),
        new("state_working", "state crafting", Working, requiresMod: "Andromeda.NiceBillTab"),
        new("state_progress_text", "state crafting", ProgressText, requiresMod: "Andromeda.NiceBillTab"),
        new("recipes_batches", "recipes crafting", Batches, requiresMod: "Andromeda.NiceBillTab"),
        new("recipes_makeable", "recipes crafting", Makeable, requiresMod: "Andromeda.NiceBillTab"),
        new("recipes_stock", "recipes crafting", StockCounts, requiresMod: "Andromeda.NiceBillTab"),
        new("recipes_badges", "recipes crafting", Badges, requiresMod: "Andromeda.NiceBillTab"),
        new("state_unfinished", "state crafting", Unfinished, requiresMod: "Andromeda.NiceBillTab"),
        new("state_unfinished_by_job", "state crafting", UnfinishedByJob, requiresMod: "Andromeda.NiceBillTab"),
        new("state_unfinished_shared", "state crafting", UnfinishedShared, requiresMod: "doug.nojobauthors,Andromeda.NiceBillTab"),
        new("ui_tab_draws", "ui crafting", TabDraws, requiresMod: "Andromeda.NiceBillTab", needsWindow: true),
    };

    private static Building_WorkTable Smithy(
        ScenarioContext context
    ) => (Building_WorkTable)context.Build(ThingDef.Named("FueledSmithy"), 0, 0);

    private static Building_WorkTable Stove(
        ScenarioContext context
    ) => (Building_WorkTable)context.Build(ThingDef.Named("ElectricStove"), 0, 0);

    private static void CheckState(
        ScenarioContext context,
        string when,
        Bill bill,
        BillStateKind kind,
        string text
    )
    {
        Stock.Forget();
        var state = BillState.Read(bill, (Building_WorkTable)bill.billStack.billGiver);
        context.Check($"{when}: {kind} \"{text}\", but was {state.Kind} \"{state.Text}\"", state.Kind == kind && state.Text.Contains(text));
    }

    private static Task PatchesApplied(
        ScenarioContext context
    )
    {
        context.Check($"every patch went in: {TabPatches.Applied} of {TabPatches.Wanted}", TabPatches.Applied == TabPatches.Wanted);
        context.Check("Nice Bill Tab has what the cards need", Drawer.Ready);
        return Task.CompletedTask;
    }

    private static Task SuspendedSatisfiedPaused(
        ScenarioContext context
    )
    {
        var bill = Stage.AddBill(Smithy(context), "Make_MeleeWeapon_Knife");
        bill.suspended = true;
        CheckState(context, "suspended", bill, BillStateKind.Suspended, "Suspended");
        bill.suspended = false;
        bill.repeatCount = 0;
        CheckState(context, "no repeats left", bill, BillStateKind.Satisfied, "Done");
        bill.repeatMode = BillRepeatModeDefOf.TargetCount;
        bill.targetCount = 0;
        CheckState(context, "at its target", bill, BillStateKind.Satisfied, "Satisfied");
        bill.pauseWhenSatisfied = true;
        bill.unpauseWhenYouHave = -1;
        CheckState(context, "paused", bill, BillStateKind.Satisfied, "Paused until you have -1");
        return Task.CompletedTask;
    }

    private static Task WorkerReasons(
        ScenarioContext context
    )
    {
        var bench = Smithy(context);
        context.Place(ThingDefOf.Steel, 3, 0, stackCount: 75);
        context.Place(ThingDefOf.Steel, 5, 0, stackCount: 75);
        context.Place(ThingDefOf.WoodLog, 4, 0, stackCount: 75);
        var sword = Stage.AddBill(bench, "Make_MeleeWeapon_LongSword");
        // Not researched in the test save, and 1trickPwnyta's Defaults holds such bills back
        var recipe = sword.recipe;
        context.Keep(() => recipe.researchPrerequisite);
        context.Keep(() => recipe.researchPrerequisites);
        recipe.researchPrerequisite = null;
        recipe.researchPrerequisites = null;
        CheckState(context, "no colonists", sword, BillStateKind.Blocked, "No one is assigned to");

        var smith = context.Worker(-3, 0, WorkTypeDefOf.Smithing);
        var crafting = smith.skills.GetSkill(SkillDefOf.Crafting);
        crafting.Level = 0;
        var needed = sword.recipe.skillRequirements.First();
        CheckState(context, "unskilled smith", sword, BillStateKind.Blocked, $"Needs {needed.skill.LabelCap} {needed.minLevel}");
        crafting.Level = 10;
        CheckState(context, "skilled smith", sword, BillStateKind.Ready, "Ready");
        sword.allowedSkillRange = new IntRange(15, 20);
        CheckState(context, "skill range", sword, BillStateKind.Blocked, "15 to 20");
        sword.allowedSkillRange = new IntRange(0, 20);
        var other = context.Worker(-5, 0, WorkTypeDefOf.Hauling);
        sword.SetPawnRestriction(other);
        CheckState(context, "restricted to a hauler", sword, BillStateKind.Blocked, "isn't assigned to");
        return Task.CompletedTask;
    }

    private static Task IngredientReasons(
        ScenarioContext context
    )
    {
        var bench = Smithy(context);
        context.Place(ThingDefOf.WoodLog, 4, 0, stackCount: 75);
        var smith = context.Worker(-3, 0, WorkTypeDefOf.Smithing);
        smith.skills.GetSkill(SkillDefOf.Crafting).Level = 10;
        var knife = Stage.AddBill(bench, "Make_MeleeWeapon_Knife");
        knife.ingredientFilter.SetDisallowAll();
        knife.ingredientFilter.SetAllow(ThingDefOf.Steel, true);
        CheckState(context, "no steel", knife, BillStateKind.Blocked, "Missing");
        CheckState(context, "names the one thing allowed", knife, BillStateKind.Blocked, "steel");
        var few = context.Place(ThingDefOf.Steel, 3, 0, stackCount: 5);
        CheckState(context, "too little steel", knife, BillStateKind.Blocked, "have 5");
        few.stackCount = 75;
        CheckState(context, "enough steel", knife, BillStateKind.Ready, "Ready");
        few.SetForbidden(true, false);
        CheckState(context, "forbidden steel", knife, BillStateKind.Blocked, "Missing");
        few.SetForbidden(false, false);
        knife.ingredientSearchRadius = 1f;
        CheckState(context, "steel out of the bill's radius", knife, BillStateKind.Blocked, "Missing");
        return Task.CompletedTask;
    }

    // Workers look for ingredients on the bench's level only
    private static Task IngredientsOnOtherLevel(
        ScenarioContext context
    )
    {
        using var level = new UpperLevel(context);
        var bench = Smithy(context);
        context.Place(ThingDefOf.WoodLog, 4, 0, stackCount: 75);
        var smith = context.Worker(-3, 0, WorkTypeDefOf.Smithing);
        smith.skills.GetSkill(SkillDefOf.Crafting).Level = 10;
        var knife = Stage.AddBill(bench, "Make_MeleeWeapon_Knife");
        knife.ingredientFilter.SetDisallowAll();
        knife.ingredientFilter.SetAllow(ThingDefOf.Steel, true);
        var upstairs = ThingMaker.MakeThing(ThingDefOf.Steel);
        upstairs.stackCount = 70;
        GenSpawn.Spawn(upstairs, context.Cell(9, 9), level.Map);
        upstairs.SetForbidden(false, false);
        CheckState(context, "steel only upstairs", knife, BillStateKind.Blocked, "steel (70 on other levels)");
        var few = context.Place(ThingDefOf.Steel, 3, 0, stackCount: 5);
        CheckState(context, "a little steel here", knife, BillStateKind.Blocked, "steel (have 5, 70 on other levels)");
        few.stackCount = 75;
        CheckState(context, "enough steel here", knife, BillStateKind.Ready, "Ready");
        return Task.CompletedTask;
    }

    private static Task BenchReasons(
        ScenarioContext context
    )
    {
        var stove = Stove(context);
        var cook = context.Worker(-3, 0, DefDatabase<WorkTypeDef>.GetNamed("Cooking"));
        cook.skills.GetSkill(SkillDefOf.Cooking).Level = 10;
        context.Place(ThingDef.Named("RawPotatoes"), 3, 0, stackCount: 75);
        var meal = Stage.AddBill(stove, "CookMealSimple");
        Stage.Power(stove, false);
        CheckState(context, "no power", meal, BillStateKind.Blocked, "no power");
        Stage.Power(stove, true);
        CheckState(context, "powered, with potatoes", meal, BillStateKind.Ready, "Ready");
        return Task.CompletedTask;
    }

    // A real bill job, so the state agrees with what the game does when it says "ready"
    private static async Task Working(
        ScenarioContext context
    )
    {
        var stove = Stove(context);
        Stage.Power(stove, true);
        var cook = context.Worker(-3, 0, DefDatabase<WorkTypeDef>.GetNamed("Cooking"));
        cook.skills.GetSkill(SkillDefOf.Cooking).Level = 10;
        context.Place(ThingDef.Named("RawPotatoes"), 3, 0, stackCount: 75);
        var meal = Stage.AddBill(stove, "CookMealSimple");
        CheckState(context, "before anyone starts", meal, BillStateKind.Ready, "Ready");
        await context.Until("the cook takes the bill", () => cook.CurJob?.bill == meal, 2500);
        CheckState(context, "while cooking", meal, BillStateKind.Working, cook.LabelShortCap);
    }

    private static bool SharedAuthors => ModsConfig.IsActive("doug.nojobauthors");

    // An item left half done, without any ingredients for another
    private static Task Unfinished(
        ScenarioContext context
    )
    {
        // The game's rule, that only the starter can finish it, doesn't hold with No Job Authors
        if (SharedAuthors)
            return UnfinishedShared(context);
        var bench = Smithy(context);
        context.Place(ThingDefOf.WoodLog, 4, 0, stackCount: 75);
        var smith = context.Worker(-3, 0, WorkTypeDefOf.Smithing);
        smith.skills.GetSkill(SkillDefOf.Crafting).Level = 10;
        var knife = (Bill_ProductionWithUft)Stage.AddBill(bench, "Make_MeleeWeapon_Knife");
        knife.ingredientFilter.SetDisallowAll();
        knife.ingredientFilter.SetAllow(ThingDefOf.Steel, true);
        var second = Stage.AddBill(bench, "Make_MeleeWeapon_Knife");
        second.ingredientFilter.SetDisallowAll();
        second.ingredientFilter.SetAllow(ThingDefOf.Steel, true);
        CheckState(context, "nothing started", knife, BillStateKind.Blocked, "Missing");

        var item = LeaveUnfinished(context, knife, smith, 3, 0.4f);
        CheckState(context, "bound, 40% done", knife, BillStateKind.Ready, $"{smith.LabelShortCap} will finish it (40% done)");
        CheckState(context, "the next bill for the same", second, BillStateKind.Blocked, "Missing");
        knife.suspended = true;
        CheckState(context, "suspended", knife, BillStateKind.Suspended, "(40% done)");
        knife.suspended = false;
        item.SetForbidden(true, false);
        CheckState(context, "item forbidden", knife, BillStateKind.Blocked, "forbidden");
        item.SetForbidden(false, false);
        knife.allowedSkillRange = new IntRange(15, 20);
        CheckState(context, "starter outside the skill range", knife, BillStateKind.Blocked, "Only " + smith.LabelShortCap);
        knife.allowedSkillRange = new IntRange(0, 20);

        item.BoundBill = null;
        CheckState(context, "no longer bound: its colonist still takes it up", knife, BillStateKind.Ready, "will finish it (40% done)");
        CheckState(context, "for the first bill only", second, BillStateKind.Blocked, "Missing");
        smith.workSettings.SetPriority(WorkTypeDefOf.Smithing, 0);
        CheckState(context, "its colonist off smithing", knife, BillStateKind.Blocked, "No one is assigned to");
        return Task.CompletedTask;
    }

    // With No Job Authors: whoever started it is away, and another smith finishes it
    private static async Task UnfinishedShared(
        ScenarioContext context
    )
    {
        var bench = Smithy(context);
        context.Place(ThingDefOf.WoodLog, 4, 0, stackCount: 75);
        bench.GetComp<CompRefuelable>()?.Refuel(20f);
        var starter = context.Worker(-3, 0, WorkTypeDefOf.Smithing);
        var other = context.Worker(-3, 2, WorkTypeDefOf.Smithing);
        starter.skills.GetSkill(SkillDefOf.Crafting).Level = 10;
        other.skills.GetSkill(SkillDefOf.Crafting).Level = 10;
        other.drafter.Drafted = true;
        var knife = (Bill_ProductionWithUft)Stage.AddBill(bench, "Make_MeleeWeapon_Knife");
        var item = LeaveUnfinished(context, knife, starter, 3, 0.4f);
        // Finishing it needs what it was made from
        var steel = ThingMaker.MakeThing(ThingDefOf.Steel);
        steel.stackCount = 30;
        item.ingredients.Add(steel);
        starter.workSettings.SetPriority(WorkTypeDefOf.Smithing, 0);

        CheckState(context, "the starter off smithing", knife, BillStateKind.Ready, "Waiting for a worker to finish it (40% done)");
        var tip = BillState.Read(knife, bench).Work?.Tip();
        context.Check($"the tooltip says anyone can: {tip}", tip != null && tip.Contains("Anyone the bill allows") && !tip.Contains("Everyone"));
        knife.SetPawnRestriction(other);
        CheckState(context, "for one colonist only", knife, BillStateKind.Ready, other.LabelShortCap + " will finish it");
        knife.SetAnyPawnRestriction();
        knife.allowedSkillRange = new IntRange(15, 20);
        CheckState(context, "everyone outside the skill range", knife, BillStateKind.Blocked, "15");
        knife.allowedSkillRange = new IntRange(0, 20);
        item.SetForbidden(true, false);
        CheckState(context, "item forbidden", knife, BillStateKind.Blocked, "forbidden");
        item.SetForbidden(false, false);

        item.BoundBill = null;
        CheckState(context, "no longer bound: nobody takes it up", knife, BillStateKind.Blocked, "Missing");
        item.BoundBill = knife;

        other.drafter.Drafted = false;
        await context.Until("the other smith takes it up", () => other.CurJob?.bill == knife, 2500);
        CheckState(context, "while the other works", knife, BillStateKind.Working, other.LabelShortCap + " is working on it");
        await context.Until("the other finishes it", () => item.Destroyed, 10000);
    }

    public static UnfinishedThing LeaveUnfinished(
        Stage stage,
        Bill_ProductionWithUft bill,
        Pawn starter,
        int x,
        float done
    )
    {
        var def = bill.recipe.unfinishedThingDef;
        var item = (UnfinishedThing)stage.Place(def, x, -2, def.MadeFromStuff ? ThingDefOf.Steel : null);
        item.Creator = starter;
        item.BoundBill = bill;
        item.workLeft = bill.GetWorkAmount(item) * (1f - done);
        return item;
    }

    // The same from a real job: started, then interrupted
    private static async Task UnfinishedByJob(
        ScenarioContext context
    )
    {
        var bench = Smithy(context);
        context.Place(ThingDefOf.WoodLog, 4, 0, stackCount: 75);
        context.Place(ThingDefOf.Steel, 3, 0, stackCount: 75);
        bench.GetComp<CompRefuelable>()?.Refuel(20f);
        var smith = context.Worker(-3, 0, WorkTypeDefOf.Smithing);
        smith.skills.GetSkill(SkillDefOf.Crafting).Level = 10;
        var knife = (Bill_ProductionWithUft)Stage.AddBill(bench, "Make_MeleeWeapon_Knife");
        await context.Until("a tenth is done", () => knife.BoundUft is { Initialized: true } item && item.workLeft < 0.9f * knife.GetWorkAmount(item), 4000);
        CheckState(context, "while smithing", knife, BillStateKind.Working, smith.LabelShortCap + " is working on it (");
        smith.drafter.Drafted = true;
        await context.Until("the smith stops", () => smith.CurJob?.bill != knife, 500);
        CheckState(context, "after stopping", knife, BillStateKind.Ready, (SharedAuthors ? "Waiting for a worker to" : smith.LabelShortCap + " will") + " finish it (");
        var done = BillState.Read(knife, bench).Work?.Done;
        context.Check($"the bar shows the item's own progress: {done:0.00}", done is >= 0.1f and < 1f);
    }

    private static Task ProgressText(
        ScenarioContext context
    )
    {
        context.Check("reads 43/10", BillCards.TryProgress("43/10", out var have, out var target) && have == 43 && target == 10);
        context.Check("reads 0 / 3", BillCards.TryProgress("0 / 3", out have, out target) && have == 0 && target == 3);
        context.Check("a repeat count has no progress", !BillCards.TryProgress("5x", out _, out _));
        return Task.CompletedTask;
    }

    private static List<RecipeHolder> Holders(
        Building_WorkTable bench
    ) => bench.def.AllRecipes.Where(recipe => recipe.AvailableNow).Select(recipe => new RecipeHolder(recipe.LabelCap, recipe)).ToList();

    private static Task Batches(
        ScenarioContext context
    )
    {
        var stove = Stove(context);
        var before = RecipeList.MakeableOnly;
        RecipeList.MakeableOnly = false;
        try
        {
            var all = Holders(stove);
            var single = all.First(holder => holder.recipe.defName == "CookMealSimple");
            var bulk = all.First(holder => holder.recipe.defName == "CookMealSimpleBulk");
            var shown = RecipeList.Shown(all, stove);
            context.Check("the simple meal keeps its row", shown.Contains(single));
            context.Check("the x4 meal's own row is gone", !shown.Contains(bulk));
            var batches = RecipeList.BatchesOf(single);
            context.Check($"its row has both sizes, smallest first: {batches?.Select(RecipeList.Amount).ToStringSafeEnumerable()}",
                batches != null && batches.SequenceEqual([single, bulk]));
            var lost = all.Where(holder => !shown.Contains(holder) && !shown.Any(row => RecipeList.BatchesOf(row)?.Contains(holder) == true)).ToList();
            context.Check($"every recipe is a row or on one: {string.Join(", ", lost.Select(holder => holder.recipe.defName))}", lost.Count == 0);
        }
        finally
        {
            RecipeList.MakeableOnly = before;
        }

        return Task.CompletedTask;
    }

    private static Task Makeable(
        ScenarioContext context
    )
    {
        var bench = Smithy(context);
        var knife = DefDatabase<RecipeDef>.GetNamed("Make_MeleeWeapon_Knife");
        bool Can()
        {
            Stock.Forget();
            return RecipeList.CanMake(knife, bench, Workers.On(bench.Map));
        }

        context.Check("nothing to make it from, no one to make it", !Can());
        var smith = context.Worker(-3, 0, WorkTypeDefOf.Smithing);
        smith.skills.GetSkill(SkillDefOf.Crafting).Level = 10;
        context.Check("a smith but no steel", !Can());
        context.Place(ThingDefOf.Steel, 3, 0, stackCount: 75);
        context.Check("a smith and steel", Can());
        return Task.CompletedTask;
    }

    private static Task StockCounts(
        ScenarioContext context
    )
    {
        Stock.Forget();
        var before = Stock.Of(context.Map).Count(ThingDefOf.Steel);
        var steel = context.Place(ThingDefOf.Steel, 3, 0, stackCount: 40);
        context.Place(ThingDefOf.Steel, 5, 0, stackCount: 20);
        Stock.Forget();
        context.Check("counts both stacks", Stock.Of(context.Map).Count(ThingDefOf.Steel) == before + 60);
        steel.SetForbidden(true, false);
        Stock.Forget();
        context.Check("leaves out the forbidden one", Stock.Of(context.Map).Count(ThingDefOf.Steel) == before + 20);
        return Task.CompletedTask;
    }

    private static Task Badges(
        ScenarioContext context
    )
    {
        var pairs = DefDatabase<ThingDef>.AllDefs.Where(def => def.IsWorkTable && !def.AllRecipes.NullOrEmpty())
            .SelectMany(def => def.AllRecipes.Distinct().Select(recipe => (def, recipe, badge: IconBadges.Of(def, recipe)))).ToList();
        context.Check("some recipes that share a picture are labelled", pairs.Any(pair => pair.badge != null));
        foreach (var (def, recipe, badge) in pairs.Where(pair => pair.badge != null))
        {
            var icon = TabBillsDrawer.GetIcon(recipe, null);
            context.Check($"{recipe.defName} at {def.defName} is labelled {badge} but shares its picture with nothing",
                def.AllRecipes.Any(other => other != recipe && TabBillsDrawer.GetIcon(other, null) == icon));
        }

        return Task.CompletedTask;
    }

    private static async Task TabDraws(
        ScenarioContext context
    )
    {
        var bench = Smithy(context);
        var selected = Stage.AddBill(bench, "Make_MeleeWeapon_Knife");
        var satisfied = Stage.AddBill(bench, "Make_MeleeWeapon_LongSword");
        satisfied.repeatMode = BillRepeatModeDefOf.TargetCount;
        satisfied.targetCount = 0;
        Stage.AddBill(bench, "Make_MeleeWeapon_Mace").suspended = true;
        var mode = NiceBillTab.Settings.RecipeListMode;
        var makeable = RecipeList.MakeableOnly;
        var groupingBefore = BillThingsMod.Settings.grouping;
        var errorsBefore = ScenarioRunner.LoggedErrorCount();
        try
        {
            Stage.Select(bench);
            Find.MainTabsRoot.SetCurrentTab(MainButtonDefOf.Inspect, false);
            InspectPaneUtility.OpenTab(typeof(ITab_Bills));
            for (var view = 0; view < 3; view++)
            {
                NiceBillTab.Settings.RecipeListMode = view;
                RecipeList.MakeableOnly = view == 1;
                await context.Frames(5);
                context.Check($"recipe list view {view} drew without errors", ScenarioRunner.LoggedErrorCount() == errorsBefore);
            }

            foreach (var grouping in new[] { QueueGrouping.Product, QueueGrouping.Policy, QueueGrouping.Mine })
            {
                BillThingsMod.Settings.grouping = grouping;
                if (grouping == QueueGrouping.Mine)
                    BillGroups.Instance.Make("drawn", [selected, satisfied]).collapsed = true;
                await context.Frames(5);
                context.Check($"the queue grouped {grouping} drew without errors", ScenarioRunner.LoggedErrorCount() == errorsBefore);
            }

            BillCards.GoTo(selected);
            await context.Frames(5);
            context.Check("going to a bill in a collapsed group opens the group", !BillGroups.Instance.Of(selected).collapsed);
            context.Check("a selected bill drew without errors", ScenarioRunner.LoggedErrorCount() == errorsBefore);
            context.Check("going to a bill selects it", TabBillsDrawer.Selections.Any(selection => selection.SelectedBill == selected));
        }
        finally
        {
            NiceBillTab.Settings.RecipeListMode = mode;
            RecipeList.MakeableOnly = makeable;
            BillThingsMod.Settings.grouping = groupingBefore;
            TabBillsDrawer.SelectBill(null);
            Find.Selector.ClearSelection();
        }
    }
}
