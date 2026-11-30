using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using HarmonyLib;
using Ordo.IngredientStaging;
using RimWorld;
using Verse;
using Verse.AI;

namespace Ordo.BridgeTools.Scenarios;

// Stone blocks (one chunk, no unfinished thing) and tribalwear (60 fabric or leather, made through an unfinished thing) need
// no research; the revolver (two ingredients) has its research marked done while its scenario runs.
public static class IngredientStagingScenarios
{
    private const string ModId = "Ordo.IngredientStaging";

    // Suites: "setup" for the comp and patches, "container" for holding and dropping, "craft" for crafters using staged items,
    // "flag" for the per-bill flag and which bill a bench stages for, "deliver" for haulers filling benches, "eject" for
    // what a bench drops, "counts" for the resource readout and "Do until X" bills, "compat" for other mods in the user's list
    // (skipped unless they're loaded), "polish" for the inspect line
    public static readonly List<Scenario> All = new()
    {
        new("setup_comp_and_patches", "setup", CompAndPatches),
        new("container_drops_when_destroyed", "container", DropsWhenDestroyed),
        new("container_drops_when_minified", "container", DropsWhenMinified),
        new("container_eject", "container", EjectGizmo),
        new("craft_fully_staged", "craft", FullyStaged),
        new("craft_half_staged_unfinished_thing", "craft", HalfStagedUnfinishedThing),
        new("craft_other_bill_ignores_staged", "craft", OtherBillIgnoresStaged),
        new("flag_which_recipes", "flag", WhichRecipes),
        new("flag_saved_and_copied", "flag", SavedAndCopied),
        new("flag_staged_bill_selection", "flag", StagedBillSelection),
        new("deliver_one_hauler_fills", "deliver", OneHaulerFills),
        new("deliver_two_haulers_dont_overfill", "deliver", TwoHaulersDontOverfill),
        new("deliver_only_when_wanted", "deliver", OnlyWhenWanted),
        new("deliver_each_ingredient_powered", "deliver", EachIngredientPowered),
        new("deliver_guard_drops_unwanted", "deliver", GuardDropsUnwanted),
        new("deliver_and_craft", "deliver", DeliverAndCraft),
        new("eject_bill_change_keeps_usable", "eject", BillChangeKeepsUsable),
        new("eject_filter_change", "eject", FilterChange),
        new("eject_one_kind_completes", "eject", OneKindCompletes),
        new("eject_not_while_crafting", "eject", NotWhileCrafting),
        new("counts_readout_and_bills", "counts", ReadoutAndBills),
        new("polish_inspect_progress", "polish", InspectProgress),
        new("compat_bwm_paste_and_links", "compat", BwmPasteAndLinks, requiresMod: "falconne.bwm"),
        new("compat_iche_build_readout", "compat", IcheBuildReadout, requiresMod: "mlie.iclearlyhaveenough")
    };

    // The work type that does bills at a bench, from the work giver that serves it: mods such as [FSF] Complex Jobs move
    // stonecutting out of Crafting into a work type of its own
    private static WorkTypeDef WorkTypeFor(
        string benchDefName
    )
    {
        var bench = Def(benchDefName);
        return DefDatabase<WorkGiverDef>.AllDefsListForReading
            .First(giver => typeof(WorkGiver_DoBill).IsAssignableFrom(giver.giverClass) && giver.fixedBillGiverDefs?.Contains(bench) == true)
            .workType;
    }

    private static WorkTypeDef Tailoring => WorkTypeFor("HandTailoringBench");

    private static ThingDef Def(
        string defName
    ) => DefDatabase<ThingDef>.GetNamed(defName);

    private static Bill_Production AddBill(
        Building_WorkTable bench,
        RecipeDef recipe
    )
    {
        var bill = (Bill_Production)recipe.MakeNewBill();
        bench.BillStack.AddBill(bill);
        return bill;
    }

    private static RecipeDef RecipeFor(
        Building_WorkTable bench,
        string productDefName
    ) => bench.def.AllRecipes.First(recipe => recipe.ProducedThingDef?.defName == productDefName);

    // How many of def lie on the map within the stage, spawned
    private static int OnMap(
        ScenarioContext context,
        ThingDef def
    ) => context.Map.listerThings.ThingsOfDef(def)
        .Where(thing => thing.Position.InHorDistOf(context.Cell(0, 0), StageSites.Radius))
        .Sum(thing => thing.stackCount);

    // Things a crafter made, a bench dropped or a scenario left staged need no clearing up here: the stage's cleanup destroys
    // its benches, which drop what they hold, then every item on the site

    // Whether the mod has a patch of this kind on a vanilla method
    private static bool Patched(
        System.Reflection.MethodBase method,
        System.Func<HarmonyLib.Patches, IEnumerable<Patch>> kind
    ) => Harmony.GetPatchInfo(method) is { } info && kind(info).Any(patch => patch.owner == ModId);

    // The revolver: 30 steel and 2 components, a recipe with two ingredients, at a bench that stages
    private static RecipeDef RevolverRecipe => DefDatabase<RecipeDef>.AllDefsListForReading.First(r => r.ProducedThingDef?.defName == "Gun_Revolver");

    private static Building_WorkTable RevolverBench(
        ScenarioContext context
    ) => (Building_WorkTable)context.Build(RevolverRecipe.AllRecipeUsers.First(def => def.HasComp(typeof(CompIngredientStaging))), 0, 0);

    private static Task CompAndPatches(
        ScenarioContext context
    )
    {
        context.Check("the stonecutter's table gets the staging comp", Def("TableStonecutter").HasComp(typeof(CompIngredientStaging)));
        context.Check("the hand tailoring bench gets the staging comp", Def("HandTailoringBench").HasComp(typeof(CompIngredientStaging)));
        var autonomous = DefDatabase<ThingDef>.AllDefsListForReading
            .Where(def => def.thingClass != null && typeof(Building_WorkTableAutonomous).IsAssignableFrom(def.thingClass)).ToList();
        context.Check($"no autonomous bench gets it: {string.Join(", ", autonomous.Where(def => def.HasComp(typeof(CompIngredientStaging))))}",
            autonomous.All(def => !def.HasComp(typeof(CompIngredientStaging))));
        context.Check("the map has a staging tracker", context.Map.GetComponent<StagingTracker>() != null);

        context.Check("the ingredient search has the mod's transpiler",
            Patched(AccessTools.Method(typeof(WorkGiver_DoBill), nameof(WorkGiver_DoBill.TryFindBestIngredientsHelper)), info => info.Transpilers));
        context.Check("CalculateIngredients has the mod's postfix",
            Patched(AccessTools.Method(typeof(Toils_Recipe), nameof(Toils_Recipe.CalculateIngredients)), info => info.Postfixes));
        context.Check("the resource counter has the mod's postfix",
            Patched(AccessTools.Method(typeof(ResourceCounter), nameof(ResourceCounter.UpdateResourceCounts)), info => info.Postfixes));
        context.Check("CountProducts has the mod's postfix",
            Patched(AccessTools.Method(typeof(RecipeWorkerCounter), nameof(RecipeWorkerCounter.CountProducts)), info => info.Postfixes));
        return Task.CompletedTask;
    }

    private static Task DropsWhenDestroyed(
        ScenarioContext context
    )
    {
        var cloth = ThingDefOf.Cloth;
        var bench = (Building_WorkTable)context.Build(Def("HandTailoringBench"), 0, 0);
        var comp = CompIngredientStaging.For(bench);
        var tracker = context.Map.GetComponent<StagingTracker>();
        context.Check("the spawned bench is registered with the tracker", tracker.Benches.Contains(comp));

        var stack = context.Place(cloth, 4, 4, stackCount: 30);
        var moved = comp.Stage(stack, 20);
        context.Check($"20 of the 30 cloth went in: {moved}", moved == 20 && comp.Staged.TotalStackCountOfDef(cloth) == 20);
        context.Check($"10 stay on the map: {OnMap(context, cloth)}", OnMap(context, cloth) == 10);
        context.Check("the staged cloth's position is held at the bench", comp.Staged.All(thing => thing.PositionHeld == bench.Position));

        bench.Destroy(DestroyMode.Deconstruct);
        context.Check($"destroyed, the bench drops its 20 cloth: {OnMap(context, cloth)} on the map", OnMap(context, cloth) == 30);
        context.Check("the destroyed bench left the tracker", !tracker.Benches.Contains(comp));

        return Task.CompletedTask;
    }

    private static Task DropsWhenMinified(
        ScenarioContext context
    )
    {
        var cloth = ThingDefOf.Cloth;
        var bench = (Building_WorkTable)context.Build(Def("HandTailoringBench"), 0, 0);
        var comp = CompIngredientStaging.For(bench);
        comp.Stage(context.Place(cloth, 4, 4, stackCount: 25), 25);
        var minified = bench.MakeMinified();
        context.Check($"minified, the bench drops its 25 cloth: {OnMap(context, cloth)} on the map", OnMap(context, cloth) == 25);
        context.Check("the minified bench holds nothing", comp.Staged.Count == 0);

        return Task.CompletedTask;
    }

    private static Task EjectGizmo(
        ScenarioContext context
    )
    {
        var cloth = ThingDefOf.Cloth;
        var bench = (Building_WorkTable)context.Build(Def("HandTailoringBench"), 0, 0);
        var comp = CompIngredientStaging.For(bench);
        context.Check("an empty bench offers no eject", !comp.CompGetGizmosExtra().OfType<Command_Action>().Any());

        var bill = FlaggedTribalwear(bench);
        context.Check("flagging the bill makes the bench stage for it", comp.StagedFor == bill);
        comp.Stage(context.Place(cloth, 4, 4, stackCount: 15), 15);
        context.Check($"the inspect string names the bill and the cloth: {comp.CompInspectStringExtra()}",
            comp.CompInspectStringExtra()?.Contains("15") == true);
        var eject = comp.CompGetGizmosExtra().OfType<Command_Action>().FirstOrDefault();
        context.Check("a stocked bench offers eject", eject != null);
        eject?.action();
        context.Check($"eject drops the cloth by the bench: {OnMap(context, cloth)}", OnMap(context, cloth) == 15 && comp.Staged.Count == 0);
        context.Check("eject forgets the bill", comp.StagedFor == null);

        return Task.CompletedTask;
    }

    // No chunk anywhere on the map, so the blocks can only come from the staged one
    private static async Task FullyStaged(
        ScenarioContext context
    )
    {
        var chunk = Def("ChunkGranite");
        var blocks = Def("BlocksGranite");
        var bench = (Building_WorkTable)context.Build(Def("TableStonecutter"), 0, 0);
        var comp = CompIngredientStaging.For(bench);
        var bill = AddBill(bench, DefDatabase<RecipeDef>.GetNamed("Make_StoneBlocksGranite"));
        BillStaging.SetFlagged(bill, true);
        context.Check($"the bench stages for the blocks bill: {(BillStaging.CanStage(bill, out var reason) ? "it can be staged" : reason)}",
            comp.StagedFor == bill);
        comp.Stage(context.Place(chunk, 6, 6), 1);
        context.Check("no granite chunk is left on the map", OnMap(context, chunk) == 0);

        var crafter = context.Worker(-6, -6, WorkTypeFor("TableStonecutter"));
        await context.Until("the crafter cuts blocks", () => OnMap(context, blocks) > 0, 6000);
        context.Check("the staged chunk was used", comp.Staged.Count == 0);
        context.Check($"the bill counts one done: {bill.repeatCount} left", bill.repeatCount == 0);
        crafter.jobs.StopAll();
    }

    // 30 fabric staged and 30 on the floor: the crafter fetches the 30, makes the unfinished tribalwear from all 60, and the
    // staged 30 leave the bench into it
    private static async Task HalfStagedUnfinishedThing(
        ScenarioContext context
    )
    {
        var cloth = ThingDefOf.Cloth;
        var tribalwear = Def("Apparel_TribalA");
        var bench = (Building_WorkTable)context.Build(Def("HandTailoringBench"), 0, 0);
        var comp = CompIngredientStaging.For(bench);
        var bill = FlaggedTribalwear(bench);
        comp.Stage(context.Place(cloth, 6, 6, stackCount: 30), 30);
        context.Place(cloth, -4, 6, stackCount: 30);

        var crafter = context.Worker(-6, -6, Tailoring);
        await context.Until("the crafter starts the unfinished tribalwear",
            () => context.Map.listerThings.AllThings.Any(thing => thing is UnfinishedThing), 6000);
        context.Check($"the staged cloth left the bench: {comp.Staged.TotalStackCountOfDef(cloth)} left", comp.Staged.Count == 0);
        context.Check($"the floor cloth was fetched: {OnMap(context, cloth)} left", OnMap(context, cloth) == 0);
        var unfinished = context.Map.listerThings.AllThings.OfType<UnfinishedThing>().FirstOrDefault();
        var inside = unfinished?.ingredients.Where(thing => thing.def == cloth).Sum(thing => thing.stackCount) ?? 0;
        context.Check($"the unfinished tribalwear holds all 60: {inside}", inside == 60);

        await context.Until("the crafter finishes the tribalwear", () => OnMap(context, tribalwear) > 0, 20000);
        context.Check("no cloth is left anywhere", OnMap(context, cloth) == 0 && comp.Staged.Count == 0);
        crafter.jobs.StopAll();
    }

    // Cloth staged for one tribalwear bill; a crafter working a second tribalwear bill, with no cloth on the map, can't use it
    private static async Task OtherBillIgnoresStaged(
        ScenarioContext context
    )
    {
        var cloth = ThingDefOf.Cloth;
        var tribalwear = Def("Apparel_TribalA");
        var bench = (Building_WorkTable)context.Build(Def("HandTailoringBench"), 0, 0);
        var comp = CompIngredientStaging.For(bench);
        var recipe = RecipeFor(bench, "Apparel_TribalA");
        var other = AddBill(bench, recipe);
        var staged = AddBill(bench, recipe);
        // The staged bill is only for someone else, so this crafter can work only the other bill
        staged.SetPawnRestriction(context.Colonist(8, -8));
        BillStaging.SetFlagged(staged, true);
        comp.Stage(context.Place(cloth, 6, 6, stackCount: 60), 60);

        var crafter = context.Worker(-6, -6, Tailoring);
        await context.Step(1500);
        context.Check("the other bill's crafter left the staged cloth alone", comp.Staged.TotalStackCountOfDef(cloth) == 60);
        context.Check("no tribalwear was started", !context.Map.listerThings.AllThings.Any(thing => thing is UnfinishedThing));
        context.Check($"the crafter isn't doing a bill: {crafter.CurJobDef?.defName}", crafter.CurJobDef != JobDefOf.DoBill);
        crafter.jobs.StopAll();
    }

    // Cooking counts nutrition, so it can't be flagged; stone blocks (one chunk) and tribalwear (60 fabric or leather) count
    // whole items and can
    private static Task WhichRecipes(
        ScenarioContext context
    )
    {
        var stove = (Building_WorkTable)context.Build(Def("FueledStove"), -6, 0);
        var meal = AddBill(stove, DefDatabase<RecipeDef>.GetNamed("CookMealSimple"));
        context.Check("a simple meal can't be staged", !BillStaging.CanStage(meal, out var mealReason));
        context.Check($"the reason is that it's measured, not counted: {mealReason}",
            mealReason == "Ordo_IngredientStaging_NotCounted".Translate().ToString());

        var cutter = (Building_WorkTable)context.Build(Def("TableStonecutter"), 0, 0);
        var blocks = AddBill(cutter, DefDatabase<RecipeDef>.GetNamed("Make_StoneBlocksGranite"));
        context.Check("granite blocks can be staged", BillStaging.CanStage(blocks, out _));

        var tailor = (Building_WorkTable)context.Build(Def("HandTailoringBench"), 6, 0);
        var tribalwear = AddBill(tailor, RecipeFor(tailor, "Apparel_TribalA"));
        context.Check("tribalwear can be staged", BillStaging.CanStage(tribalwear, out _));

        var loose = (Bill_Production)DefDatabase<RecipeDef>.GetNamed("Make_StoneBlocksGranite").MakeNewBill();
        context.Check("a bill on no bench can't", !BillStaging.CanStage(loose, out _));
        return Task.CompletedTask;
    }

    private static Task SavedAndCopied(
        ScenarioContext context
    )
    {
        var bench = (Building_WorkTable)context.Build(Def("HandTailoringBench"), 0, 0);
        var recipe = RecipeFor(bench, "Apparel_TribalA");
        var flagged = AddBill(bench, recipe);
        var plain = AddBill(bench, recipe);
        BillStaging.SetFlagged(flagged, true);
        context.Check("the flag is set", BillStaging.IsFlagged(flagged) && !BillStaging.IsFlagged(plain));

        context.Check("a copy of the flagged bill is flagged", BillStaging.IsFlagged(flagged.Clone()));
        context.Check("a copy of the plain bill isn't", !BillStaging.IsFlagged(plain.Clone()));

        var saved = Scribe.saver.DebugOutputFor(flagged);
        context.Check($"the flagged bill saves the flag: {saved.Length} characters", saved.Contains("<ordo_preStageIngredients>True</ordo_preStageIngredients>"));
        context.Check("the plain bill saves nothing for it", !Scribe.saver.DebugOutputFor(plain).Contains("ordo_preStageIngredients"));

        BillStaging.SetFlagged(flagged, false);
        context.Check("the flag can be cleared", !BillStaging.IsFlagged(flagged));
        return Task.CompletedTask;
    }

    // Bills A (plain), B (flagged, suspended) and C (flagged): the bench stages for C. Unsuspended, B comes first. Holding
    // cloth for B, it stays with B when B no longer wants doing; unflagged, the bench moves on to C and keeps B's cloth,
    // which C can use. C deleted, it stages for nothing and drops the cloth.
    private static Task StagedBillSelection(
        ScenarioContext context
    )
    {
        var cloth = ThingDefOf.Cloth;
        var bench = (Building_WorkTable)context.Build(Def("HandTailoringBench"), 0, 0);
        var comp = CompIngredientStaging.For(bench);
        var recipe = RecipeFor(bench, "Apparel_TribalA");
        var a = AddBill(bench, recipe);
        var b = AddBill(bench, recipe);
        var c = AddBill(bench, recipe);
        b.suspended = true;
        BillStaging.SetFlagged(b, true);
        BillStaging.SetFlagged(c, true);
        comp.RefreshStagedBill();
        context.Check($"with B suspended, the bench stages for C: {Which(comp, a, b, c)}", comp.StagedFor == c);

        b.suspended = false;
        comp.RefreshStagedBill();
        context.Check($"unsuspended, B comes first: {Which(comp, a, b, c)}", comp.StagedFor == b);

        comp.Stage(context.Place(cloth, 6, 6, stackCount: 30), 30);
        b.repeatCount = 0;
        comp.RefreshStagedBill();
        context.Check($"holding cloth for B, the bench keeps B though B no longer wants doing: {Which(comp, a, b, c)}",
            comp.StagedFor == b && comp.Staged.Count == 1);

        BillStaging.SetFlagged(b, false);
        context.Check($"B unflagged, the bench stages for C, the same recipe, and keeps the cloth: {Which(comp, a, b, c)}",
            comp.StagedFor == c && comp.Staged.TotalStackCountOfDef(cloth) == 30 && OnMap(context, cloth) == 0);

        bench.BillStack.Delete(c);
        comp.RefreshStagedBill();
        context.Check($"C deleted, the bench stages for nothing and drops the cloth: {Which(comp, a, b, c)}",
            comp.StagedFor == null && comp.Staged.Count == 0 && OnMap(context, cloth) == 30);

        return Task.CompletedTask;
    }

    // Pawns on a staging delivery to the bench right now
    private static int Delivering(
        ScenarioContext context,
        Thing bench
    ) => context.Map.mapPawns.FreeColonistsSpawned.Count(pawn => pawn.CurJobDef == StagingDefOf.Ordo_StageIngredient && pawn.CurJob.targetB.Thing == bench);

    private static Bill_Production FlaggedTribalwear(
        Building_WorkTable bench
    )
    {
        var bill = AddBill(bench, RecipeFor(bench, "Apparel_TribalA"));
        BillStaging.SetFlagged(bill, true);
        return bill;
    }

    // One hauler brings 60 of a 75 stack, the batch, and no more
    private static async Task OneHaulerFills(
        ScenarioContext context
    )
    {
        var cloth = ThingDefOf.Cloth;
        var bench = (Building_WorkTable)context.Build(Def("HandTailoringBench"), 0, 0);
        var comp = CompIngredientStaging.For(bench);
        FlaggedTribalwear(bench);
        context.Place(cloth, -10, 10, stackCount: 75);
        var hauler = context.Worker(10, -10, WorkTypeDefOf.Hauling);
        await context.Until("the hauler stages 60 cloth", () => comp.Staged.TotalStackCountOfDef(cloth) == 60, 4000);
        await context.Step(900);
        context.Check($"the bench still holds exactly 60: {comp.Staged.TotalStackCountOfDef(cloth)}", comp.Staged.TotalStackCountOfDef(cloth) == 60);
        context.Check($"15 stay on the map: {OnMap(context, cloth)}", OnMap(context, cloth) == 15);
        context.Check($"the hauler isn't delivering more: {hauler.CurJobDef?.defName}", hauler.CurJobDef != StagingDefOf.Ordo_StageIngredient);
    }

    // Two haulers, two 40 stacks: one delivery at a time, and the bench ends with 60, not 80
    private static async Task TwoHaulersDontOverfill(
        ScenarioContext context
    )
    {
        var cloth = ThingDefOf.Cloth;
        var bench = (Building_WorkTable)context.Build(Def("HandTailoringBench"), 0, 0);
        var comp = CompIngredientStaging.For(bench);
        FlaggedTribalwear(bench);
        context.Place(cloth, -10, 10, stackCount: 40);
        context.Place(cloth, 10, 10, stackCount: 40);
        context.Worker(10, -10, WorkTypeDefOf.Hauling);
        context.Worker(-10, -10, WorkTypeDefOf.Hauling);
        var most = 0;
        await context.Until("the haulers stage 60 cloth", () =>
        {
            most = System.Math.Max(most, Delivering(context, bench));
            return comp.Staged.TotalStackCountOfDef(cloth) == 60;
        }, 6000);
        for (var i = 0; i < 60; i++)
        {
            most = System.Math.Max(most, Delivering(context, bench));
            await context.Step(15);
        }

        context.Check($"no more than one delivery at a time: {most}", most == 1);
        context.Check($"the bench holds exactly 60: {comp.Staged.TotalStackCountOfDef(cloth)}", comp.Staged.TotalStackCountOfDef(cloth) == 60);
        context.Check($"20 stay on the map: {OnMap(context, cloth)}", OnMap(context, cloth) == 20);
    }

    // Nothing is delivered for an unflagged bill or a flagged but suspended one; unsuspended, it is
    private static async Task OnlyWhenWanted(
        ScenarioContext context
    )
    {
        var cloth = ThingDefOf.Cloth;
        var bench = (Building_WorkTable)context.Build(Def("HandTailoringBench"), 0, 0);
        var comp = CompIngredientStaging.For(bench);
        var bill = AddBill(bench, RecipeFor(bench, "Apparel_TribalA"));
        context.Place(cloth, -10, 10, stackCount: 75);
        context.Worker(10, -10, WorkTypeDefOf.Hauling);
        await context.Step(900);
        context.Check($"nothing delivered for an unflagged bill: {comp.Staged.Count} stacks", comp.Staged.Count == 0);

        bill.suspended = true;
        BillStaging.SetFlagged(bill, true);
        await context.Step(900);
        context.Check($"nothing delivered for a suspended bill: {comp.Staged.Count} stacks", comp.Staged.Count == 0);

        bill.suspended = false;
        await context.Until("unsuspended, the bill gets its cloth", () => comp.Staged.TotalStackCountOfDef(cloth) == 60, 4000);
    }

    // A revolver (30 steel, 2 components) at a machining table: nothing while it's unpowered; powered, the steel comes
    // though there are no components; components placed later come too
    private static async Task EachIngredientPowered(
        ScenarioContext context
    )
    {
        var steel = ThingDefOf.Steel;
        var components = ThingDefOf.ComponentIndustrial;
        var recipe = RevolverRecipe;
        // Its research done while the scenario runs: mods such as 1trickPwnyta's Defaults stop bills for unavailable recipes
        var research = new List<ResearchProjectDef>();
        if (recipe.researchPrerequisite != null)
        {
            research.Add(recipe.researchPrerequisite);
        }

        research.AddRange(recipe.researchPrerequisites ?? new List<ResearchProjectDef>());
        var progress = research.Distinct().ToDictionary(project => project, project => Find.ResearchManager.GetProgress(project));
        foreach (var project in progress.Keys)
        {
            Find.ResearchManager.progress[project] = project.Cost;
        }

        try
        {
            var bench = RevolverBench(context);
            var comp = CompIngredientStaging.For(bench);
            var bill = AddBill(bench, recipe);
            BillStaging.SetFlagged(bill, true);
            context.Check($"the {bench.def.defName}'s {recipe.defName} bill can be staged: {(BillStaging.CanStage(bill, out var reason) ? "it can" : reason)}; ingredients: {string.Join(", ", recipe.ingredients.Select(ingredient => ingredient.Summary))}",
                comp.StagedFor == bill);
            context.Place(steel, -10, 10, stackCount: 50);
            context.Worker(10, -10, WorkTypeDefOf.Hauling);
            var powered = bench.TryGetComp<CompPowerTrader>() != null;
            if (powered)
            {
                ScenarioContext.Power(bench, false);
                await context.Step(900);
                context.Check($"nothing delivered to an unpowered bench: {comp.Staged.Count} stacks", comp.Staged.Count == 0);
                ScenarioContext.Power(bench, true);
            }

            await context.Until("the steel is staged without components", () => comp.Staged.TotalStackCountOfDef(steel) == 30, 4000);
            context.Check("no components staged", comp.Staged.TotalStackCountOfDef(components) == 0);
            context.Place(components, 10, 10, stackCount: 5);
            await context.Until("placed, the components are staged", () => comp.Staged.TotalStackCountOfDef(components) == 2, 4000);
            await context.Step(600);
            context.Check($"the bench holds 30 steel and 2 components: {comp.Staged.TotalStackCountOfDef(steel)}, {comp.Staged.TotalStackCountOfDef(components)}",
                comp.Staged.TotalStackCountOfDef(steel) == 30 && comp.Staged.TotalStackCountOfDef(components) == 2);
        }
        finally
        {
            foreach (var (project, was) in progress)
            {
                Find.ResearchManager.progress[project] = was;
            }
        }
    }

    // While the hauler carries cloth over, the bench is filled another way: on arrival it takes none, and the cloth is
    // dropped by the bench
    private static async Task GuardDropsUnwanted(
        ScenarioContext context
    )
    {
        var cloth = ThingDefOf.Cloth;
        var bench = (Building_WorkTable)context.Build(Def("HandTailoringBench"), 0, 0);
        var comp = CompIngredientStaging.For(bench);
        FlaggedTribalwear(bench);
        context.Place(cloth, -14, 14, stackCount: 60);
        var hauler = context.Worker(14, -14, WorkTypeDefOf.Hauling);
        await context.Until("the hauler picks up the cloth",
            () => hauler.CurJobDef == StagingDefOf.Ordo_StageIngredient && hauler.carryTracker.CarriedThing?.def == cloth, 4000);
        comp.Stage(context.Place(cloth, 3, 3, stackCount: 60), 60);
        await context.Until("the hauler's delivery ends", () => hauler.CurJobDef != StagingDefOf.Ordo_StageIngredient, 4000);
        await context.Step(60);
        context.Check($"the bench still holds 60: {comp.Staged.TotalStackCountOfDef(cloth)}", comp.Staged.TotalStackCountOfDef(cloth) == 60);
        context.Check($"the carried 60 are on the map: {OnMap(context, cloth)}", OnMap(context, cloth) == 60);
    }

    // A hauler and a tailor, 130 cloth, two tribalwear: the bench never holds more than a batch, both are made, and the 10
    // left over, not enough for a third, stay on the map
    private static async Task DeliverAndCraft(
        ScenarioContext context
    )
    {
        var cloth = ThingDefOf.Cloth;
        var tribalwear = Def("Apparel_TribalA");
        var bench = (Building_WorkTable)context.Build(Def("HandTailoringBench"), 0, 0);
        var comp = CompIngredientStaging.For(bench);
        var bill = FlaggedTribalwear(bench);
        bill.repeatCount = 2;
        context.Place(cloth, -10, 10, stackCount: 75);
        context.Place(cloth, 10, 10, stackCount: 55);
        context.Worker(10, -10, WorkTypeDefOf.Hauling);
        var tailor = context.Worker(-10, -10, Tailoring);
        var most = 0;
        await context.Until("two tribalwear are made", () =>
        {
            most = System.Math.Max(most, comp.Staged.TotalStackCountOfDef(cloth));
            return OnMap(context, tribalwear) >= 2;
        }, 40000, 20);
        tailor.jobs.StopAll();
        await context.Step(900);
        context.Check($"the bench never held more than 60: {most}", most <= 60);
        context.Check($"the bench holds nothing: {comp.Staged.TotalStackCountOfDef(cloth)}", comp.Staged.Count == 0);
        context.Check($"10 cloth stay on the map: {OnMap(context, cloth)}", OnMap(context, cloth) == 10);
    }

    // 60 cloth staged for tribalwear; tribalwear unflagged and a flagged shirt bill (40 fabric) next: the bench keeps 40
    // for the shirt and drops 20
    private static Task BillChangeKeepsUsable(
        ScenarioContext context
    )
    {
        var cloth = ThingDefOf.Cloth;
        var bench = (Building_WorkTable)context.Build(Def("HandTailoringBench"), 0, 0);
        var comp = CompIngredientStaging.For(bench);
        var tribalwear = FlaggedTribalwear(bench);
        var shirtRecipe = RecipeFor(bench, "Apparel_BasicShirt");
        var shirt = AddBill(bench, shirtRecipe);
        BillStaging.SetFlagged(shirt, true);
        comp.Stage(context.Place(cloth, 6, 6, stackCount: 60), 60);
        context.Check("the bench stages for tribalwear", comp.StagedFor == tribalwear);

        BillStaging.SetFlagged(tribalwear, false);
        var needed = shirtRecipe.ingredients[0].CountRequiredOfFor(cloth, shirtRecipe, shirt);
        context.Check($"unflagged, the bench stages for the shirt", comp.StagedFor == shirt);
        context.Check($"it keeps the {needed} cloth a shirt takes: {comp.Staged.TotalStackCountOfDef(cloth)}",
            needed < 60 && comp.Staged.TotalStackCountOfDef(cloth) == needed);
        context.Check($"and drops the rest: {OnMap(context, cloth)}", OnMap(context, cloth) == 60 - needed);

        return Task.CompletedTask;
    }

    // Staged things the bill's filter stops allowing are dropped: a kind disallowed, and a hit point range the stack is below
    private static Task FilterChange(
        ScenarioContext context
    )
    {
        var cloth = ThingDefOf.Cloth;
        var leather = Def("Leather_Plain");
        var bench = (Building_WorkTable)context.Build(Def("HandTailoringBench"), 0, 0);
        var comp = CompIngredientStaging.For(bench);
        var bill = FlaggedTribalwear(bench);
        comp.Stage(context.Place(leather, 6, 6, stackCount: 60), 60);
        comp.RefreshStagedBill();
        context.Check("allowed, the leather stays", comp.Staged.TotalStackCountOfDef(leather) == 60);
        bill.ingredientFilter.SetAllow(leather, false);
        comp.RefreshStagedBill();
        context.Check($"disallowed, the leather is dropped: {comp.Staged.TotalStackCountOfDef(leather)} staged, {OnMap(context, leather)} on the map",
            comp.Staged.Count == 0 && OnMap(context, leather) == 60);

        var worn = context.Place(cloth, -6, 6, stackCount: 60);
        worn.HitPoints = worn.MaxHitPoints / 4;
        comp.Stage(worn, 60);
        comp.RefreshStagedBill();
        context.Check("worn cloth stays while the bill takes any hit points", comp.Staged.TotalStackCountOfDef(cloth) == 60);
        bill.ingredientFilter.AllowedHitPointsPercents = new FloatRange(0.5f, 1f);
        comp.RefreshStagedBill();
        context.Check($"below the bill's hit points, the worn cloth is dropped: {OnMap(context, cloth)} on the map",
            comp.Staged.Count == 0 && OnMap(context, cloth) == 60);

        return Task.CompletedTask;
    }

    // 30 cloth and 30 leather: neither fills the tribalwear's 60, so both stay. 30 more leather fill it, and the cloth is
    // dropped. Then 20 more leather beyond the batch are dropped too.
    private static Task OneKindCompletes(
        ScenarioContext context
    )
    {
        var cloth = ThingDefOf.Cloth;
        var leather = Def("Leather_Plain");
        var bench = (Building_WorkTable)context.Build(Def("HandTailoringBench"), 0, 0);
        var comp = CompIngredientStaging.For(bench);
        FlaggedTribalwear(bench);
        comp.Stage(context.Place(cloth, 6, 6, stackCount: 30), 30);
        comp.Stage(context.Place(leather, -6, 6, stackCount: 30), 30);
        comp.RefreshStagedBill();
        context.Check($"two part batches both stay: {comp.Staged.TotalStackCountOfDef(cloth)} cloth, {comp.Staged.TotalStackCountOfDef(leather)} leather",
            comp.Staged.TotalStackCountOfDef(cloth) == 30 && comp.Staged.TotalStackCountOfDef(leather) == 30);

        comp.Stage(context.Place(leather, -6, 6, stackCount: 30), 30);
        comp.RefreshStagedBill();
        context.Check($"60 leather fill it, and the cloth is dropped: {comp.Staged.TotalStackCountOfDef(cloth)} cloth staged, {OnMap(context, cloth)} on the map",
            comp.Staged.TotalStackCountOfDef(cloth) == 0 && OnMap(context, cloth) == 30 && comp.Staged.TotalStackCountOfDef(leather) == 60);

        comp.Stage(context.Place(leather, -6, 6, stackCount: 20), 20);
        comp.RefreshStagedBill();
        context.Check($"20 more leather than a batch are dropped: {comp.Staged.TotalStackCountOfDef(leather)} staged, {OnMap(context, leather)} on the map",
            comp.Staged.TotalStackCountOfDef(leather) == 60 && OnMap(context, leather) == 20);

        return Task.CompletedTask;
    }

    // A tailor starts on staged cloth; the bill is unflagged while they walk over. The bench keeps the cloth they've
    // reserved, and the tribalwear is made from it.
    private static async Task NotWhileCrafting(
        ScenarioContext context
    )
    {
        var cloth = ThingDefOf.Cloth;
        var tribalwear = Def("Apparel_TribalA");
        var bench = (Building_WorkTable)context.Build(Def("HandTailoringBench"), 0, 0);
        var comp = CompIngredientStaging.For(bench);
        var bill = FlaggedTribalwear(bench);
        comp.Stage(context.Place(cloth, 6, 6, stackCount: 60), 60);
        var tailor = context.Worker(-14, -14, Tailoring);
        await context.Until("the tailor takes the bill", () => tailor.CurJobDef == JobDefOf.DoBill, 2000, 1);
        BillStaging.SetFlagged(bill, false);
        context.Check($"unflagged mid-job, the bench keeps the reserved cloth: {comp.Staged.TotalStackCountOfDef(cloth)}",
            comp.Staged.TotalStackCountOfDef(cloth) == 60 && OnMap(context, cloth) == 0);
        await context.Until("the tribalwear is made", () => OnMap(context, tribalwear) > 0, 20000, 20);
        context.Check($"from the staged cloth: {OnMap(context, cloth)} cloth on the map", OnMap(context, cloth) == 0 && comp.Staged.Count == 0);
    }

    // 2 components staged for a revolver still count: in the resource readout at once, in a components bill that reads the
    // readout, and in one with a hit point limit, which counts things instead. Ejected loose, they leave the readout. Checked
    // as changes, since the test map may hold components of its own.
    private static Task ReadoutAndBills(
        ScenarioContext context
    )
    {
        var components = ThingDefOf.ComponentIndustrial;
        var revolver = RevolverRecipe;
        var bench = RevolverBench(context);
        var comp = CompIngredientStaging.For(bench);
        BillStaging.SetFlagged(AddBill(bench, revolver), true);

        var make = DefDatabase<RecipeDef>.AllDefsListForReading.First(r => r.ProducedThingDef == components && r.products.Count == 1);
        var fabrication = (Building_WorkTable)context.Build(make.AllRecipeUsers.First(), 0, -8);
        var counter = make.WorkerCounter;

        // A new bill for each count: a mod may cache a bill's count when it's asked for outside a tick, as the user's
        // Tweaks does for the bill tab
        int Count(
            bool hitPointLimit
        )
        {
            var bill = AddBill(fabrication, make);
            if (hitPointLimit)
            {
                bill.hpRange = new FloatRange(0.5f, 1f);
            }

            var count = counter.CountProducts(bill);
            fabrication.BillStack.Delete(bill);
            return count;
        }

        var floor = context.Place(components, 8, 8, stackCount: 5);
        context.Map.resourceCounter.UpdateResourceCounts();
        var readout = context.Map.resourceCounter.GetCount(components);

        comp.Stage(floor, 2);
        context.Check($"staged, the readout keeps them at once: {readout} before, {context.Map.resourceCounter.GetCount(components)} after",
            context.Map.resourceCounter.GetCount(components) == readout + 2);

        // Each count with the 2 staged, then with them destroyed and the floor's 3 left as they were: the difference is
        // what staging adds, however vanilla or other mods count the floor stack
        var stagedReadout = Count(false);
        var stagedThings = Count(true);
        comp.Staged.ClearAndDestroyContents();
        context.Map.resourceCounter.UpdateResourceCounts();
        var goneReadout = Count(false);
        var goneThings = Count(true);
        context.Check($"a bill reading the readout counts them: {stagedReadout} staged, {goneReadout} without", stagedReadout == goneReadout + 2);
        context.Check($"a bill with a hit point limit, which counts things, counts them: {stagedThings} staged, {goneThings} without",
            stagedThings == goneThings + 2);

        comp.Stage(floor, 2);
        context.Map.resourceCounter.UpdateResourceCounts();
        readout = context.Map.resourceCounter.GetCount(components);
        comp.Eject();
        context.Check($"ejected loose, they leave the readout at once: {readout} staged, {context.Map.resourceCounter.GetCount(components)} ejected",
            context.Map.resourceCounter.GetCount(components) == readout - 2);

        return Task.CompletedTask;
    }

    // The inspect line counts each ingredient toward the batch: none yet, part of one kind, and with two part kinds the one
    // furthest along
    private static Task InspectProgress(
        ScenarioContext context
    )
    {
        var cloth = ThingDefOf.Cloth;
        var leather = Def("Leather_Plain");
        var bench = (Building_WorkTable)context.Build(Def("HandTailoringBench"), 0, 0);
        var comp = CompIngredientStaging.For(bench);
        FlaggedTribalwear(bench);
        var empty = comp.CompInspectStringExtra();
        context.Check($"with nothing staged, the line shows the bill and 0 of 60: {empty}", empty?.Contains("Make tribalwear") == true && empty.Contains("0/60"));

        comp.Stage(context.Place(cloth, 6, 6, stackCount: 40), 40);
        var some = comp.CompInspectStringExtra();
        context.Check($"40 cloth staged: {some}", some?.Contains($"40/60 {cloth.label}") == true);

        comp.Stage(context.Place(leather, -6, 6, stackCount: 50), 50);
        var two = comp.CompInspectStringExtra();
        context.Check($"40 cloth and 50 leather: the leather, further along: {two}", two?.Contains($"50/60 {leather.label}") == true);

        return Task.CompletedTask;
    }

    // Better Workbench Management's paste makes a new bill and copies settings with MirrorBills, and linked bills stay alike
    // through MirrorBillToLinkedBills; both go through MirrorBills, called here as its paste and links call it
    private static Task BwmPasteAndLinks(
        ScenarioContext context
    )
    {
        var storageType = AccessTools.TypeByName("ImprovedWorkbenches.ExtendedBillDataStorage");
        var storage = Find.World.components.FirstOrDefault(component => storageType.IsInstanceOfType(component));
        context.Check("Better Workbench Management's bill storage is on the world", storage != null);
        if (storage == null)
        {
            return Task.CompletedTask;
        }

        var bench = (Building_WorkTable)context.Build(Def("HandTailoringBench"), 0, 0);
        var recipe = RecipeFor(bench, "Apparel_TribalA");
        var source = AddBill(bench, recipe);
        BillStaging.SetFlagged(source, true);

        var pasted = AddBill(bench, recipe);
        AccessTools.Method(storageType, "MirrorBills").Invoke(storage, new object[] { source, pasted, false, true });
        context.Check("pasting a flagged bill flags the new bill", BillStaging.IsFlagged(pasted));

        var other = (Building_WorkTable)context.Build(Def("HandTailoringBench"), 0, -6);
        var linked = AddBill(other, recipe);
        AccessTools.Method(storageType, "LinkBills").Invoke(storage, new object[] { source, linked });
        AccessTools.Method(storageType, "MirrorBillToLinkedBills").Invoke(storage, new object[] { source });
        context.Check("a bill linked to a flagged bill is flagged", BillStaging.IsFlagged(linked));
        context.Check("and its bench stages for it", CompIngredientStaging.For(other).StagedFor == linked);

        BillStaging.SetFlagged(source, false);
        AccessTools.Method(storageType, "MirrorBillToLinkedBills").Invoke(storage, new object[] { source });
        context.Check("unflagging the source unflags the linked bill", !BillStaging.IsFlagged(linked));
        AccessTools.Method(storageType, "RemoveBillFromLinkSets").Invoke(storage, new object[] { linked });
        return Task.CompletedTask;
    }

    // I Clearly Have Enough's own count of spawned resources, for the build panel, keeps 2 staged components
    private static Task IcheBuildReadout(
        ScenarioContext context
    )
    {
        var components = ThingDefOf.ComponentIndustrial;
        var counterType = AccessTools.TypeByName("IClearlyHaveEnough.AllResourcesCounter_MapComponent");
        var counter = context.Map.components.FirstOrDefault(component => counterType.IsInstanceOfType(component));
        context.Check("I Clearly Have Enough's counter is on the map", counter != null);
        if (counter == null)
        {
            return Task.CompletedTask;
        }

        var update = AccessTools.Method(counterType, "UpdateResourceCounts");
        var getCount = AccessTools.Method(counterType, "GetCount");
        int Count()
        {
            update.Invoke(counter, null);
            return (int)getCount.Invoke(counter, new object[] { components });
        }

        var revolver = RevolverRecipe;
        var bench = RevolverBench(context);
        var comp = CompIngredientStaging.For(bench);
        BillStaging.SetFlagged(AddBill(bench, revolver), true);
        var floor = context.Place(components, 8, 8, stackCount: 5);
        var before = Count();
        comp.Stage(floor, 2);
        context.Check($"staged components still count: {before} before, {Count()} after", Count() == before);

        return Task.CompletedTask;
    }

    private static string Which(
        CompIngredientStaging comp,
        Bill a,
        Bill b,
        Bill c
    ) => comp.StagedFor == null ? "none" : comp.StagedFor == a ? "A" : comp.StagedFor == b ? "B" : comp.StagedFor == c ? "C" : "another";
}
