using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using HarmonyLib;
using Ordo.WorkbenchUpgrades;
using RimWorld;
using UnityEngine;
using Verse;

namespace Ordo.BridgeTools.Scenarios;

// Upgrades are fitted through the comp's API here, as the dev gizmo does; hauling and installing jobs come later.
public static class WorkbenchUpgradesScenarios
{
    private const string ModId = "Ordo.WorkbenchUpgrades";

    // Suites: "setup" for defs and patches, "fit" for the slot rules, "bonus" for the stat bonuses, "container" for what
    // happens to fitted items when the bench is saved, moved or destroyed, "wealth" for colony wealth
    public static readonly List<Scenario> All = new()
    {
        new("setup_benches_stats_and_patches", "setup", BenchesStatsAndPatches),
        new("fit_slot_rules", "fit", SlotRules),
        new("bonus_work_speed_by_quality", "bonus", WorkSpeedByQuality),
        new("bonus_condition_scales_wear_tools", "bonus", ConditionScalesWearTools),
        new("bonus_research_speed", "bonus", ResearchSpeed),
        new("container_held_at_bench_not_interactable", "container", HeldAtBenchNotInteractable),
        new("container_saved", "container", Saved),
        new("container_deconstruct_drops", "container", DeconstructDrops),
        new("container_minify_keeps", "container", MinifyKeeps),
        new("wealth_counts_fitted_items", "wealth", CountsFittedItems)
    };

    private static ThingDef Def(
        string defName
    ) => DefDatabase<ThingDef>.GetNamed(defName);

    private static WorkbenchUpgradeDef Upgrade(
        string defName
    ) => DefDatabase<WorkbenchUpgradeDef>.GetNamed(defName);

    private static WorkbenchUpgradeDef HammerSet => Upgrade("Ordo_HammerSet");

    private static WorkbenchUpgradeDef Anvil => Upgrade("Ordo_Anvil");

    private static WorkbenchUpgradeDef Chalkboard => Upgrade("Ordo_Chalkboard");

    private static CompUpgradeSlots Slots(
        Thing bench
    ) => bench.TryGetComp<CompUpgradeSlots>();

    private static Thing Fit(
        ScenarioContext context,
        Thing bench,
        WorkbenchUpgradeDef upgrade,
        QualityCategory quality = QualityCategory.Normal
    )
    {
        var item = CompUpgradeSlots.MakeItem(upgrade, quality);
        context.Check($"the {upgrade.defName} is fitted to the {bench.def.defName}", Slots(bench).TryFit(item));
        return item;
    }

    private static bool Near(
        float a,
        float b
    ) => Mathf.Abs(a - b) < 0.001f;

    private static int OnMap(
        ScenarioContext context,
        ThingDef def
    ) => context.Map.listerThings.ThingsOfDef(def).Count(thing => thing.Position.InHorDistOf(context.Cell(0, 0), StageSites.Radius));

    private static Task BenchesStatsAndPatches(
        ScenarioContext context
    )
    {
        var tiers = new Dictionary<string, int>
        {
            ["CraftingSpot"] = 0, ["ButcherSpot"] = 0, ["Campfire"] = 0,
            ["FueledStove"] = 1, ["FueledSmithy"] = 1, ["HandTailoringBench"] = 1, ["TableButcher"] = 1, ["Brewery"] = 1,
            ["TableStonecutter"] = 1, ["TableSculpting"] = 1, ["SimpleResearchBench"] = 1,
            ["ElectricStove"] = 2, ["ElectricSmithy"] = 2, ["ElectricSmelter"] = 2, ["ElectricTailoringBench"] = 2,
            ["TableMachining"] = 2, ["DrugLab"] = 2, ["BiofuelRefinery"] = 2,
            ["FabricationBench"] = 3, ["HiTechResearchBench"] = 3
        };
        if (ModsConfig.BiotechActive)
        {
            tiers["MechGestator"] = 3;
            tiers["LargeMechGestator"] = 3;
            tiers["SubcoreEncoder"] = 3;
        }

        foreach (var (defName, tier) in tiers)
        {
            var props = Def(defName).GetCompProperties<CompProperties_UpgradeSlots>();
            context.Check($"{defName} has upgrade slots at tier {tier}: {props?.tier}", props != null && props.tier == tier);
        }

        var campfire = Def("Campfire").GetCompProperties<CompProperties_UpgradeSlots>();
        context.Check("the campfire has one attachment slot", campfire.SlotsFor(UpgradeKind.Attachment) == 1);
        var spot = Def("CraftingSpot").GetCompProperties<CompProperties_UpgradeSlots>();
        context.Check("the crafting spot has one tool slot and nothing else",
            spot.SlotsFor(UpgradeKind.Tool) == 1 && spot.SlotsFor(UpgradeKind.Attachment) == 0 && spot.SlotsFor(UpgradeKind.Modification) == 0);
        var spacer = Def("FabricationBench").GetCompProperties<CompProperties_UpgradeSlots>();
        context.Check("the fabrication bench has 3 tools, 3 attachments and 2 modifications",
            spacer.SlotsFor(UpgradeKind.Tool) == 3 && spacer.SlotsFor(UpgradeKind.Attachment) == 3 && spacer.SlotsFor(UpgradeKind.Modification) == 2);
        context.Check("the crematorium has no slots", !Def("ElectricCrematorium").HasComp(typeof(CompUpgradeSlots)));

        foreach (var stat in new[] { StatDefOf.WorkTableWorkSpeedFactor, StatDefOf.ResearchSpeedFactor })
        {
            context.Check($"{stat.defName} has the upgrades stat part", stat.parts?.Any(part => part is StatPart_Upgrades) == true);
        }

        foreach (var upgrade in new[] { HammerSet, Anvil, Chalkboard })
        {
            context.Check($"{upgrade.defName}'s item knows its upgrade",
                upgrade.thing.GetCompProperties<CompProperties_UpgradeItem>()?.upgrade == upgrade);
        }

        var wealth = AccessTools.Method(typeof(WealthWatcher), "CalculateWealthItems");
        context.Check("colony wealth has the mod's postfix",
            Harmony.GetPatchInfo(wealth) is { } info && info.Postfixes.Any(patch => patch.owner == ModId));
        return Task.CompletedTask;
    }

    // A fueled smithy (tier 1) has 2 tool slots, 1 attachment slot and 1 modification slot
    private static Task SlotRules(
        ScenarioContext context
    )
    {
        var smithy = context.Build(Def("FueledSmithy"), 0, 0);
        var slots = Slots(smithy);
        context.Check("a hammer set fits a fresh smithy", slots.CanFit(HammerSet, out _));
        context.Check("a chalkboard doesn't fit a smithy", !slots.CanFit(Chalkboard, out var why) && why != null);

        Fit(context, smithy, HammerSet);
        context.Check("a second hammer set doesn't fit", !slots.CanFit(HammerSet, out _));
        context.Check($"one of two tool slots is used: {slots.UsedSlots(UpgradeKind.Tool)}/{slots.SlotsFor(UpgradeKind.Tool)}",
            slots.UsedSlots(UpgradeKind.Tool) == 1 && slots.SlotsFor(UpgradeKind.Tool) == 2);

        Fit(context, smithy, Anvil);
        context.Check("the attachment slot is full", slots.UsedSlots(UpgradeKind.Attachment) == 1 && slots.SlotsFor(UpgradeKind.Attachment) == 1);
        // The list capitalises its first entry
        var inspect = slots.CompInspectStringExtra() ?? "";
        context.Check($"the inspect line lists both: {inspect}",
            inspect.IndexOf(HammerSet.label, System.StringComparison.OrdinalIgnoreCase) >= 0
            && inspect.IndexOf(Anvil.label, System.StringComparison.OrdinalIgnoreCase) >= 0);

        var spot = context.Build(Def("CraftingSpot"), 4, 0);
        context.Check("nothing here fits a crafting spot", !Slots(spot).Fits(HammerSet) && !Slots(spot).Fits(Anvil));
        return Task.CompletedTask;
    }

    // Each quality step scales the hammer set's +8%, measured as a ratio so the room and power parts cancel out
    private static Task WorkSpeedByQuality(
        ScenarioContext context
    )
    {
        var stat = StatDefOf.WorkTableWorkSpeedFactor;
        foreach (var (quality, expected) in new[]
                 {
                     (QualityCategory.Awful, 1.04f), (QualityCategory.Normal, 1.08f), (QualityCategory.Legendary, 1.16f)
                 })
        {
            var smithy = context.Build(Def("FueledSmithy"), 0, 0);
            var before = smithy.GetStatValue(stat);
            var item = Fit(context, smithy, HammerSet, quality);
            var ratio = smithy.GetStatValue(stat) / before;
            context.Check($"a {quality} hammer set makes work {ratio:F3}× as fast, expected {expected}", Near(ratio, expected));

            var explanation = stat.Worker.GetExplanationFull(StatRequest.For(smithy), stat.toStringNumberSense, smithy.GetStatValue(stat));
            context.Check("the stat explanation names the hammer set", explanation.Contains(HammerSet.LabelCap));

            Slots(smithy).TryRemove(item);
            context.Check($"removed, the bonus is gone: {smithy.GetStatValue(stat) / before:F3}", Near(smithy.GetStatValue(stat), before));
            smithy.Destroy();
        }

        return Task.CompletedTask;
    }

    // Wear tools work at full strength above half HP, then down to half strength at no HP
    private static Task ConditionScalesWearTools(
        ScenarioContext context
    )
    {
        var stat = StatDefOf.WorkTableWorkSpeedFactor;
        var smithy = context.Build(Def("FueledSmithy"), 0, 0);
        var before = smithy.GetStatValue(stat);
        var item = Fit(context, smithy, HammerSet);
        foreach (var (condition, expected) in new[] { (0.8f, 1.08f), (0.5f, 1.08f), (0.25f, 1.06f) })
        {
            item.HitPoints = Mathf.RoundToInt(item.MaxHitPoints * condition);
            Slots(smithy).Notify_Changed();
            var ratio = smithy.GetStatValue(stat) / before;
            context.Check($"at {condition:P0} HP the bonus is {ratio:F3}×, expected {expected}", Near(ratio, expected));
        }

        return Task.CompletedTask;
    }

    private static Task ResearchSpeed(
        ScenarioContext context
    )
    {
        var stat = StatDefOf.ResearchSpeedFactor;
        var bench = context.Build(Def("SimpleResearchBench"), 0, 0);
        var before = bench.GetStatValue(stat);
        Fit(context, bench, Chalkboard);
        var ratio = bench.GetStatValue(stat) / before;
        context.Check($"a chalkboard makes research {ratio:F3}× as fast, expected 1.08", Near(ratio, 1.08f));
        return Task.CompletedTask;
    }

    // Fitted items know where they are, but the bench doesn't expose them as its inner container, which is where vanilla
    // and Ingredient Staging look for ingredients a bench holds
    private static Task HeldAtBenchNotInteractable(
        ScenarioContext context
    )
    {
        var smithy = context.Build(Def("FueledSmithy"), 0, 0);
        var item = Fit(context, smithy, HammerSet);
        context.Check("the fitted item isn't spawned", !item.Spawned);
        context.Check($"its position is held at the bench: {item.PositionHeld}", item.PositionHeld == smithy.Position);
        context.Check("its map is held too", item.MapHeld == context.Map);
        context.Check("it counts as spawned through its parents", item.SpawnedOrAnyParentSpawned);
        context.Check("the bench's inner interactable container isn't the upgrades",
            smithy.TryGetInnerInteractableThingOwner() != Slots(smithy).Container.things);
        context.Check("haulers can't find it: it's not in the map's haulables",
            !context.Map.listerHaulables.ThingsPotentiallyNeedingHauling().Contains(item));
        return Task.CompletedTask;
    }

    private static Task Saved(
        ScenarioContext context
    )
    {
        var smithy = context.Build(Def("FueledSmithy"), 0, 0);
        Fit(context, smithy, HammerSet, QualityCategory.Excellent);
        var saved = Scribe.saver.DebugOutputFor(smithy);
        context.Check($"the bench saves its fitted items: {saved.Length} characters", saved.Contains("<fitted>") && saved.Contains("Ordo_HammerSet"));
        context.Check("with their quality", saved.Contains("Excellent"));
        return Task.CompletedTask;
    }

    private static Task DeconstructDrops(
        ScenarioContext context
    )
    {
        var smithy = context.Build(Def("FueledSmithy"), 0, 0);
        Fit(context, smithy, HammerSet);
        Fit(context, smithy, Anvil);
        smithy.Destroy(DestroyMode.Deconstruct);
        context.Check($"deconstructed, the bench drops its hammer set and anvil: {OnMap(context, HammerSet.thing)}, {OnMap(context, Anvil.thing)}",
            OnMap(context, HammerSet.thing) == 1 && OnMap(context, Anvil.thing) == 1);
        return Task.CompletedTask;
    }

    private static Task MinifyKeeps(
        ScenarioContext context
    )
    {
        var bench = context.Build(Def("SimpleResearchBench"), 0, 0);
        var stat = StatDefOf.ResearchSpeedFactor;
        Fit(context, bench, Chalkboard);
        var minified = bench.MakeMinified();
        context.Check("minified, the bench drops nothing", OnMap(context, Chalkboard.thing) == 0);
        context.Check("and still holds its chalkboard", Slots(bench).FittedItems.Count == 1);

        // Reinstalled as the install job does: out of the minified thing, then spawned
        minified.GetDirectlyHeldThings().Remove(bench);
        minified.Destroy();
        GenSpawn.Spawn(bench, context.Cell(4, 4), context.Map);
        context.Check("reinstalled, it still holds the chalkboard", Slots(bench).FittedItems.Count == 1);
        context.Check($"its item is held at the new position: {Slots(bench).FittedItems[0].PositionHeld}",
            Slots(bench).FittedItems[0].PositionHeld == bench.Position);
        context.Check($"and it still has the bonus: {Slots(bench).OffsetFor(stat):P0}", Near(Slots(bench).OffsetFor(stat), 0.08f));

        return Task.CompletedTask;
    }

    // A fitted item counts in colony wealth the same as it did lying in a stockpile
    private static Task CountsFittedItems(
        ScenarioContext context
    )
    {
        var watcher = context.Map.wealthWatcher;
        var smithy = context.Build(Def("FueledSmithy"), 0, 0);
        var item = CompUpgradeSlots.MakeItem(Anvil, QualityCategory.Normal);
        GenSpawn.Spawn(item, context.Cell(3, 3), context.Map);
        watcher.ForceRecount();
        var lying = watcher.WealthItems;

        context.Check("the anvil is fitted", Slots(smithy).TryFit(item));
        watcher.ForceRecount();
        var fitted = watcher.WealthItems;
        context.Check($"item wealth is the same fitted as lying on the ground: {lying:F0} then {fitted:F0}, anvil worth {item.MarketValue:F0}",
            Mathf.Abs(lying - fitted) < 1f && item.MarketValue > 0f);
        return Task.CompletedTask;
    }
}
