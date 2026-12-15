using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Ordo.OutfitPlanner;
using RimWorld;
using Verse;

namespace Ordo.BridgeTools.Scenarios;

// Defs are looked up by name rather than through DefOfs, which a def hot reload leaves pointing at the old defs, so the
// catalog suite can be run again after one.
// The catalog, clash rule and bills are the planner's logic; the window only draws them, which is checked by eye in a
// windowed profile. Outfits here are never added to the mod's settings, so the player's own outfits are untouched.
public static class OutfitPlannerScenarios
{
    // Suites: "setup" for defs, "catalog" for what's listed and what clashes, "bills" for the bills an outfit makes,
    // "mint" for the Dubs Mint Menus export
    public static readonly List<Scenario> All = new()
    {
        new("setup_main_button", "setup", MainButton),
        new("catalog_lists_craftable_apparel", "catalog", ListsCraftable),
        new("catalog_clashes_follow_vanilla", "catalog", ClashesFollowVanilla),
        new("catalog_grid_cells", "catalog", GridCells),
        new("catalog_children_and_adults", "catalog", ChildrenAndAdults),
        new("bills_mode_count_and_stuff", "bills", ModeCountAndStuff),
        new("bills_add_to_bench_once", "bills", AddToBenchOnce),
        new("bills_material_keeps_fixed_extras", "bills", MaterialKeepsFixedExtras),
        new("bills_stage_switch_keeps_items", "bills", StageSwitchKeepsItems),
        new("bills_default_counts", "bills", DefaultCounts),
        new("mint_export_rename_remove", "mint", MintExport, requiresMod: "Dubwise.DubsMintMenus"),
    };

    private static ThingDef Def(
        string defName
    ) => DefDatabase<ThingDef>.GetNamed(defName);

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
        context.Check($"its worker opens the planner: {def?.Worker?.GetType().Name}", def?.Worker is MainButtonWorker_OutfitPlanner);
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
        foreach (var name in new[] { "TD_PersonCount", "TD_ColonistCount", "TD_SlaveCount" })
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
}
