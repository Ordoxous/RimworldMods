using System.Linq;
using System.Threading;
using Ordo.BillPolicies;
using Ordo.BillThings;
using RimBridgeServer.Sdk;
using RimWorld;
using Verse;

namespace Ordo.BridgeTools.Scenarios;

public sealed class ColonyRulesBillsPolicyTools
{
    [Tool("ordo/stage_billpolicies", Description = "Clear a site and set up crafting policies to look at: a tailoring bench, a smithy and a smelter with a parka, a duster, a knife and a smelting bill (which cannot take Do until X, so it is flagged) under a Gear policy (Do until X, normal to legendary, count equipped, given to new apparel bills), and a Bulk policy with no bills. window: bill (default) opens the parka bill window; manage, manage-bills or manage-new the manage window on Gear at its Settings, Bills or New bills page; picker the add-bills window; tab the tailoring bench Bills tab; none nothing. Don't save afterwards.")]
    public static object StageBillPolicies(
        IRimBridgeContext bridge,
        CancellationToken cancellationToken,
        string window = "bill"
    )
    {
        if (Find.CurrentMap == null)
            return new { success = false, message = "No map is loaded" };
        var map = Find.CurrentMap;
        // A bill window left open on a bench the clearing removes throws every frame
        foreach (var open in Find.WindowStack.Windows.Where(open => open is Dialog_BillConfig or Dialog_ManageCraftingPolicies or Dialog_AddBills).ToList())
            open.Close(false);
        StageSites.ClearOfVisitors(map);
        var sites = StageSites.FindAndClear(map);
        if (sites.Count == 0)
            return new { success = false, message = $"No clear {StageSites.Radius * 2}-cell site" };
        var stage = new ScenarioContext(bridge, map, sites[0], cancellationToken);
        var policies = CraftingPolicies.Instance;

        var tailor = (Building_WorkTable)stage.Build(ThingDef.Named("HandTailoringBench"), -3, 0);
        var smithy = (Building_WorkTable)stage.Build(ThingDef.Named("FueledSmithy"), 3, 0);
        Bill_Production Add(Building_WorkTable bench, string recipe)
        {
            var bill = (Bill_Production)DefDatabase<RecipeDef>.GetNamed(recipe).MakeNewBill();
            bench.BillStack.AddBill(bill);
            return bill;
        }

        var parka = Add(tailor, "Make_Apparel_Parka");
        parka.repeatMode = BillRepeatModeDefOf.TargetCount;
        parka.targetCount = 3;
        parka.qualityRange = new QualityRange(QualityCategory.Normal, QualityCategory.Legendary);
        parka.includeEquipped = true;
        parka.allowedSkillRange = new IntRange(6, 20);
        var gear = policies.All.FirstOrDefault(policy => policy.label == "Gear") ?? policies.MakeNew("Gear");
        policies.Assign(parka, null);
        gear.settings.ReadFrom(parka);
        policies.Assign(parka, gear);
        var duster = Add(tailor, "Make_Apparel_Duster");
        duster.targetCount = 5;
        policies.Assign(duster, gear);
        var knife = Add(smithy, "Make_MeleeWeapon_Knife");
        knife.targetCount = 10;
        policies.Assign(knife, gear);
        var smelter = (Building_WorkTable)stage.Build(ThingDef.Named("ElectricSmelter"), 9, 0);
        policies.Assign(Add(smelter, "SmeltWeapon"), gear);
        if (policies.All.All(policy => policy.label != "Bulk"))
            policies.MakeNew("Bulk");
        policies.SetScope(gear, NewBillScope.ForKind(ProductKind.Apparel), true);

        Stage.Select(tailor);
        Find.CameraDriver.JumpToCurrentMapLoc(tailor.Position);
        if (window == "bill")
            Find.WindowStack.Add(new Dialog_BillConfig(parka, tailor.Position));
        else if (window.StartsWith("manage"))
        {
            var page = window switch
            {
                "manage-bills" => Dialog_ManageCraftingPolicies.Page.Bills,
                "manage-new" => Dialog_ManageCraftingPolicies.Page.NewBills,
                _ => Dialog_ManageCraftingPolicies.Page.Settings,
            };
            Find.WindowStack.Add(new Dialog_ManageCraftingPolicies(gear) { page = page });
        }
        else if (window == "picker")
            Find.WindowStack.Add(new Dialog_AddBills(gear));
        else if (window == "tab")
        {
            Find.MainTabsRoot.SetCurrentTab(MainButtonDefOf.Inspect, false);
            InspectPaneUtility.OpenTab(typeof(ITab_Bills));
        }

        return new
        {
            success = true,
            policies = policies.All.Select(policy => new { policy.label, bills = policy.bills.Select(bill => bill.LabelCap.ToString()) }),
        };
    }
}
