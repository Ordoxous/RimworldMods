using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Ordo.BridgeTools.Scenarios;

// BwmCountUniqueAndUnfinished: a Better Workbench Management bill counts its product's unique form and unfinished items,
// and unfinished items stop new ones being started without stopping one being finished
public static partial class TweaksScenarios
{
    private const string BwmId = "falconne.BWM";
    private const string NoJobAuthorsId = "doug.nojobauthors";
    private const string BwmCountKey = "BwmCountUniqueAndUnfinished";
    private const string BwmCountMods = BwmId + ",Ludeon.RimWorld.Odyssey";

    // A "Do until you have X" revolver bill at a machining table, with a revolver and a unique revolver stockpiled and an
    // unfinished revolver made by one colonist. On: the bill counts 3, still 3 with the unique revolver also in its
    // "count additional items" filter. At a target of 3 it stays active, resume only: its maker may take it, another
    // colonist may not, and no ingredients are searched for a new one. At 2 the two finished revolvers satisfy it. Off,
    // it counts the one revolver.
    private static async Task BwmCountUniqueAndUnfinishedScenario(
        ScenarioContext context,
        bool on
    )
    {
        var revolver = Thing(context, "Gun_Revolver");
        var unique = Thing(context, "Gun_Revolver_Unique");
        var recipe = DefDatabase<RecipeDef>.AllDefsListForReading.FirstOrDefault(r => r.products is { Count: 1 } p && p[0].thingDef == revolver && r.unfinishedThingDef != null);
        context.Check($"a revolver recipe with an unfinished thing exists: {recipe?.defName}", recipe != null);
        if (revolver == null || unique == null || recipe == null)
        {
            return;
        }

        context.Check("the unique revolver is the revolver's unique form",
            Ordo.Tweaks.BwmCountUniqueAndUnfinished.UniqueForms(revolver)?.Contains(unique) == true);

        var table = (Building_WorkTable)context.Build(recipe.recipeUsers?.FirstOrDefault() ?? ThingDef.Named("TableMachining"), -6, 0);
        var bill = (Bill_ProductionWithUft)recipe.MakeNewBill();
        bill.repeatMode = BillRepeatModeDefOf.TargetCount;
        bill.targetCount = 3;
        table.BillStack.AddBill(bill);
        Stockpile(context.Map, context.Cell(-10, -10));
        context.Place(revolver, -10, -10);
        context.Place(unique, -10, -9);

        var maker = context.Colonist(4, 0);
        var other = context.Colonist(6, 0);
        var uftDef = recipe.unfinishedThingDef;
        var uft = (UnfinishedThing)context.Place(uftDef, -6, 3, stuff: uftDef.MadeFromStuff ? GenStuff.DefaultStuffFor(uftDef) : null);
        Traverse.Create(uft).Field("recipeInt").SetValue(recipe);
        uft.Creator = maker;
        // With No Job Authors anyone may finish it, but only when a bill holds it
        var shared = ModsConfig.IsActive(NoJobAuthorsId);
        if (shared)
        {
            uft.BoundBill = bill;
        }

        var counter = recipe.WorkerCounter;
        var tryFind = AccessTools.Method(typeof(WorkGiver_DoBill), "TryFindBestBillIngredients");

        int Count()
        {
            Ordo.Tweaks.BillCountCache.Clear();
            return counter.CountProducts(bill);
        }

        bool SearchesIngredients(Pawn pawn) =>
            (bool)tryFind.Invoke(null, [bill, pawn, table, new List<ThingCount>(), new List<IngredientCount>()]);

        await WithSetting(BwmCountKey, on ? "true" : "false", () =>
        {
            var count = Count();
            if (!on)
            {
                context.Check($"off, the bill counts the one revolver: {count}", count == 1);
                context.Check("off, the bill wants more at 3", bill.ShouldDoNow());
                context.Check("off, the bill isn't resume only", !Ordo.Tweaks.BwmCountUniqueAndUnfinished.ResumeOnly(bill));
                return Task.CompletedTask;
            }

            context.Check($"the bill counts the revolver, the unique revolver and the unfinished one: {count}", count == 3);

            Ordo.Tweaks.BillCountCache.Clear();
            context.Check("at 3, the bill stays active to finish the unfinished revolver", bill.ShouldDoNow());
            context.Check("at 3, the bill is resume only", Ordo.Tweaks.BwmCountUniqueAndUnfinished.ResumeOnly(bill));
            context.Check("at 3, the bill isn't paused", !bill.paused);
            context.Check("its maker may take the bill", bill.PawnAllowedToStartAnew(maker));
            context.Check(shared ? "another colonist may too" : "another colonist may not", bill.PawnAllowedToStartAnew(other) == shared);
            context.Check("no ingredients are searched for a new revolver", !SearchesIngredients(maker));

            bill.targetCount = 2;
            Ordo.Tweaks.BillCountCache.Clear();
            context.Check("at 2, the two finished revolvers satisfy the bill", !bill.ShouldDoNow());
            context.Check("at 2, the bill isn't resume only", !Ordo.Tweaks.BwmCountUniqueAndUnfinished.ResumeOnly(bill));
            bill.targetCount = 3;

            // The unique revolver in the "count additional items" filter too: counted once
            var main = AccessTools.TypeByName("ImprovedWorkbenches.Main");
            var instance = AccessTools.Property(main, "Instance").GetValue(null);
            var storage = AccessTools.Method(main, "GetExtendedBillDataStorage").Invoke(instance, null);
            var data = AccessTools.Method(storage.GetType(), "GetOrCreateExtendedDataFor").Invoke(storage, [bill]);
            var extra = new ThingFilter();
            extra.SetAllow(unique, true);
            AccessTools.Field(data.GetType(), "ProductAdditionalFilter").SetValue(data, extra);
            var filtered = Count();
            context.Check($"with the unique revolver in the filter, it's still counted once: {filtered}", filtered == 3);

            // A second unfinished revolver carried by the maker counts too
            var carried = (UnfinishedThing)ThingMaker.MakeThing(uftDef, uftDef.MadeFromStuff ? GenStuff.DefaultStuffFor(uftDef) : null);
            Traverse.Create(carried).Field("recipeInt").SetValue(recipe);
            carried.Creator = maker;
            context.Check("the maker carries a second unfinished revolver", maker.carryTracker.innerContainer.TryAdd(carried));
            var withCarried = Count();
            context.Check($"the carried one counts too: {withCarried}", withCarried == 4);
            maker.carryTracker.innerContainer.ClearAndDestroyContents();

            uft.Destroy();
            var destroyed = counter.CountProducts(bill);
            context.Check($"a destroyed unfinished revolver drops the cached count at once: {destroyed}", destroyed == 2);
            return Task.CompletedTask;
        });

        if (!uft.Destroyed)
        {
            uft.Destroy();
        }

        Ordo.Tweaks.BillCountCache.Clear();
    }

    // With No Job Authors: a "Do until you have 1" knife bill whose one knife was left unfinished by a smith who no longer
    // smiths. Another smith finishes it, and nobody starts a second. An item no bill holds is resumed only with No Job
    // Authors' setting to finish unfinished items first.
    private static async Task BwmCountUnfinishedSharedScenario(
        ScenarioContext context
    )
    {
        var recipe = DefDatabase<RecipeDef>.GetNamed("Make_MeleeWeapon_Knife");
        var knife = recipe.products[0].thingDef;
        var bench = (Building_WorkTable)context.Build(ThingDef.Named("FueledSmithy"), 0, 0);
        context.Place(ThingDefOf.WoodLog, 4, 0, stackCount: 75);
        context.Place(ThingDefOf.Steel, 3, 0, stackCount: 75);
        bench.GetComp<CompRefuelable>()?.Refuel(20f);
        var maker = context.Worker(-3, 0, WorkTypeDefOf.Smithing);
        var other = context.Worker(-3, 2, WorkTypeDefOf.Smithing);
        other.skills.GetSkill(SkillDefOf.Crafting).Level = 10;
        other.drafter.Drafted = true;
        maker.workSettings.SetPriority(WorkTypeDefOf.Smithing, 0);

        var bill = (Bill_ProductionWithUft)recipe.MakeNewBill();
        bill.repeatMode = BillRepeatModeDefOf.TargetCount;
        bill.targetCount = 1;
        bill.SetStoreMode(BillStoreModeDefOf.DropOnFloor);
        bench.BillStack.AddBill(bill);
        var uft = (UnfinishedThing)context.Place(recipe.unfinishedThingDef, 3, -2, stuff: ThingDefOf.Steel);
        uft.Creator = maker;
        uft.BoundBill = bill;
        uft.workLeft = bill.GetWorkAmount(uft) * 0.1f;
        // Finishing it needs what it was made from
        var steel = ThingMaker.MakeThing(ThingDefOf.Steel);
        steel.stackCount = 30;
        uft.ingredients.Add(steel);

        bool Wanted()
        {
            Ordo.Tweaks.BillCountCache.Clear();
            return bill.ShouldDoNow();
        }

        await WithSetting(BwmCountKey, "true", async () =>
        {
            context.Check("the bill stays active to finish the knife", Wanted() && Ordo.Tweaks.BwmCountUniqueAndUnfinished.ResumeOnly(bill));
            context.Check("another smith may take it", bill.PawnAllowedToStartAnew(other));

            uft.BoundBill = null;
            var settings = AccessTools.Field("NoJobAuthors.Mod_NoJobAuthors:Settings").GetValue(null);
            var first = AccessTools.Field(settings.GetType(), "forceFinishUnfinishedFirst");
            var was = first.GetValue(settings);
            try
            {
                first.SetValue(settings, false);
                context.Check("no longer bound, nobody takes it up", !Wanted());
                first.SetValue(settings, true);
                context.Check("with unfinished items first, it's taken up", Wanted() && Ordo.Tweaks.BwmCountUniqueAndUnfinished.ResumeOnly(bill));
                context.Check("by another smith too", bill.PawnAllowedToStartAnew(other));
            }
            finally
            {
                first.SetValue(settings, was);
            }

            uft.BoundBill = bill;
            other.drafter.Drafted = false;
            await context.Until("the other smith finishes it", () => uft.Destroyed, 5000);
            var made = context.Map.listerThings.ThingsOfDef(knife).Count;
            context.Check($"one knife is made: {made}", made == 1);
            context.Check("the bill is satisfied", !Wanted());
        });
        Ordo.Tweaks.BillCountCache.Clear();
    }

    // With the MultiFloors fork counting bills across levels: a revolver bill on the ground with an unfinished revolver
    // there and one upstairs counts 2, each once (reading the bill's own map for every level would count the ground's
    // twice); with BillsAcrossLevels off, 1
    private static async Task BwmCountUnfinishedLevelsScenario(
        ScenarioContext context
    )
    {
        if (GenTypes.GetTypeInAnyAssembly("MultiFloors.Ordo.BillsAcrossLevels") == null)
        {
            context.Check("the MultiFloors fork is loaded (the Workshop MultiFloors counts bills on their own level only)", false);
            return;
        }

        using var level = new UpperLevel(context);
        if (level.Map == null)
        {
            return;
        }

        var revolver = Thing(context, "Gun_Revolver");
        var recipe = DefDatabase<RecipeDef>.AllDefsListForReading.FirstOrDefault(r => r.products is { Count: 1 } p && p[0].thingDef == revolver && r.unfinishedThingDef != null);
        if (recipe == null)
        {
            context.Check("a revolver recipe with an unfinished thing exists", false);
            return;
        }

        var table = (Building_WorkTable)context.Build(recipe.recipeUsers?.FirstOrDefault() ?? ThingDef.Named("TableMachining"), -6, 0);
        var bill = (Bill_ProductionWithUft)recipe.MakeNewBill();
        bill.repeatMode = BillRepeatModeDefOf.TargetCount;
        bill.targetCount = 5;
        table.BillStack.AddBill(bill);
        var maker = context.Colonist(4, 0);

        UnfinishedThing Unfinished()
        {
            var def = recipe.unfinishedThingDef;
            var uft = (UnfinishedThing)ThingMaker.MakeThing(def, def.MadeFromStuff ? GenStuff.DefaultStuffFor(def) : null);
            Traverse.Create(uft).Field("recipeInt").SetValue(recipe);
            uft.Creator = maker;
            return uft;
        }

        var ground = (UnfinishedThing)GenSpawn.Spawn(Unfinished(), context.Cell(-6, 3), context.Map);
        var upstairs = (UnfinishedThing)GenSpawn.Spawn(Unfinished(), context.Cell(8, 8), level.Map);
        try
        {
            await WithSetting(BwmCountKey, "true", async () =>
            {
                Ordo.Tweaks.BillCountCache.Clear();
                var count = recipe.WorkerCounter.CountProducts(bill);
                context.Check($"the ground's and the upstairs unfinished revolvers count once each: {count}", count == 2);

                // The fork's own setting, reached by reflection (BridgeTools doesn't reference MultiFloors)
                var settings = AccessTools.Field(GenTypes.GetTypeInAnyAssembly("MultiFloors.MultiFloorsModHandler"), "Settings")?.GetValue(null);
                var field = settings == null ? null : AccessTools.Field(settings.GetType(), "OwnBillsAcrossLevels") ?? AccessTools.Field(settings.GetType(), "BillsAcrossLevels");
                context.Check("the fork's BillsAcrossLevels setting is found", field != null && field.FieldType == typeof(bool));
                if (field == null || field.FieldType != typeof(bool))
                {
                    return;
                }

                var was = field.GetValue(settings);
                field.SetValue(settings, false);
                try
                {
                    Ordo.Tweaks.BillCountCache.Clear();
                    var off = recipe.WorkerCounter.CountProducts(bill);
                    context.Check($"with BillsAcrossLevels off, only the ground's: {off}", off == 1);
                }
                finally
                {
                    field.SetValue(settings, was);
                }
            });
        }
        finally
        {
            ground.Destroy();
            upstairs.Destroy();
            Ordo.Tweaks.BillCountCache.Clear();
        }
    }
}
