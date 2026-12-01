using System.Linq;
using System.Threading;
using Ordo.WorkbenchUpgrades;
using RimBridgeServer.Sdk;
using RimWorld;
using UnityEngine;
using Verse;

namespace Ordo.BridgeTools.Scenarios;

public sealed class WorkbenchUpgradesTools
{
    [Tool("ordo/stage_workbenchupgrades", Description = "Clear the map and leave benches with upgrades, for looking at the Upgrades tab: a fueled smithy with a Good hammer set at 40% HP (below its 50% minimum), its other tool slot set to the best available tool, an Excellent anvil fitted, and its modification slot empty; a simple research bench with a chalkboard; a bare crafting spot. Selects the smithy (or the bench named by select: smithy, research, spot) and opens its Upgrades tab. Reports each bench's slots. Don't save afterwards.")]
    public static object StageWorkbenchUpgrades(
        IRimBridgeContext bridge,
        CancellationToken cancellationToken,
        [ToolParameter(Description = "The bench to select: smithy (default), research or spot.")] string select = "smithy"
    )
    {
        if (Find.CurrentMap == null)
        {
            return new { success = false, message = "No map is loaded" };
        }

        var map = Find.CurrentMap;
        StageSites.ClearOfVisitors(map);
        var sites = StageSites.FindAndClear(map);
        if (sites.Count == 0)
        {
            return new { success = false, message = $"No clear {StageSites.Radius * 2}-cell site" };
        }

        var stage = new ScenarioContext(bridge, map, sites[0], cancellationToken);
        var hammerSet = DefDatabase<WorkbenchUpgradeDef>.GetNamed("Ordo_HammerSet");
        var anvil = DefDatabase<WorkbenchUpgradeDef>.GetNamed("Ordo_Anvil");
        var chalkboard = DefDatabase<WorkbenchUpgradeDef>.GetNamed("Ordo_Chalkboard");

        var smithy = stage.Build(ThingDef.Named("FueledSmithy"), -4, 0);
        var smithySlots = smithy.TryGetComp<CompUpgradeSlots>();
        var hammer = CompUpgradeSlots.MakeItem(hammerSet, QualityCategory.Good);
        hammer.HitPoints = Mathf.RoundToInt(hammer.MaxHitPoints * 0.4f);
        smithySlots.TryFit(hammer);
        smithySlots.Slots.First(slot => slot.item == hammer).minCondition = 0.5f;
        smithySlots.TryFit(CompUpgradeSlots.MakeItem(anvil, QualityCategory.Excellent));
        smithySlots.SlotsOf(UpgradeKind.Tool).First(slot => slot.IsEmpty).wantBest = true;

        var research = stage.Build(ThingDef.Named("SimpleResearchBench"), 4, 0);
        research.TryGetComp<CompUpgradeSlots>().TryFit(CompUpgradeSlots.MakeItem(chalkboard, QualityCategory.Normal));

        var spot = stage.Build(ThingDef.Named("CraftingSpot"), 0, -5);

        var selected = select switch
        {
            "research" => research,
            "spot" => spot,
            _ => smithy
        };
        Stage.Select(selected);
        Find.CameraDriver.JumpToCurrentMapLoc(sites[0]);
        InspectPaneUtility.OpenTab(typeof(ITab_Upgrades));

        return new
        {
            success = true,
            selected = selected.def.defName,
            benches = new[] { smithy, research, spot }.Select(bench => new
            {
                bench = bench.def.defName,
                slots = bench.TryGetComp<CompUpgradeSlots>().Slots.Select(slot => new
                {
                    kind = slot.kind.ToString(),
                    fitted = slot.item?.LabelCap.ToString() ?? slot.built?.label,
                    wanted = slot.wantBest ? "best" : slot.wanted?.defName,
                    satisfied = slot.Satisfied
                })
            })
        };
    }
}
