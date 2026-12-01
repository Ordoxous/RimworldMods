using System.Collections.Generic;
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
    [Tool("ordo/workbench_upgrades_benches", Description = "Every bench def loaded (work tables with recipes, research benches, other bill givers), grouped by the mod that adds it: its defName, label, class, size, whether it's powered or fueled, its tech level, research prerequisites, recipe count, the skills and work types its bills use, a few products, any vanilla bench it copies the recipes of, and whether it has Workbench Upgrades slots and at which tier. Read-only.")]
    public static object WorkbenchUpgradesBenches(
        [ToolParameter(Description = "Only benches from mods whose name or package ID contains this; omit for all.")] string mod = null,
        [ToolParameter(Description = "Include vanilla and DLC benches too.")] bool includeOfficial = false
    )
    {
        bool IsBench(
            ThingDef def
        ) => def.category == ThingCategory.Building && !def.IsFrame && !def.IsBlueprint
             && (typeof(Building_WorkTable).IsAssignableFrom(def.thingClass) || typeof(Building_ResearchBench).IsAssignableFrom(def.thingClass)
                 || (def.AllRecipes?.Count ?? 0) > 0);

        var workTypes = DefDatabase<WorkGiverDef>.AllDefsListForReading
            .Where(giver => giver.fixedBillGiverDefs != null)
            .SelectMany(giver => giver.fixedBillGiverDefs.Select(bench => (bench, giver.workType)))
            .GroupBy(entry => entry.bench)
            .ToDictionary(group => group.Key, group => group.Select(entry => entry.workType?.defName).Where(name => name != null).Distinct().ToList());

        var benches = DefDatabase<ThingDef>.AllDefsListForReading
            .Where(IsBench)
            .Where(def => includeOfficial || def.modContentPack is not { IsOfficialMod: true })
            .Where(def => mod == null || (def.modContentPack?.Name ?? "").IndexOf(mod, System.StringComparison.OrdinalIgnoreCase) >= 0
                                      || (def.modContentPack?.PackageId ?? "").IndexOf(mod, System.StringComparison.OrdinalIgnoreCase) >= 0)
            .ToList();

        return new
        {
            success = true,
            count = benches.Count,
            mods = benches.GroupBy(def => def.modContentPack?.Name ?? "(none)").OrderBy(group => group.Key).Select(group => new
            {
                mod = group.Key,
                packageId = group.First().modContentPack?.PackageId,
                benches = group.Select(def =>
                {
                    var recipes = def.AllRecipes ?? new List<RecipeDef>();
                    var slots = def.GetCompProperties<CompProperties_UpgradeSlots>();
                    return new
                    {
                        def.defName,
                        def.label,
                        thingClass = def.thingClass?.Name,
                        size = $"{def.size.x}x{def.size.z}",
                        powered = def.HasComp(typeof(CompPowerTrader)),
                        fueled = def.HasComp(typeof(CompRefuelable)),
                        techLevel = def.techLevel.ToString(),
                        research = def.researchPrerequisites?.Select(project => project.defName).ToList(),
                        recipes = recipes.Count,
                        skills = recipes.Select(recipe => recipe.workSkill?.defName).Where(name => name != null).Distinct().ToList(),
                        workTypes = workTypes.TryGetValue(def, out var types) ? types : new List<string>(),
                        products = recipes.Select(recipe => recipe.ProducedThingDef?.label ?? recipe.label).Distinct().Take(6).ToList(),
                        upgradeTier = slots?.tier
                    };
                }).OrderBy(bench => bench.defName)
            })
        };
    }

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
