using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NiceBillTab;
using Ordo.BillPolicies;
using Ordo.BillThings;
using RimBridgeServer.Sdk;
using RimWorld;
using Verse;

namespace Ordo.BridgeTools.Scenarios;

public sealed class ColonyRulesBillsTabTools
{
    [Tool("ordo/stage_billtab", Description = "Clear a site and open the Bills tab on a bench whose bills are in each state: ready, missing ingredients, satisfied, over target, suspended and left unfinished. bench: FabricationBench (default, prosthetics that share an icon), ElectricStove (batch sizes) or another work table's defName. select: index of a bill to select, -1 for none. makeable: list only makeable recipes. view: 0 large, 1 compact, 2 categories. grouping: 0 none, 1 my groups (makes two), 2 by product, 3 by policy. defaults: with 1trickPwnyta's Defaults, make most of the bills default bills, change some, and open the default bills window. Don't save afterwards.")]
    public static object StageBillTab(
        IRimBridgeContext bridge,
        CancellationToken cancellationToken,
        string bench = "FabricationBench",
        int select = -1,
        bool makeable = false,
        int view = 1,
        int grouping = 1,
        bool defaults = false
    )
    {
        var stage = ScenarioContext.OnClearedMap(bridge, cancellationToken, out var problem);
        if (stage == null)
        {
            return problem;
        }

        foreach (var research in DefDatabase<ResearchProjectDef>.AllDefs.Where(research => !research.IsFinished))
            Find.ResearchManager.FinishProject(research, doCompletionDialog: false, doCompletionLetter: false);
        var table = (Building_WorkTable)stage.Build(ThingDef.Named(bench), 0, 0);
        if (table.GetComp<CompPowerTrader>() != null)
            Stage.Power(table, true);
        var worker = stage.Worker(-4, 0, WorkTypeDefOf.Crafting, WorkTypeDefOf.Smithing, DefDatabase<WorkTypeDef>.GetNamed("Cooking"));
        foreach (var skill in worker.skills.skills)
            skill.Level = 12;
        stage.Place(ThingDefOf.Steel, 4, 0, stackCount: 75);
        stage.Place(ThingDefOf.Plasteel, 5, 0, stackCount: 75);
        stage.Place(ThingDefOf.ComponentIndustrial, 6, 0, stackCount: 30);
        stage.Place(ThingDef.Named("RawPotatoes"), 7, 0, stackCount: 75);

        var recipes = table.def.AllRecipes.Where(recipe => recipe.AvailableNow && recipe.products is { Count: 1 }).Distinct().Take(7).ToList();
        for (var i = 0; i < recipes.Count; i++)
        {
            var bill = (Bill_Production)recipes[i].MakeNewBill();
            table.BillStack.AddBill(bill);
            if (i is 1 or 2 or 5 && bill.recipe.WorkerCounter.CanCountProducts(bill))
            {
                bill.repeatMode = BillRepeatModeDefOf.TargetCount;
                bill.targetCount = i == 5 ? 4 : 1;
                var product = recipes[i].products[0].thingDef;
                stage.Place(product, 3 + i, 4, GenStuff.DefaultStuffFor(product));
                if (i == 2)
                    stage.Place(product, 3 + i, 6, GenStuff.DefaultStuffFor(product));
            }

            bill.suspended = i == 3;
        }

        GivePolicies(table);
        // The first and the last, half made
        foreach (var bill in table.BillStack.Bills.OfType<Bill_ProductionWithUft>().Where(bill => bill == table.BillStack[0] || bill == table.BillStack.Bills.Last()))
            ColonyRulesBillsTabScenarios.LeaveUnfinished(stage, bill, worker, bill == table.BillStack[0] ? 3 : 5, bill == table.BillStack[0] ? 0.35f : 0.7f);
        BillThingsMod.Settings.grouping = (QueueGrouping)grouping;
        if (grouping == (int)QueueGrouping.Mine)
        {
            BillGroups.Instance.Make("Everyday", table.BillStack.Bills.Take(3).ToList());
            BillGroups.Instance.Make("Raid prep", table.BillStack.Bills.Skip(4).Take(2).ToList()).collapsed = true;
        }

        if (defaults && DefaultBills.Active)
        {
            foreach (var row in DefaultBills.Compare(table).Where(row => row.Bill != null).Skip(1).ToList())
                DefaultBills.Update(row, table);
            var changed = (Bill_Production)table.BillStack[1];
            changed.targetCount += 7;
            changed.qualityRange = new QualityRange(QualityCategory.Good, QualityCategory.Legendary);
            ((Bill_Production)table.BillStack[4]).repeatCount = 6;
            table.BillStack.Delete(table.BillStack.Bills.Last());
            Find.WindowStack.Add(new Dialog_DefaultBills(table));
        }

        NiceBillTab.Settings.RecipeListMode = view;
        RecipeList.MakeableOnly = makeable;
        Stock.Forget();
        Find.TickManager.Pause();
        Stage.Select(table);
        Find.CameraDriver.JumpToCurrentMapLoc(table.Position);
        Find.MainTabsRoot.SetCurrentTab(MainButtonDefOf.Inspect, false);
        InspectPaneUtility.OpenTab(typeof(ITab_Bills));
        if (select >= 0 && select < table.BillStack.Count)
        {
            // Once the tab has drawn this bench: it clears the selection when the bench changes
            var bill = table.BillStack[select];
            _ = SelectOnceDrawn(table, bill, cancellationToken);
        }

        return new
        {
            success = true,
            bills = table.BillStack.Bills.Select(bill =>
            {
                var state = BillState.Read(bill, table);
                return new { bill.LabelCap, state = state.Kind.ToString(), state.Text };
            }).ToList(),
        };
    }

    // Once the tab has drawn this bench, for up to 10 s
    private static async Task SelectOnceDrawn(
        Building_WorkTable table,
        Bill bill,
        CancellationToken cancellationToken
    )
    {
        for (var i = 0; i < 200 && TabBillsDrawer.LastSelTable != table; i++)
        {
            await Task.Delay(50, cancellationToken);
        }

        LongEventHandler.ExecuteWhenFinished(() => TabBillsDrawer.SelectBill(bill));
    }

    // A policy on every other bill, to see its name on the cards
    private static void GivePolicies(
        Building_WorkTable table
    )
    {
        var policies = CraftingPolicies.Instance;
        var policy = policies.All.FirstOrDefault(old => old.label == "Excellent gear") ?? policies.MakeNew("Excellent gear");
        for (var i = 0; i < table.BillStack.Count; i += 2)
        {
            var bill = (Bill_Production)table.BillStack[i];
            var (mode, target) = (bill.repeatMode, bill.targetCount);
            policies.Assign(bill, policy);
            (bill.repeatMode, bill.targetCount) = (mode, target);
        }
    }
}
