using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using HarmonyLib;
using Ordo.OutfitPlanner;
using RimWorld;
using UnityEngine;
using Verse;

namespace Ordo.BridgeTools.Scenarios;

// Defs are looked up by name rather than through DefOfs, which a def hot reload leaves pointing at the old defs, so the
// catalog suite can be run again after one.
// The catalog, clash rule and bills are the planner's logic; the window only draws them, which is checked by eye in a
// windowed profile. Outfits here are never added to the mod's settings, so the player's own outfits are untouched.
public static class ColonyRulesOutfitsScenarios
{
    // Suites: "setup" for defs, "catalog" for what's listed and what clashes, "bills" for the bills an outfit makes and
    // its status on the map, "plan" for protection, requirements, sharing and sorting, "mint" for the Dubs Mint Menus
    // export
    public static readonly List<Scenario> All = new()
    {
        new("setup_main_button", "setup outfits", MainButton),
        new("catalog_lists_craftable_apparel", "catalog outfits", ListsCraftable),
        new("catalog_clashes_follow_vanilla", "catalog outfits", ClashesFollowVanilla),
        new("catalog_grid_cells", "catalog outfits", GridCells),
        new("catalog_children_and_adults", "catalog outfits", ChildrenAndAdults),
        new("bills_mode_count_and_stuff", "bills outfits", ModeCountAndStuff),
        new("bills_add_to_bench_once", "bills outfits", AddToBenchOnce),
        new("bills_material_keeps_fixed_extras", "bills outfits", MaterialKeepsFixedExtras),
        new("bills_stage_switch_keeps_items", "bills outfits", StageSwitchKeepsItems),
        new("bills_default_counts", "bills outfits", DefaultCounts),
        new("bills_counting", "bills outfits", BillCounting),
        new("bills_update", "bills outfits", UpdateBills),
        new("bills_status", "bills outfits", BillStatus),
        new("plan_protection", "plan outfits", Protection),
        new("plan_requirements", "plan outfits", Requirements),
        new("plan_ideoligion", "plan outfits", Ideoligion, requiresMod: "Ludeon.RimWorld.Ideology"),
        new("plan_sharing", "plan outfits", Sharing),
        new("plan_sorting", "plan outfits", Sorting),
        new("plan_upgrading", "plan outfits", Upgrading),
        new("mint_export_rename_remove", "mint outfits", MintExport, requiresMod: "Dubwise.DubsMintMenus"),
    };

    private static ThingDef Def(
        string defName
    ) => DefDatabase<ThingDef>.GetNamed(defName);

    private static List<(string text, Color color)> CompareLines(
        MainTabWindow_OutfitPlanner dialog,
        Outfit outfit,
        ThingDef thing
    ) => (List<(string text, Color color)>)Traverse.Create(AccessTools.Method(typeof(MainTabWindow_OutfitPlanner), "Compare").Invoke(dialog, new object[] { outfit, thing }))
        .Field("lines").GetValue();

    private static float CompareScore(
        MainTabWindow_OutfitPlanner dialog,
        Outfit outfit,
        ThingDef thing
    ) => (float)Traverse.Create(AccessTools.Method(typeof(MainTabWindow_OutfitPlanner), "Compare").Invoke(dialog, new object[] { outfit, thing }))
        .Field("score").GetValue();

    private static Outfit OutfitOf(
        params string[] things
    ) => new()
    {
        name = "OutfitPlanner scenario",
        items = things.Select(t => OutfitItem.For(Def(t))).ToList(),
    };

    private static Task MainButton(
        ScenarioContext context
    )
    {
        var def = DefDatabase<MainButtonDef>.GetNamedSilentFail("Ordo_OutfitPlanner");
        context.Check("the Ordo_OutfitPlanner main button loaded", def != null);
        context.Check($"it opens the planner as a main tab: {def?.tabWindowClass?.Name}", def?.tabWindowClass == typeof(MainTabWindow_OutfitPlanner));
        context.Check("the settings loaded", OutfitPlannerMod.Settings != null);
        return Task.CompletedTask;
    }

    private static Task ListsCraftable(
        ScenarioContext context
    )
    {
        var all = ApparelCatalog.Craftable(forChildren: false, includeUnresearched: true);
        context.Check($"a T-shirt is listed ({all.Count} in all)", all.Contains(Def("Apparel_BasicShirt")));
        context.Check("so is a belt item: the shield belt", all.Contains(Def("Apparel_ShieldBelt")));
        context.Check("nothing listed lacks a recipe", all.All(t => ApparelCatalog.RecipesFor(t).Count > 0));
        context.Check("the list is sorted by label", all.Select(t => t.label).SequenceEqual(all.Select(t => t.label).OrderBy(l => l)));

        var researched = ApparelCatalog.Craftable(forChildren: false, includeUnresearched: false);
        context.Check($"researched-only lists fewer or the same: {researched.Count} of {all.Count}",
            researched.Count <= all.Count && researched.All(ApparelCatalog.Researched));
        context.Check("the T-shirt's default recipe makes it", ApparelCatalog.Produces(ApparelCatalog.DefaultRecipe(Def("Apparel_BasicShirt"))) == Def("Apparel_BasicShirt"));
        return Task.CompletedTask;
    }

    private static Task ClashesFollowVanilla(
        ScenarioContext context
    )
    {
        var outfit = OutfitOf("Apparel_BasicShirt", "Apparel_CowboyHat");
        context.Check("a T-shirt and cowboy hat can be worn together", ApparelCatalog.ClashesWith(outfit, Def("Apparel_CowboyHat")).Count == 0
            && ApparelCatalog.ClashesWith(outfit, Def("Apparel_BasicShirt")).Count == 0);

        var bowler = ApparelCatalog.ClashesWith(outfit, Def("Apparel_BowlerHat"));
        context.Check($"a bowler hat clashes only with the cowboy hat: {bowler.Select(i => i.thingDef).ToCommaList()}",
            bowler.Count == 1 && bowler[0].thingDef == "Apparel_CowboyHat");

        var buttonDown = ApparelCatalog.ClashesWith(outfit, Def("Apparel_CollarShirt"));
        context.Check($"a button-down shirt clashes with the T-shirt: {buttonDown.Select(i => i.thingDef).ToCommaList()}",
            buttonDown.Count == 1 && buttonDown[0].thingDef == "Apparel_BasicShirt");

        context.Check("a duster, on the shell layer, clashes with neither", ApparelCatalog.ClashesWith(outfit, Def("Apparel_Duster")).Count == 0);
        context.Check("a shield belt clashes with neither", ApparelCatalog.ClashesWith(outfit, Def("Apparel_ShieldBelt")).Count == 0);

        var human = ApparelCatalog.Body;
        var pairs = new[] { ("Apparel_BasicShirt", "Apparel_CollarShirt"), ("Apparel_Duster", "Apparel_Parka"), ("Apparel_Pants", "Apparel_BasicShirt") };
        foreach (var (a, b) in pairs)
        {
            context.Check($"{a} and {b} clash as vanilla says", ApparelCatalog.Clash(Def(a), Def(b)) == !ApparelUtility.CanWearTogether(Def(a), Def(b), human));
        }

        return Task.CompletedTask;
    }

    private static Task GridCells(
        ScenarioContext context
    )
    {
        var listed = ApparelCatalog.Craftable(forChildren: false, includeUnresearched: true);
        var layers = ApparelCatalog.Layers(listed);
        var groups = ApparelCatalog.Groups(listed);
        context.Check($"the columns run from skin outwards: {layers.Select(l => l.defName).ToCommaList()}",
            layers.First() == DefDatabase<ApparelLayerDef>.GetNamed("OnSkin") && layers.Contains(DefDatabase<ApparelLayerDef>.GetNamed("Belt")));
        context.Check($"the rows start at the head: {groups.Select(g => g.defName).ToCommaList()}",
            groups.First() == DefDatabase<BodyPartGroupDef>.GetNamed("UpperHead") && groups.Contains(DefDatabase<BodyPartGroupDef>.GetNamed("Torso")));
        context.Check("no row is a group no apparel names, such as MiddleFingers", groups.All(g => g.defName != "MiddleFingers"));

        var shirt = Def("Apparel_BasicShirt");
        context.Check("a T-shirt fills torso, skin", ApparelCatalog.Covers(shirt, DefDatabase<BodyPartGroupDef>.GetNamed("Torso"), DefDatabase<ApparelLayerDef>.GetNamed("OnSkin")));
        context.Check("but not torso, shell", !ApparelCatalog.Covers(shirt, DefDatabase<BodyPartGroupDef>.GetNamed("Torso"), DefDatabase<ApparelLayerDef>.GetNamed("Shell")));
        context.Check("a cowboy hat fills upper head, overhead", ApparelCatalog.Covers(Def("Apparel_CowboyHat"), DefDatabase<BodyPartGroupDef>.GetNamed("UpperHead"), DefDatabase<ApparelLayerDef>.GetNamed("Overhead")));
        return Task.CompletedTask;
    }

    private static Task ChildrenAndAdults(
        ScenarioContext context
    )
    {
        var adults = ApparelCatalog.Craftable(forChildren: false, includeUnresearched: true);
        context.Check("everything listed for adults fits adults", adults.All(t => ApparelCatalog.FitsStage(t, forChildren: false)));
        if (ModsConfig.BiotechActive)
        {
            var children = ApparelCatalog.Craftable(forChildren: true, includeUnresearched: true);
            context.Check($"with Biotech, children get a list of their own ({children.Count})", children.Count > 0
                && children.All(t => ApparelCatalog.FitsStage(t, forChildren: true)));
        }

        return Task.CompletedTask;
    }

    private static Task ModeCountAndStuff(
        ScenarioContext context
    )
    {
        var item = OutfitItem.For(Def("Apparel_BasicShirt"));
        var everybodyGetsOne = DefDatabase<BillRepeatModeDef>.GetNamedSilentFail("TD_PersonCount");
        context.Check($"a new item's mode is one per person when Everybody Gets One is loaded, else do until X: {item.RepeatMode.defName}",
            item.RepeatMode == (everybodyGetsOne ?? BillRepeatModeDefOf.TargetCount));

        item.repeatModeDef = BillRepeatModeDefOf.TargetCount.defName;
        item.count = 7;
        item.stuffDef = "Cloth";
        var bill = OutfitBills.Make(item);
        context.Check("it makes a production bill for its recipe", bill != null && bill.recipe == item.Recipe);
        context.Check($"until X keeps X in targetCount: {bill?.targetCount}", bill?.repeatMode == BillRepeatModeDefOf.TargetCount && bill.targetCount == 7);
        context.Check("the bill takes cloth", bill?.ingredientFilter.Allows(Def("Cloth")) == true);
        context.Check("and no other fabric", bill?.ingredientFilter.Allows(Def("Synthread")) == false);

        item.repeatModeDef = BillRepeatModeDefOf.RepeatCount.defName;
        item.count = 3;
        item.stuffDef = null;
        bill = OutfitBills.Make(item);
        context.Check($"do X times keeps X in repeatCount: {bill?.repeatCount}", bill?.repeatMode == BillRepeatModeDefOf.RepeatCount && bill.repeatCount == 3);
        context.Check("with any material, other fabrics are allowed", bill?.ingredientFilter.Allows(Def("Synthread")) == true);

        if (everybodyGetsOne != null)
        {
            item.repeatModeDef = everybodyGetsOne.defName;
            item.count = 2;
            bill = OutfitBills.Make(item);
            context.Check($"one per person (+ X) keeps X in targetCount: {bill?.targetCount}", bill?.repeatMode == everybodyGetsOne && bill.targetCount == 2);
        }

        return Task.CompletedTask;
    }

    private static Task AddToBenchOnce(
        ScenarioContext context
    )
    {
        var bench = (Building_WorkTable)context.Place(Def("HandTailoringBench"), 0, 0, Def("WoodLog"));
        var outfit = OutfitOf("Apparel_BasicShirt", "Apparel_Pants", "Apparel_ShieldBelt");
        foreach (var item in outfit.items.Where(i => i.Recipe != null && !bench.def.AllRecipes.Contains(i.Recipe)))
        {
            item.recipeDef = ApparelCatalog.RecipesFor(item.Thing).FirstOrDefault(r => bench.def.AllRecipes.Contains(r))?.defName ?? item.recipeDef;
        }

        var missing = OutfitBills.MissingAt(outfit, bench);
        context.Check($"the hand tailoring bench can make the shirt and trousers, not the shield belt: {missing.Select(i => i.thingDef).ToCommaList()}",
            missing.Count == 2 && missing.All(i => i.thingDef != "Apparel_ShieldBelt"));
        context.Check("adding gives it two bills", OutfitBills.AddTo(outfit, bench) == 2 && bench.BillStack.Count == 2);
        context.Check("adding again adds nothing", OutfitBills.AddTo(outfit, bench) == 0 && bench.BillStack.Count == 2);
        return Task.CompletedTask;
    }

    // A made-up recipe for a T-shirt: its material from cloth, synthread or steel, plus 10 steel on top
    private static RecipeDef ShirtWithSteelExtra()
    {
        var cloth = Def("Cloth");
        var synthread = Def("Synthread");
        var steel = Def("Steel");
        var material = new IngredientCount();
        material.filter.SetAllow(cloth, true);
        material.filter.SetAllow(synthread, true);
        material.filter.SetAllow(steel, true);
        material.SetBaseCount(40f);
        var extra = new IngredientCount();
        extra.filter.SetAllow(steel, true);
        extra.SetBaseCount(10f);

        var all = new ThingFilter();
        all.SetAllow(cloth, true);
        all.SetAllow(synthread, true);
        all.SetAllow(steel, true);
        var defaults = new ThingFilter();
        defaults.CopyAllowancesFrom(all);
        return new RecipeDef
        {
            defName = "OutfitPlannerScenario_ShirtWithSteel",
            label = "make scenario shirt",
            ingredients = new List<IngredientCount> { material, extra },
            fixedIngredientFilter = all,
            defaultIngredientFilter = defaults,
            products = new List<ThingDefCountClass> { new(Def("Apparel_BasicShirt"), 1) },
        };
    }

    private static Task MaterialKeepsFixedExtras(
        ScenarioContext context
    )
    {
        var item = OutfitItem.For(Def("Apparel_BasicShirt"));
        item.stuffDef = "Cloth";
        var bill = OutfitBills.Make(item, ShirtWithSteelExtra());
        context.Check("the bill is made", bill != null);
        context.Check("it takes cloth", bill?.ingredientFilter.Allows(Def("Cloth")) == true);
        context.Check("not synthread, the other material", bill?.ingredientFilter.Allows(Def("Synthread")) == false);
        context.Check("and still takes steel, which the recipe needs on top", bill?.ingredientFilter.Allows(Def("Steel")) == true);
        return Task.CompletedTask;
    }

    private static Task StageSwitchKeepsItems(
        ScenarioContext context
    )
    {
        var outfit = OutfitOf("Apparel_BasicShirt", "Apparel_Pants", "Apparel_Duster", "Apparel_CowboyHat", "Apparel_FlakVest");
        var all = outfit.items.Count;
        var adultsOnly = outfit.items.Where(i => !ApparelCatalog.FitsStage(i.Thing, forChildren: true)).ToList();
        outfit.forChildren = true;
        context.Check($"some of these are for adults only: {adultsOnly.Count}", adultsOnly.Count > 0);
        context.Check($"switching to children keeps every item: {outfit.items.Count}", outfit.items.Count == all);
        context.Check($"but leaves the adult-only ones out of the bills: {adultsOnly.Select(i => i.thingDef).ToCommaList()}",
            outfit.UsableItems.All(i => !adultsOnly.Contains(i)) && OutfitBills.MakeAll(outfit).Count == all - adultsOnly.Count);
        context.Check("they say why", adultsOnly.All(i => i.Problem(outfit) == OutfitItem.WrongStage));
        outfit.forChildren = false;
        context.Check("switching back brings them back", outfit.UsableItems.Count() == all && OutfitBills.MakeAll(outfit).Count == all);

        var missing = new OutfitItem { thingDef = "OutfitPlannerScenario_NoSuchApparel" };
        outfit.items.Add(missing);
        context.Check("an item whose apparel is gone is kept but not used", missing.Problem(outfit) == OutfitItem.Missing && outfit.UsableItems.Count() == all);
        return Task.CompletedTask;
    }

    private static Task DefaultCounts(
        ScenarioContext context
    )
    {
        context.Check("do until X starts at 1", OutfitItem.DefaultCount(BillRepeatModeDefOf.TargetCount) == 1);
        foreach (var name in new[] { "TD_PersonCount", "TD_ColonistCount", "TD_SlaveCount", "Ordo_OnePerAdult" })
        {
            if (DefDatabase<BillRepeatModeDef>.GetNamedSilentFail(name) is { } mode)
            {
                context.Check($"{name} starts at 0", OutfitItem.DefaultCount(mode) == 0);
            }
        }

        context.Check("nothing listed is for another body: every piece covers part of a human",
            ApparelCatalog.Craftable(forChildren: false, includeUnresearched: true).All(t => ApparelCatalog.Interfering(t).Length > 0));
        return Task.CompletedTask;
    }

    private static Task MintExport(
        ScenarioContext context
    )
    {
        var outfit = OutfitOf("Apparel_BasicShirt", "Apparel_Pants");
        outfit.name = "OutfitPlanner scenario " + Rand.Int;
        var other = OutfitOf("Apparel_Duster");
        other.name = outfit.name + " other";
        var renamed = outfit.name + " renamed";
        try
        {
            context.Check("the outfit has no template yet", !MintMenus.HasTemplate(outfit.name));
            context.Check("exporting writes both bills", MintMenus.Export(outfit) == 2);
            context.Check("now it has one", MintMenus.HasTemplate(outfit.name));
            context.Check("another outfit exports too", MintMenus.Export(other) == 1);

            outfit.items.Add(OutfitItem.For(Def("Apparel_CowboyHat")));
            context.Check("exporting again writes three", MintMenus.Export(outfit) == 3);
            context.Check("and replaces the old template rather than adding one", MintTools.TemplateCount(outfit.name) == 1);
            context.Check($"the template's bench is the one making most items: {MintTools.TemplateBench(outfit.name)}",
                MintTools.TemplateBench(outfit.name) == OutfitBills.MainBench(outfit)?.defName);
            context.Check("no two bills in Mint's templates share a load ID", MintTools.LoadIdsUnique());

            MintMenus.RenameTemplate(outfit.name, renamed);
            context.Check("renaming moves the template to the new name",
                !MintMenus.HasTemplate(outfit.name) && MintMenus.HasTemplate(renamed) && MintTools.TemplateCount(renamed) == 1);

            MintMenus.RemoveTemplate(renamed);
            context.Check("removing it leaves the other outfit's", !MintMenus.HasTemplate(renamed) && MintMenus.HasTemplate(other.name));
        }
        finally
        {
            MintTools.RemoveTemplate(outfit.name);
            MintTools.RemoveTemplate(renamed);
            MintTools.RemoveTemplate(other.name);
        }

        context.Check("the scenario's templates are gone afterwards", !MintMenus.HasTemplate(outfit.name) && !MintMenus.HasTemplate(other.name));
        return Task.CompletedTask;
    }

    private static Task BillCounting(
        ScenarioContext context
    )
    {
        var item = OutfitItem.For(Def("Apparel_BasicShirt"));
        var bill = OutfitBills.Make(item);
        context.Check("a new item's bill counts worn shirts", bill?.includeEquipped == true);
        context.Check($"and only from 50% hit points: {bill?.hpRange}", bill != null && Mathf.Approximately(bill.hpRange.min, 0.5f));
        context.Check("with any material, it counts shirts of every material", bill?.limitToAllowedStuff == false);

        item.stuffDef = "Cloth";
        item.minQuality = QualityCategory.Good;
        item.minHp = 0.8f;
        item.countWorn = false;
        bill = OutfitBills.Make(item);
        context.Check("with cloth chosen, it counts only cloth shirts", bill?.limitToAllowedStuff == true);
        context.Check($"its quality starts at good: {bill?.qualityRange}", bill?.qualityRange.min == QualityCategory.Good);
        context.Check($"it counts from 80%: {bill?.hpRange}", bill != null && Mathf.Approximately(bill.hpRange.min, 0.8f));
        context.Check("and not worn shirts when told not to", bill?.includeEquipped == false);
        return Task.CompletedTask;
    }

    private static Task UpdateBills(
        ScenarioContext context
    )
    {
        var bench = (Building_WorkTable)context.Place(Def("HandTailoringBench"), 0, 0, Def("WoodLog"));
        var outfit = OutfitOf("Apparel_BasicShirt", "Apparel_Pants");
        foreach (var item in outfit.items)
        {
            item.recipeDef = ApparelCatalog.RecipesFor(item.Thing).First(r => bench.def.AllRecipes.Contains(r)).defName;
        }

        context.Check("two bills added", OutfitBills.AddTo(outfit, bench) == 2);
        context.Check($"the outfit remembers their recipes: {outfit.billRecipes.ToCommaList()}", outfit.billRecipes.Count == 2);

        var shirt = outfit.items[0];
        shirt.repeatModeDef = BillRepeatModeDefOf.TargetCount.defName;
        shirt.count = 9;
        var pants = outfit.items[1];
        outfit.items.Remove(pants);
        var all = new List<Outfit> { outfit };
        var (update, remove) = OutfitBills.PlanUpdate(outfit, all, context.Map);
        context.Check($"updating would set the shirt's bill: {update.Count}", update.Count == 1 && update[0].item == shirt);
        context.Check($"and delete the pants' bill: {remove.Count}", remove.Count == 1 && remove[0].bill.recipe.defName == pants.recipeDef);

        var other = OutfitOf("Apparel_Pants");
        other.items[0].recipeDef = pants.recipeDef;
        all.Add(other);
        context.Check("but not when another outfit still has the pants", OutfitBills.PlanUpdate(outfit, all, context.Map).remove.Count == 0);
        all.Remove(other);

        OutfitBills.Update(outfit, update, remove);
        var bill = bench.BillStack.Bills.OfType<Bill_Production>().FirstOrDefault();
        context.Check("one bill is left", bench.BillStack.Count == 1);
        context.Check($"set to do until 9: {bill?.repeatMode?.defName} {bill?.targetCount}", bill?.repeatMode == BillRepeatModeDefOf.TargetCount && bill.targetCount == 9);
        context.Check("the outfit now remembers only the shirt", outfit.billRecipes.Count == 1);
        return Task.CompletedTask;
    }

    private static Task BillStatus(
        ScenarioContext context
    )
    {
        var shirt = Def("Apparel_BasicShirt");
        var outfit = OutfitOf("Apparel_BasicShirt");
        var recipe = outfit.items[0].Recipe;
        var before = OutfitStatus.Now;
        var hadBills = before.BillsFor(recipe).Count;
        var had = before.Have(shirt);

        var bench = (Building_WorkTable)context.Place(Def("HandTailoringBench"), 0, 0, Def("WoodLog"));
        outfit.items[0].recipeDef = ApparelCatalog.RecipesFor(shirt).First(r => bench.def.AllRecipes.Contains(r)).defName;
        OutfitBills.AddTo(outfit, bench);
        context.Place(shirt, 2, 0, Def("Cloth"));

        // The status is rebuilt at most once a second; a new one for the test
        var status = OutfitStatus.Fresh(context.Map);
        context.Check($"it sees the new bill: {status.BillsFor(outfit.items[0].Recipe).Count} (had {hadBills})", status.BillsFor(outfit.items[0].Recipe).Count >= 1);
        context.Check($"and says so: {status.BillText(outfit.items[0].Recipe).text}", status.BillText(outfit.items[0].Recipe).text != "Ordo.OutfitPlanner.NoBill".Translate());
        context.Check($"it counts the placed shirt: {status.Have(shirt)} (had {had})", status.Have(shirt) == had + 1);
        return Task.CompletedTask;
    }

    private static Task Protection(
        ScenarioContext context
    )
    {
        context.Check($"no armor stops nothing: {OutfitProtection.DamageFactor(0f)}", Mathf.Approximately(OutfitProtection.DamageFactor(0f), 1f));
        context.Check($"armor 1 lets a quarter through: {OutfitProtection.DamageFactor(1f)}", Mathf.Approximately(OutfitProtection.DamageFactor(1f), 0.25f));
        context.Check($"armor 2 stops everything: {OutfitProtection.DamageFactor(2f)}", Mathf.Approximately(OutfitProtection.DamageFactor(2f), 0f));

        var torso = DefDatabase<BodyPartGroupDef>.GetNamed("Torso");
        var sharp = StatDefOf.ArmorRating_Sharp;
        var shirtOnly = OutfitOf("Apparel_BasicShirt");
        var withVest = OutfitOf("Apparel_BasicShirt", "Apparel_FlakVest");
        var bare = OutfitProtection.Stopped(OutfitProtection.Covering(shirtOnly, torso), sharp);
        var vested = OutfitProtection.Stopped(OutfitProtection.Covering(withVest, torso), sharp);
        context.Check($"a flak vest stops more sharp damage on the torso: {bare:P0} to {vested:P0}", vested > bare);

        var good = OutfitOf("Apparel_FlakVest");
        good.items[0].minQuality = QualityCategory.Legendary;
        context.Check("at legendary quality it stops more still",
            OutfitProtection.Stopped(OutfitProtection.Covering(good, torso), sharp) > OutfitProtection.Stopped(OutfitProtection.Covering(OutfitOf("Apparel_FlakVest"), torso), sharp));
        return Task.CompletedTask;
    }

    private static Task Requirements(
        ScenarioContext context
    )
    {
        var requirement = new ApparelRequirement
        {
            bodyPartGroupsMatchAny = new List<BodyPartGroupDef> { DefDatabase<BodyPartGroupDef>.GetNamed("UpperHead") },
            requiredDefs = new List<ThingDef> { Def("Apparel_CowboyHat") },
        };
        context.Check("a cowboy hat meets a cowboy hat requirement", OutfitRequirements.Met(requirement, new[] { Def("Apparel_BasicShirt"), Def("Apparel_CowboyHat") }));
        context.Check("a bowler hat doesn't", !OutfitRequirements.Met(requirement, new[] { Def("Apparel_BowlerHat") }));

        var outfit = OutfitOf("Apparel_BasicShirt");
        context.Check("with nothing to check for, nothing is missing", OutfitRequirements.Missing(outfit).Count == 0);
        outfit.requirementFor = "title:OutfitPlannerScenario_NoSuchTitle";
        context.Check("a title this game doesn't have asks for nothing", OutfitRequirements.Missing(outfit).Count == 0);

        if (ModsConfig.RoyaltyActive && DefDatabase<RoyalTitleDef>.AllDefs.FirstOrDefault(t => !t.requiredApparel.NullOrEmpty()) is { } title)
        {
            outfit.requirementFor = "title:" + title.defName;
            context.Check($"a T-shirt alone doesn't meet {title.label}'s requirements", OutfitRequirements.Missing(outfit).Count > 0);
        }

        return Task.CompletedTask;
    }

    // An ideoligion of its own, not added to the world or the player's faction, with the precepts under test
    private static Ideo ScenarioIdeo(
        params string[] precepts
    )
    {
        var ideo = IdeoGenerator.MakeIdeo(DefDatabase<IdeoFoundationDef>.AllDefs.First());
        ideo.name = "Scenario ideo";
        foreach (var name in precepts)
        {
            ideo.AddPrecept(PreceptMaker.MakePrecept(DefDatabase<PreceptDef>.GetNamed(name)));
        }

        return ideo;
    }

    private static Task Ideoligion(
        ScenarioContext context
    )
    {
        var pants = new[] { ScenarioIdeo("Nudity_Male_UncoveredGroinDisapproved") };
        var shirt = OutfitOf("Apparel_BasicShirt");
        var disliked = OutfitIdeology.Disliked(shirt, pants);
        context.Check($"a shirt alone goes against men's 'pants' precept: {disliked.FirstOrDefault()}", disliked.Count == 1);
        context.Check("both of its thoughts (own and social) make one line", disliked.Count < 2);
        context.Check("with pants it doesn't", OutfitIdeology.Disliked(OutfitOf("Apparel_BasicShirt", "Apparel_Pants"), pants).Count == 0);

        var female = DefDatabase<ThingDef>.AllDefs.FirstOrDefault(t => t.IsApparel && t.apparel.gender == Gender.Female
            && !t.apparel.bodyPartGroups.Any(g => g.defName == "Legs") && ApparelCatalog.RecipesFor(t).Count > 0);
        if (female != null)
        {
            context.Check($"an outfit for women ({female.label}) isn't held to men's precept",
                OutfitIdeology.Disliked(OutfitOf(female.defName), pants).Count == 0);
        }

        var nude = new[] { ScenarioIdeo("Nudity_Male_Mandatory") };
        var naked = OutfitIdeology.Disliked(shirt, nude);
        context.Check($"'fully nude' dislikes a shirt, in safe temperatures: {naked.FirstOrDefault()}", naked.Count == 1);
        context.Check("but not a shield belt alone", OutfitIdeology.Disliked(OutfitOf("Apparel_ShieldBelt"), nude).Count == 0);

        var all = new[] { ScenarioIdeo("Nudity_Male_UncoveredGroinChestHairOrFaceDisapproved") };
        context.Check("'everything covered' dislikes a shirt and pants without a hat",
            OutfitIdeology.Disliked(OutfitOf("Apparel_BasicShirt", "Apparel_Pants"), all).Count == 1);
        context.Check("so does it with a cowboy hat, which leaves the eyes uncovered",
            OutfitIdeology.Disliked(OutfitOf("Apparel_BasicShirt", "Apparel_Pants", "Apparel_CowboyHat"), all).Count == 1);
        var fullHead = ApparelCatalog.Craftable(forChildren: false, includeUnresearched: true)
            .FirstOrDefault(t => t.apparel.bodyPartGroups.Any(g => g.defName == "FullHead"));
        context.Check($"but not with a piece over the full head: {fullHead?.label}", fullHead != null
            && OutfitIdeology.Disliked(OutfitOf("Apparel_BasicShirt", "Apparel_Pants", fullHead.defName), all).Count == 0);

        var leather = new[] { ScenarioIdeo("Cannibalism_Horrible") };
        var duster = OutfitOf("Apparel_Duster");
        context.Check("a duster of any material isn't counted as human leather", OutfitIdeology.Disliked(duster, leather).Count == 0);
        duster.items[0].stuffDef = "Leather_Human";
        var humanLeather = OutfitIdeology.Disliked(duster, leather);
        context.Check($"one of human leather is: {humanLeather.FirstOrDefault()}",
            humanLeather.Count == 1 && humanLeather[0].Contains(Def("Apparel_Duster").label));

        var desiring = ScenarioIdeo("ApparelDesired_Soft_Subordinate");
        var precept = desiring.PreceptsListForReading.OfType<Precept_Apparel>().First();
        precept.apparelDef = Def("Apparel_CowboyHat");
        var without = OutfitIdeology.Desired(shirt, new[] { desiring });
        context.Check($"the desired hat is named: {without.FirstOrDefault()}", without.Count == 1 && without[0].IndexOf(precept.apparelDef.label, System.StringComparison.OrdinalIgnoreCase) >= 0 && !without[0].Contains("✓"));
        var with = OutfitIdeology.Desired(OutfitOf("Apparel_BasicShirt", "Apparel_CowboyHat"), new[] { desiring });
        context.Check($"and marked when the outfit has it: {with.FirstOrDefault()}", with.Count == 1 && with[0].Contains("✓"));
        return Task.CompletedTask;
    }

    private static Task Sharing(
        ScenarioContext context
    )
    {
        var outfit = OutfitOf("Apparel_BasicShirt", "Apparel_Duster");
        outfit.name = "Share | me; please";
        outfit.items[0].stuffDef = "Cloth";
        outfit.items[0].minQuality = QualityCategory.Excellent;
        outfit.items[1].minHp = 0.7f;
        outfit.items[1].countWorn = false;
        var text = OutfitSharing.Export(new[] { outfit }) + ";OutfitPlannerScenario_NoSuchApparel,,,,1,2,0.5,1";
        context.Check("it's one line", !text.Contains("\n"));
        context.Check("it reads back", OutfitSharing.TryParse(text, out var outfits, out var skipped) && outfits.Count == 1);
        var back = outfits.FirstOrDefault();
        context.Check($"the name loses only the separators: {back?.name}", back?.name == "Share  me please");
        context.Check($"the unknown apparel is skipped: {skipped}", skipped == 1 && back?.items.Count == 2);
        context.Check("the settings come back",
            back != null && back.items[0].stuffDef == "Cloth" && back.items[0].minQuality == QualityCategory.Excellent
            && Mathf.Approximately(back.items[1].minHp, 0.7f) && !back.items[1].countWorn && back.items[1].repeatModeDef == outfit.items[1].repeatModeDef);
        context.Check("other text isn't outfits", !OutfitSharing.TryParse("hello", out _, out _));
        return Task.CompletedTask;
    }

    private static Task Sorting(
        ScenarioContext context
    )
    {
        var all = ApparelCatalog.Craftable(forChildren: false, includeUnresearched: true);
        var bySharp = CatalogSorting.Sorted(all, CatalogSort.Sharp);
        context.Check($"sorted by sharp armor, best first: {bySharp.First().defName}",
            bySharp.Zip(bySharp.Skip(1), (a, b) => CatalogSorting.Value(a, CatalogSort.Sharp) >= CatalogSorting.Value(b, CatalogSort.Sharp)).All(x => x));
        var byWork = CatalogSorting.Sorted(all, CatalogSort.Work);
        context.Check("by work, least first",
            byWork.Zip(byWork.Skip(1), (a, b) => CatalogSorting.Value(a, CatalogSort.Work) <= CatalogSorting.Value(b, CatalogSort.Work)).All(x => x));
        context.Check("a T-shirt is for anyone", CatalogSorting.GenderLabel(Def("Apparel_BasicShirt")) == null);
        return Task.CompletedTask;
    }

    // Upgrading an item and the axis filters. The window's own logic, reached on a window that's never opened.
    private static Task Upgrading(
        ScenarioContext context
    )
    {
        var upperHead = DefDatabase<BodyPartGroupDef>.GetNamed("UpperHead");
        var arms = DefDatabase<BodyPartGroupDef>.GetNamed("Arms");
        var onSkin = DefDatabase<ApparelLayerDef>.GetNamed("OnSkin");
        context.Check("a row alone lists what covers it on any layer: the cowboy hat covers the upper head, a T-shirt doesn't",
            ApparelCatalog.Covers(Def("Apparel_CowboyHat"), upperHead, null) && !ApparelCatalog.Covers(Def("Apparel_BasicShirt"), upperHead, null));
        context.Check("a column alone lists what goes on it: a T-shirt is on skin, the cowboy hat isn't",
            ApparelCatalog.Covers(Def("Apparel_BasicShirt"), null, onSkin) && !ApparelCatalog.Covers(Def("Apparel_CowboyHat"), null, onSkin));
        var layers = ApparelCatalog.Layers(ApparelCatalog.Craftable(false, true));
        context.Check("layer columns have different labels", layers.Select(l => ApparelCatalog.LayerLabel(l, layers)).Distinct().Count() == layers.Count);

        var settings = OutfitPlannerMod.Settings;
        var (sort, sortStat) = (settings.sort, settings.sortStat);
        try
        {
            var dialog = new MainTabWindow_OutfitPlanner();
            var outfit = OutfitOf("Apparel_CowboyHat", "Apparel_BasicShirt", "Apparel_Pants");
            var shirt = outfit.items[1];
            shirt.stuffDef = "Synthread";
            shirt.minQuality = QualityCategory.Good;
            shirt.count = 3;
            Traverse.Create(dialog).Field("replacing").SetValue(shirt);

            settings.sort = CatalogSort.Name;
            var compare = CompareLines(dialog, outfit, Def("Apparel_CollarShirt"));
            context.Check($"the button-down shirt, against the T-shirt, covers the arms too: {string.Join(", ", compare.Select(p => p.text))}",
                compare.Any(p => p.text.StartsWith("Ordo.OutfitPlanner.AlsoCovers".Translate("").ToString().Trim()) && p.text.Contains(arms.label)));

            // Worn stats count too: something that changes one, against the T-shirt, which changes none
            var worn = ApparelCatalog.Craftable(false, true).FirstOrDefault(t => t.equippedStatOffsets?.Any(m => m.value != 0f) == true);
            if (worn != null)
            {
                var stat = worn.equippedStatOffsets.First(m => m.value != 0f).stat;
                var lines = CompareLines(dialog, outfit, worn);
                context.Check($"{worn.defName}, against the T-shirt, shows its {stat.label}, one difference to a line: {string.Join(" / ", lines.Select(p => p.text))}",
                    lines.Any(p => p.text.StartsWith(stat.label + " ")));
            }

            // Replacing more than one: tribal wear takes the T-shirt's and the pants' place, and its insulation is against both
            var tribal = Def("Apparel_TribalA");
            var tribalLines = CompareLines(dialog, outfit, tribal);
            var synthread = DefDatabase<ThingDef>.GetNamed("Synthread");
            var tribalStuff = GenStuff.AllowedStuffsFor(tribal).Contains(synthread) ? synthread : GenStuff.DefaultStuffFor(tribal);
            var pants = outfit.items[2];
            var expected = CatalogSorting.Value(tribal, CatalogSort.InsulationCold, tribalStuff, QualityCategory.Good)
                - CatalogSorting.Value(shirt.Thing, CatalogSort.InsulationCold, shirt.StatStuff, shirt.minQuality)
                - CatalogSorting.Value(pants.Thing, CatalogSort.InsulationCold, pants.StatStuff, pants.minQuality);
            var coldLine = CatalogSorting.ShortLabel(CatalogSort.InsulationCold) + " " + CatalogSorting.ValueToString(CatalogSort.InsulationCold, expected, true);
            context.Check($"tribal wear, against the T-shirt and pants together: {string.Join(" / ", tribalLines.Select(p => p.text))}",
                tribalLines.Any(p => p.text.Contains(pants.Thing.label) && p.color == ColorLibrary.Gold)
                && (Mathf.Abs(expected) < 0.001f || tribalLines.Any(p => p.text == coldLine)));

            // A piece on another layer that covers the same parts: a flak vest doesn't clash with the T-shirt but is
            // listed after what does, and picking it would take the T-shirt out. Ranked by sharp, it beats it.
            var vest = Def("Apparel_FlakVest");
            context.Check("a flak vest, on the middle layer, covers the T-shirt's parts without clashing with it",
                !ApparelCatalog.Clash(vest, shirt.Thing) && (bool)AccessTools.Method(typeof(MainTabWindow_OutfitPlanner), "SameParts").Invoke(null, new object[] { vest, shirt.Thing }));
            var removed = (List<OutfitItem>)AccessTools.Method(typeof(MainTabWindow_OutfitPlanner), "Removed").Invoke(dialog, new object[] { outfit, vest });
            context.Check("picking it while upgrading the T-shirt would take the T-shirt out", removed.Contains(shirt));
            settings.sort = CatalogSort.Sharp;
            var vestScore = CompareScore(dialog, outfit, vest);
            var vestLines = CompareLines(dialog, outfit, vest);
            context.Check($"sorted by sharp, its score is the gain in sharp damage stopped ({vestScore:F3}): {string.Join(" / ", vestLines.Select(p => p.text))}",
                vestScore > 0f && vestLines.First().color != ColorLibrary.RedReadable);
            context.Check("it says what it costs beyond the T-shirt", vestLines.Any(p => p.text.StartsWith("Ordo.OutfitPlanner.CostChange".Translate("").ToString().Trim())));
            settings.sort = CatalogSort.Name;

            // What no stat shows: a shield belt in place of the T-shirt stops its wearer shooting
            var beltLines = CompareLines(dialog, outfit, Def("Apparel_ShieldBelt"));
            context.Check($"a shield belt says it stops its wearer shooting: {string.Join(" / ", beltLines.Select(p => p.text))}",
                beltLines.Any(p => p.text == "Ordo.OutfitPlanner.BlocksShooting".Translate()));

            // Research still needed, for some piece that isn't researched yet
            var unresearched = ApparelCatalog.Craftable(false, true).FirstOrDefault(t => !ApparelCatalog.Researched(t));
            if (unresearched != null)
            {
                var researchLines = CompareLines(dialog, outfit, unresearched);
                context.Check($"{unresearched.defName}, not researched, names the research: {string.Join(" / ", researchLines.Select(p => p.text))}",
                    researchLines.Any(p => p.text.StartsWith("Ordo.OutfitPlanner.NeedsResearch".Translate("").ToString().Trim())));
            }

            // Comparing at a chosen quality and material
            var compareAt = Traverse.Create(typeof(MainTabWindow_OutfitPlanner));
            var devilstrand = DefDatabase<ThingDef>.GetNamed("DevilstrandCloth");
            compareAt.Field("compareQuality").SetValue((QualityCategory?)QualityCategory.Legendary);
            compareAt.Field("compareStuff").SetValue(devilstrand);
            try
            {
                var valued = (OutfitItem)AccessTools.Method(typeof(MainTabWindow_OutfitPlanner), "Valued").Invoke(null, new object[] { shirt });
                context.Check($"compared at legendary devilstrand, the T-shirt is: {valued.stuffDef}, {valued.minQuality}; the item itself is untouched",
                    valued.stuffDef == "DevilstrandCloth" && valued.minQuality == QualityCategory.Legendary && shirt.stuffDef == "Synthread" && shirt.minQuality == QualityCategory.Good);
            }
            finally
            {
                compareAt.Field("compareQuality").SetValue(null);
                compareAt.Field("compareStuff").SetValue(null);
            }

            Traverse.Create(dialog).Field("hovered").SetValue(Def("Apparel_CollarShirt"));
            var preview = ((Outfit preview, OutfitItem added)?)AccessTools.Method(typeof(MainTabWindow_OutfitPlanner), "Preview").Invoke(dialog, new object[] { outfit });
            context.Check("hovering it previews the outfit with it in place of the T-shirt",
                preview != null && preview.Value.added?.thingDef == "Apparel_CollarShirt" && preview.Value.preview.items.All(i => i.thingDef != "Apparel_BasicShirt"));
            context.Check("and leaves the outfit alone", outfit.items.Count == 3 && outfit.items[1] == shirt);

            AccessTools.Method(typeof(MainTabWindow_OutfitPlanner), "Pick").Invoke(dialog, new object[] { outfit, Def("Apparel_CollarShirt") });
            var added = outfit.items[1];
            context.Check($"picking it swaps it in where the T-shirt was: {string.Join(", ", outfit.items.Select(i => i.thingDef))}",
                added.thingDef == "Apparel_CollarShirt" && outfit.items.Count == 3);
            context.Check($"keeping its material, quality and count: {added.stuffDef}, {added.minQuality}, {added.count}",
                added.stuffDef == "Synthread" && added.minQuality == QualityCategory.Good && added.count == 3);
            context.Check("and the upgrade carries on with the new shirt", Traverse.Create(dialog).Field("replacing").GetValue() == added);

            var stats = CatalogSorting.OffsetStats();
            if (stats.Count > 0)
            {
                settings.sort = CatalogSort.Offset;
                settings.sortStat = stats[0].defName;
                var all = ApparelCatalog.Craftable(false, true);
                var sorted = CatalogSorting.Sorted(all, CatalogSort.Offset);
                context.Check($"sorted by what it does to {stats[0].defName} when worn, best first ({stats.Count} such stats)",
                    sorted.Zip(sorted.Skip(1), (a, b) => CatalogSorting.Value(a, CatalogSort.Offset) >= CatalogSorting.Value(b, CatalogSort.Offset)).All(x => x));
            }
        }
        finally
        {
            (settings.sort, settings.sortStat) = (sort, sortStat);
        }

        return Task.CompletedTask;
    }
}
