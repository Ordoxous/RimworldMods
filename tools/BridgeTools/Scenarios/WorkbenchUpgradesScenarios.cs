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
        new("wealth_counts_fitted_items", "wealth", CountsFittedItems),
        new("slots_match_tier_and_tab", "slots", SlotsMatchTierAndTab),
        new("slots_wanted_and_satisfied", "slots", WantedAndSatisfied),
        new("slots_one_upgrade_per_bench", "slots", OneUpgradePerBench),
        new("slots_min_quality_and_condition", "slots", MinQualityAndCondition),
        new("slots_dev_satisfy_swaps", "slots", DevSatisfySwaps),
        new("slots_saved", "slots", SlotsSaved),
        new("jobs_hauler_fits_best_wanted_tool", "jobs", HaulerFitsBestWantedTool),
        new("jobs_constructor_installs_attachment", "jobs", ConstructorInstallsAttachment),
        new("jobs_worn_tool_swapped_for_spare", "jobs", WornToolSwappedForSpare),
        new("jobs_unwanted_taken_out", "jobs", UnwantedTakenOut),
        new("jobs_forbidden_items_ignored", "jobs", ForbiddenItemsIgnored),
        new("jobs_alert_when_unavailable", "jobs", AlertWhenUnavailable),
        new("wear_by_work_and_quality", "wear", WearByWorkAndQuality),
        new("wear_from_finished_bills", "wear", WearFromFinishedBills),
        new("wear_research_in_batches", "wear", ResearchInBatches),
        new("wear_out_destroys_and_refits", "wear", WearOutDestroysAndRefits),
        new("wear_charges_used_up", "wear", ChargesUsedUp),
        new("product_patches", "product", ProductPatches),
        new("product_quality_raised_and_capped", "product", QualityRaisedAndCapped),
        new("product_smelting_yield", "product", SmeltingYield),
        new("product_food_poisoning_reduced", "product", FoodPoisoningReduced),
        new("breakdown_only_powered_attachments", "breakdown", OnlyPoweredAttachments),
        new("breakdown_no_bonus_and_alert", "breakdown", NoBonusAndAlert),
        new("breakdown_constructor_repairs", "breakdown", ConstructorRepairs),
        new("mod_constructor_delivers_and_builds", "mod", DeliversAndBuilds),
        new("mod_removed_refunds_half", "mod", RemovedRefundsHalf),
        new("mod_changed_wish_returns_deliveries", "mod", ChangedWishReturnsDeliveries),
        new("mod_deconstruct_refunds", "mod", DeconstructRefunds),
        new("mod_fuel_factor", "mod", FuelFactorScenario),
        new("mod_power_factor", "mod", PowerFactorScenario),
        new("mod_no_butchery_blood", "mod", NoButcheryBlood),
        new("catalogue_complete", "catalogue", CatalogueComplete),
        new("catalogue_tool_rack_adds_slot", "catalogue", ToolRackAddsSlot),
        new("catalogue_reinforced_frame", "catalogue", ReinforcedFrame),
        new("bill_skill_requirement_offset", "bill", SkillRequirementOffsetScenario),
        new("bill_ingredient_cost", "bill", IngredientCostScenario),
        new("bill_cleanroom_needs_clean_room", "bill", CleanroomNeedsCleanRoom),
        new("bill_gestation_speed", "bill", GestationSpeedScenario, requiresMod: "ludeon.rimworld.biotech"),
        new("compat_staging_keeps_its_container", "compat", StagingKeepsItsContainer, requiresMod: "ordo.ingredientstaging"),
        new("compat_staging_stages_lowered_count", "compat", StagingStagesLoweredCount, requiresMod: "ordo.ingredientstaging")
    };

    private static WorkbenchUpgradeDef ExtraBurner => Upgrade("Ordo_ExtraBurner");

    private static WorkbenchUpgradeDef RefractoryLining => Upgrade("Ordo_RefractoryLining");

    private static WorkbenchUpgradeDef DrainageChannel => Upgrade("Ordo_DrainageChannel");

    private static int SteelOnSite(
        ScenarioContext context
    ) => context.Map.listerThings.ThingsOfDef(ThingDefOf.Steel)
        .Where(thing => thing.Position.InHorDistOf(context.Cell(0, 0), StageSites.Radius)).Sum(thing => thing.stackCount);

    private static UpgradeSlot ModSlot(
        Thing bench
    ) => Slots(bench).SlotsOf(UpgradeKind.Modification).First();

    private static WorkbenchUpgradeDef PowerHammer => Upgrade("Ordo_PowerHammer");

    private static WorkbenchUpgradeDef RangeHood => Upgrade("Ordo_RangeHood");

    // Runs action as if pawn were working the bill: product effects find the bench through the crafter's current bill
    private static void AsIfWorking(
        Pawn pawn,
        Bill bill,
        System.Action action
    )
    {
        var job = JobMaker.MakeJob(JobDefOf.DoBill, (Thing)bill.billStack.billGiver);
        job.bill = bill;
        var previous = pawn.jobs.curJob;
        pawn.jobs.curJob = job;
        try
        {
            action();
        }
        finally
        {
            pawn.jobs.curJob = previous;
        }
    }

    private static Bill_Production BillFor(
        Building_WorkTable bench,
        System.Func<RecipeDef, bool> which
    )
    {
        var bill = (Bill_Production)bench.def.AllRecipes.First(which).MakeNewBill();
        bench.BillStack.AddBill(bill);
        return bill;
    }

    private static WorkbenchUpgradeDef Crucible => Upgrade("Ordo_Crucible");

    // An upgrade item lying on the stage, as made at the given quality and condition. The stage's cleanup destroys every
    // item on its site.
    private static Thing PlaceItem(
        ScenarioContext context,
        WorkbenchUpgradeDef upgrade,
        QualityCategory quality,
        int x,
        int z,
        float condition = 1f
    )
    {
        var item = CompUpgradeSlots.MakeItem(upgrade, quality);
        item.HitPoints = Mathf.Max(1, Mathf.RoundToInt(item.MaxHitPoints * condition));
        GenSpawn.Spawn(item, context.Cell(x, z), context.Map);
        return item;
    }

    private static UpgradeSlot ToolSlot(
        Thing bench
    ) => Slots(bench).SlotsOf(UpgradeKind.Tool).First();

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

    private static Task SlotsMatchTierAndTab(
        ScenarioContext context
    )
    {
        var smithy = context.Build(Def("FueledSmithy"), 0, 0);
        var slots = Slots(smithy);
        context.Check($"a fueled smithy has 2 tool, 1 attachment and 1 modification slots: {slots.Slots.Count}",
            slots.SlotsOf(UpgradeKind.Tool).Count() == 2 && slots.SlotsOf(UpgradeKind.Attachment).Count() == 1
                                                          && slots.SlotsOf(UpgradeKind.Modification).Count() == 1);
        context.Check("a new bench's slots want nothing and are all satisfied", slots.Slots.All(slot => slot.WantsEmpty) && slots.AllSatisfied);

        foreach (var defName in new[] { "FueledSmithy", "SimpleResearchBench", "Campfire", "CraftingSpot", "HiTechResearchBench" })
        {
            var tabs = Def(defName).inspectorTabsResolved ?? new List<InspectTabBase>();
            context.Check($"{defName} has the Upgrades tab", tabs.Any(tab => tab is ITab_Upgrades));
        }

        foreach (var defName in new[] { "FueledSmithy", "Campfire", "CraftingSpot" })
        {
            context.Check($"{defName} keeps its bills tab", Def(defName).inspectorTabsResolved.Any(tab => tab is ITab_Bills));
        }

        return Task.CompletedTask;
    }

    // Fitting into an empty slot makes it want what it got; asking for something else leaves it unsatisfied
    private static Task WantedAndSatisfied(
        ScenarioContext context
    )
    {
        var smithy = context.Build(Def("FueledSmithy"), 0, 0);
        var slots = Slots(smithy);
        var item = Fit(context, smithy, HammerSet);
        var slot = slots.Slots.First(s => s.item == item);
        context.Check("the hammer set's slot now wants a hammer set", slot.wanted == HammerSet && slot.Satisfied);

        slot.wanted = null;
        context.Check("wanting it empty, the slot isn't satisfied", !slot.Satisfied && !slots.AllSatisfied);
        slot.wantBest = true;
        context.Check("wanting the best tool, any acceptable tool satisfies it", slot.Satisfied);

        var attachment = slots.SlotsOf(UpgradeKind.Attachment).First();
        attachment.wanted = Anvil;
        context.Check("an attachment slot wanting an anvil isn't satisfied while empty", !attachment.Satisfied);

        var modification = slots.SlotsOf(UpgradeKind.Modification).First();
        context.Check("the empty modification slot is satisfied", modification.Satisfied);

        slots.TryRemove(item);
        context.Check("removed, the hammer set's slot wants nothing again", slot.WantsEmpty && slot.Satisfied);
        return Task.CompletedTask;
    }

    private static Task OneUpgradePerBench(
        ScenarioContext context
    )
    {
        var smithy = context.Build(Def("FueledSmithy"), 0, 0);
        var slots = Slots(smithy);
        var tools = slots.SlotsOf(UpgradeKind.Tool).ToList();
        tools[0].wanted = HammerSet;
        context.Check("with a hammer set wanted in one slot, the other can't want one too",
            !slots.CanWant(tools[1], HammerSet, out var reason) && reason != null);
        context.Check("a tool slot can't want an attachment", !slots.CanWant(tools[1], Anvil, out _));
        context.Check("a smithy can't want a chalkboard", !slots.CanWant(slots.SlotsOf(UpgradeKind.Attachment).First(), Chalkboard, out _));
        context.Check("the attachment slot can want an anvil", slots.CanWant(slots.SlotsOf(UpgradeKind.Attachment).First(), Anvil, out _));
        context.Check("the smithy's tool candidates are all tools that list it",
            slots.Candidates(UpgradeKind.Tool).Contains(HammerSet) && slots.Candidates(UpgradeKind.Tool).All(upgrade => upgrade.kind == UpgradeKind.Tool && upgrade.Fits(smithy.def, 1)));
        return Task.CompletedTask;
    }

    private static Task MinQualityAndCondition(
        ScenarioContext context
    )
    {
        var smithy = context.Build(Def("FueledSmithy"), 0, 0);
        var slots = Slots(smithy);
        var item = Fit(context, smithy, HammerSet);
        var slot = slots.Slots.First(s => s.item == item);
        slot.minQuality = QualityCategory.Good;
        context.Check("a Normal hammer set doesn't satisfy a slot wanting Good or better", !slot.Satisfied);
        slot.minQuality = QualityCategory.Normal;
        context.Check("it does when Normal is enough", slot.Satisfied);

        item.HitPoints = Mathf.RoundToInt(item.MaxHitPoints * 0.2f);
        context.Check("at 20% HP it doesn't satisfy the default 25% minimum", !slot.Satisfied);
        slot.minCondition = 0f;
        context.Check("with no minimum condition it does", slot.Satisfied);
        return Task.CompletedTask;
    }

    // As the fitting jobs will: an unwanted item comes out, a wanted one is made and fitted at the minimum quality
    private static Task DevSatisfySwaps(
        ScenarioContext context
    )
    {
        var smithy = context.Build(Def("FueledSmithy"), 0, 0);
        var slots = Slots(smithy);
        var item = Fit(context, smithy, HammerSet);
        var slot = slots.Slots.First(s => s.item == item);
        slot.minQuality = QualityCategory.Excellent;
        slots.SlotsOf(UpgradeKind.Attachment).First().wanted = Anvil;
        slots.DevSatisfyAll();

        context.Check("every slot is satisfied", slots.AllSatisfied);
        context.Check("the Normal hammer set was swapped out onto the map", item.Spawned && OnMap(context, HammerSet.thing) == 1);
        context.Check($"for an Excellent one: {slot.item?.LabelCap}",
            slot.item != null && slot.item.TryGetQuality(out var quality) && quality == QualityCategory.Excellent);
        context.Check("and an anvil is fitted", slots.SlotsOf(UpgradeKind.Attachment).First().Fitted == Anvil);
        return Task.CompletedTask;
    }

    private static Task SlotsSaved(
        ScenarioContext context
    )
    {
        var smithy = context.Build(Def("FueledSmithy"), 0, 0);
        var slots = Slots(smithy);
        Fit(context, smithy, HammerSet);
        var attachment = slots.SlotsOf(UpgradeKind.Attachment).First();
        attachment.wanted = Anvil;
        attachment.minQuality = QualityCategory.Masterwork;
        var saved = Scribe.saver.DebugOutputFor(smithy);
        context.Check($"the bench saves its slots: {saved.Length} characters", saved.Contains("<slots>") && saved.Contains("<wanted>Ordo_Anvil</wanted>"));
        context.Check("with their minimum quality", saved.Contains("<minQuality>Masterwork</minQuality>"));
        context.Check("and a reference from the tool slot to its fitted item", saved.Contains("<item>Thing_Ordo_HammerSet"));
        return Task.CompletedTask;
    }

    // Of a Poor and a Good hammer set, the hauler brings the Good one; the Poor one stays where it was
    private static async Task HaulerFitsBestWantedTool(
        ScenarioContext context
    )
    {
        var smithy = context.Build(Def("FueledSmithy"), 0, 0);
        var slot = ToolSlot(smithy);
        slot.wanted = HammerSet;
        var poor = PlaceItem(context, HammerSet, QualityCategory.Poor, -8, 8);
        var good = PlaceItem(context, HammerSet, QualityCategory.Good, 8, 8);
        context.Worker(0, -6, WorkTypeDefOf.Hauling);
        await context.Until("a hauler fits a hammer set", () => slot.item != null, 3000);
        context.Check($"it's the Good one: {slot.item?.LabelCap}", slot.item == good);
        context.Check("the slot is satisfied", slot.Satisfied);
        context.Check("the Poor one is still on the map", poor.Spawned);
    }

    // Attachments are construction work: a hauler leaves the anvil alone, a constructor fits it
    private static async Task ConstructorInstallsAttachment(
        ScenarioContext context
    )
    {
        var smithy = context.Build(Def("FueledSmithy"), 0, 0);
        var slot = Slots(smithy).SlotsOf(UpgradeKind.Attachment).First();
        slot.wanted = Anvil;
        var anvil = PlaceItem(context, Anvil, QualityCategory.Normal, -8, 8);
        context.Worker(0, -6, WorkTypeDefOf.Hauling);
        await context.Step(1200);
        context.Check("a hauler doesn't fit an anvil", slot.item == null && anvil.Spawned);
        context.Worker(4, -6, WorkTypeDefOf.Construction);
        await context.Until("a constructor fits the anvil", () => slot.item == anvil, 4000);
        context.Check("the slot is satisfied", slot.Satisfied);
    }

    // A tool below the minimum condition keeps working until a spare turns up, then is swapped and left by the bench
    private static async Task WornToolSwappedForSpare(
        ScenarioContext context
    )
    {
        var smithy = context.Build(Def("FueledSmithy"), 0, 0);
        var slot = ToolSlot(smithy);
        var worn = CompUpgradeSlots.MakeItem(HammerSet, QualityCategory.Normal);
        worn.HitPoints = Mathf.RoundToInt(worn.MaxHitPoints * 0.2f);
        Slots(smithy).TryFit(worn, slot);
        context.Check("at 20% HP the hammer set is below the slot's 25% minimum", !slot.Satisfied);
        context.Worker(0, -6, WorkTypeDefOf.Hauling);
        await context.Step(900);
        context.Check("with no spare, the worn one stays fitted", slot.item == worn);

        var spare = PlaceItem(context, HammerSet, QualityCategory.Normal, 8, 8, 0.9f);
        await context.Until("the hauler swaps in the spare", () => slot.item == spare, 3000);
        context.Check("the worn one was taken out", !Slots(smithy).FittedItems.Contains(worn) && worn.SpawnedOrAnyParentSpawned);
        context.Check("the slot is satisfied", slot.Satisfied);
    }

    private static async Task UnwantedTakenOut(
        ScenarioContext context
    )
    {
        var smithy = context.Build(Def("FueledSmithy"), 0, 0);
        var slot = ToolSlot(smithy);
        var item = Fit(context, smithy, HammerSet);
        slot.wanted = null;
        context.Worker(0, -6, WorkTypeDefOf.Hauling);
        await context.Until("a hauler takes the hammer set out", () => slot.item == null, 3000);
        context.Check("it's back on the map", item.SpawnedOrAnyParentSpawned && !Slots(smithy).FittedItems.Contains(item));
        context.Check("the slot is satisfied, empty", slot.Satisfied && slot.WantsEmpty);
    }

    private static async Task ForbiddenItemsIgnored(
        ScenarioContext context
    )
    {
        var smithy = context.Build(Def("FueledSmithy"), 0, 0);
        var slot = ToolSlot(smithy);
        slot.wanted = HammerSet;
        var item = PlaceItem(context, HammerSet, QualityCategory.Normal, 8, 8);
        item.SetForbidden(true, false);
        context.Worker(0, -6, WorkTypeDefOf.Hauling);
        await context.Step(1200);
        context.Check("a forbidden hammer set isn't fitted", slot.item == null && item.Spawned);
        item.SetForbidden(false, false);
        await context.Until("allowed, it's fitted", () => slot.item == item, 3000);
    }

    private static Task AlertWhenUnavailable(
        ScenarioContext context
    )
    {
        var smithy = context.Build(Def("FueledSmithy"), 0, 0);
        var alert = new Alert_UpgradeUnavailable();
        context.Check("a bench wanting nothing raises no alert", !alert.GetReport().AllCulprits.Contains(smithy));

        Slots(smithy).SlotsOf(UpgradeKind.Attachment).First().wanted = Anvil;
        context.Check("wanting an anvil that's nowhere raises the alert", alert.GetReport().AllCulprits.Contains(smithy));
        context.Check($"its explanation names the bench and the anvil: {alert.GetExplanation()}",
            alert.GetExplanation().ToString().IndexOf(Anvil.label, System.StringComparison.OrdinalIgnoreCase) >= 0);

        var anvil = PlaceItem(context, Anvil, QualityCategory.Normal, 8, 8);
        context.Check("with an anvil on the map, it clears", !alert.GetReport().AllCulprits.Contains(smithy));
        anvil.SetForbidden(true, false);
        context.Check("forbidden, the anvil doesn't count", alert.GetReport().AllCulprits.Contains(smithy));
        return Task.CompletedTask;
    }

    // The hammer set wears 0.08 HP per 1,000 work at Normal quality, half that at Legendary
    private static Task WearByWorkAndQuality(
        ScenarioContext context
    )
    {
        foreach (var (quality, expected) in new[] { (QualityCategory.Normal, 10), (QualityCategory.Legendary, 5), (QualityCategory.Awful, 15) })
        {
            var smithy = context.Build(Def("FueledSmithy"), 0, 0);
            var item = Fit(context, smithy, HammerSet, quality);
            var before = item.HitPoints;
            UpgradeWear.Notify_WorkDone(Slots(smithy), 125000f, 0);
            context.Check($"125,000 work wears a {quality} hammer set {before - item.HitPoints} HP, expected {expected}", before - item.HitPoints == expected);
            smithy.Destroy();
        }

        var anvilBench = context.Build(Def("FueledSmithy"), 0, 0);
        var anvil = Fit(context, anvilBench, Anvil);
        var anvilHp = anvil.HitPoints;
        UpgradeWear.Notify_WorkDone(Slots(anvilBench), 1000000f, 10);
        context.Check("an anvil never wears", anvil.HitPoints == anvilHp);
        return Task.CompletedTask;
    }

    // A finished bill at the bench wears its tools by the recipe's work, through the mod's patch
    private static Task WearFromFinishedBills(
        ScenarioContext context
    )
    {
        var smithy = (Building_WorkTable)context.Build(Def("FueledSmithy"), 0, 0);
        var item = Fit(context, smithy, HammerSet);
        var recipe = smithy.def.AllRecipes.First(r => r.workAmount > 0 || r.ProducedThingDef != null);
        var bill = (Bill_Production)recipe.MakeNewBill();
        smithy.BillStack.AddBill(bill);
        var itemComp = item.TryGetComp<CompUpgradeItem>();
        var debt = itemComp.wearDebt;
        var hp = item.HitPoints;
        bill.Notify_IterationCompleted(context.Colonist(4, 4), new List<Thing>());
        context.Check($"finishing a {recipe.defName} bill wore the hammer set: debt {debt:F3} -> {itemComp.wearDebt:F3}, HP {hp} -> {item.HitPoints}",
            itemComp.wearDebt > debt || item.HitPoints < hp);
        return Task.CompletedTask;
    }

    // Research work arrives every tick, so it's applied once 250 has built up
    private static Task ResearchInBatches(
        ScenarioContext context
    )
    {
        var smithy = context.Build(Def("FueledSmithy"), 0, 0);
        var item = Fit(context, smithy, HammerSet);
        var itemComp = item.TryGetComp<CompUpgradeItem>();
        Slots(smithy).Notify_ResearchWork(200f);
        context.Check("200 research work isn't applied yet", itemComp.wearDebt == 0f);
        Slots(smithy).Notify_ResearchWork(100f);
        context.Check($"at 300 it is: debt {itemComp.wearDebt:F4}", Near(itemComp.wearDebt, 0.08f * 0.3f));

        var patched = HarmonyLib.Harmony.GetPatchInfo(AccessTools.Method(typeof(ResearchManager), nameof(ResearchManager.ResearchPerformed)));
        context.Check("research has the mod's postfix", patched?.Postfixes.Any(patch => patch.owner == ModId) == true);
        return Task.CompletedTask;
    }

    // Worn to nothing, the hammer set is destroyed; its slot still wants one, so a hauler fits the spare
    private static async Task WearOutDestroysAndRefits(
        ScenarioContext context
    )
    {
        var smithy = context.Build(Def("FueledSmithy"), 0, 0);
        var slot = ToolSlot(smithy);
        var item = CompUpgradeSlots.MakeItem(HammerSet, QualityCategory.Normal);
        item.HitPoints = 1;
        Slots(smithy).TryFit(item, slot);
        UpgradeWear.Notify_WorkDone(Slots(smithy), 20000f, 0);
        context.Check("the worn-out hammer set is destroyed", item.Destroyed);
        context.Check("its slot is empty but still wants a hammer set", slot.item == null && slot.wanted == HammerSet && !slot.Satisfied);
        context.Check("and the bonus is gone", Near(Slots(smithy).OffsetFor(StatDefOf.WorkTableWorkSpeedFactor), 0f));

        var spare = PlaceItem(context, HammerSet, QualityCategory.Normal, 8, 8);
        context.Worker(0, -6, WorkTypeDefOf.Hauling);
        await context.Until("a hauler fits the spare", () => slot.item == spare, 3000);
    }

    // A Normal crucible has 20 charges, one per bill; used up, it's destroyed and its slot still wants one
    private static Task ChargesUsedUp(
        ScenarioContext context
    )
    {
        var smelter = context.Build(Def("ElectricSmelter"), 0, 0);
        var item = Fit(context, smelter, Crucible);
        var itemComp = item.TryGetComp<CompUpgradeItem>();
        context.Check($"a Normal crucible starts with 20 charges: {itemComp.Charges}", itemComp.Charges == 20);
        UpgradeWear.Notify_WorkDone(Slots(smelter), 1000f, 5);
        context.Check($"5 bills use 5: {itemComp.Charges}", itemComp.Charges == 15);
        context.Check("work alone uses none", item.HitPoints == item.MaxHitPoints);
        UpgradeWear.Notify_WorkDone(Slots(smelter), 1000f, 15);
        context.Check("15 more use it up and destroy it", item.Destroyed);
        var slot = Slots(smelter).SlotsOf(UpgradeKind.Tool).First();
        context.Check("its slot still wants a crucible", slot.item == null && slot.wanted == Crucible);
        context.Check("a Legendary crucible has 40", CompUpgradeSlots.MakeItem(Crucible, QualityCategory.Legendary).TryGetComp<CompUpgradeItem>().Charges == 40);
        return Task.CompletedTask;
    }

    private static Task ProductPatches(
        ScenarioContext context
    )
    {
        bool Has(
            System.Reflection.MethodBase method,
            System.Func<HarmonyLib.Patches, IEnumerable<Patch>> kind
        ) => method != null && HarmonyLib.Harmony.GetPatchInfo(method) is { } info && kind(info).Any(patch => patch.owner == ModId);

        context.Check("PostProcessProduct has the prefix and finalizer",
            Has(AccessTools.Method(typeof(GenRecipe), "PostProcessProduct"), info => info.Prefixes)
            && Has(AccessTools.Method(typeof(GenRecipe), "PostProcessProduct"), info => info.Finalizers));
        context.Check("quality generation has the postfix",
            Has(AccessTools.Method(typeof(QualityUtility), nameof(QualityUtility.GenerateQualityCreatedByPawn), new[] { typeof(Pawn), typeof(SkillDef), typeof(bool) }),
                info => info.Postfixes));
        context.Check("MakeRecipeProducts has the postfix", Has(AccessTools.Method(typeof(GenRecipe), nameof(GenRecipe.MakeRecipeProducts)), info => info.Postfixes));
        context.Check("food poisoning has the postfix",
            Has(AccessTools.Method(typeof(CompFoodPoisonable), nameof(CompFoodPoisonable.Notify_RecipeProduced)), info => info.Postfixes));
        return Task.CompletedTask;
    }

    // A Legendary hammer set (+0.3) and Legendary anvil (+0.6) raise a smith's weapons by about 0.9 of a level on average,
    // through the real product path; never to Legendary
    private static Task QualityRaisedAndCapped(
        ScenarioContext context
    )
    {
        const int Crafts = 400;
        var smithy = (Building_WorkTable)context.Build(Def("FueledSmithy"), 0, 0);
        var bill = BillFor(smithy, recipe => recipe.ProducedThingDef?.HasComp(typeof(CompQuality)) == true && recipe.ProducedThingDef.MadeFromStuff);
        var smith = context.Colonist(4, 4);
        smith.skills.GetSkill(SkillDefOf.Crafting).Level = 8;
        var steel = ThingMaker.MakeThing(ThingDefOf.Steel);
        steel.stackCount = 100;

        float AverageQuality(
            out int legendary
        )
        {
            var total = 0;
            var top = 0;
            AsIfWorking(smith, bill, () =>
            {
                for (var i = 0; i < Crafts; i++)
                {
                    foreach (var product in GenRecipe.MakeRecipeProducts(bill.recipe, smith, new List<Thing> { steel }, steel, smithy))
                    {
                        var thing = product.GetInnerIfMinified();
                        if (thing.TryGetQuality(out var quality))
                        {
                            total += (int)quality;
                            top += quality == QualityCategory.Legendary ? 1 : 0;
                        }
                    }
                }
            });
            legendary = top;
            return total / (float)Crafts;
        }

        var bare = AverageQuality(out _);
        Fit(context, smithy, HammerSet, QualityCategory.Legendary);
        Fit(context, smithy, Anvil, QualityCategory.Legendary);
        context.Check($"the bench's quality bonus is 0.9: {Slots(smithy).QualityBonusFor(bill.recipe.ProducedThingDef):F2}",
            Near(Slots(smithy).QualityBonusFor(bill.recipe.ProducedThingDef), 0.9f));
        var upgraded = AverageQuality(out var legendary);
        context.Check($"{bill.recipe.ProducedThingDef.defName} averages {upgraded - bare:+0.00} levels: {bare:F2} bare, {upgraded:F2} upgraded",
            upgraded - bare is > 0.65f and < 1.05f);
        context.Check($"none came out Legendary: {legendary}", legendary == 0);
        return Task.CompletedTask;
    }

    // A Legendary crucible (+20%) raises what smelting a weapon gives back; other recipes at the smelter are unchanged
    private static Task SmeltingYield(
        ScenarioContext context
    )
    {
        const int Smelts = 200;
        var smelter = (Building_WorkTable)context.Build(Def("ElectricSmelter"), 0, 0);
        var bill = BillFor(smelter, recipe => recipe.specialProducts?.Contains(SpecialProductType.Smelted) == true);
        var smith = context.Colonist(4, 4);
        var knifeDef = DefDatabase<ThingDef>.GetNamed("MeleeWeapon_Knife");

        int Recovered()
        {
            var total = 0;
            AsIfWorking(smith, bill, () =>
            {
                for (var i = 0; i < Smelts; i++)
                {
                    var knife = ThingMaker.MakeThing(knifeDef, ThingDefOf.Steel);
                    total += GenRecipe.MakeRecipeProducts(bill.recipe, smith, new List<Thing> { knife }, knife, smelter).Sum(product => product.stackCount);
                }
            });
            return total;
        }

        var bare = Recovered();
        Fit(context, smelter, Crucible, QualityCategory.Legendary);
        var upgraded = Recovered();
        var ratio = upgraded / (float)bare;
        context.Check($"smelting {Smelts} knives gives {ratio:F3}× the steel ({bare} to {upgraded}), expected about 1.2", ratio is > 1.15f and < 1.25f);
        context.Check("the crucible only affects smelting", Near(Slots(smelter).YieldFor(DefDatabase<RecipeDef>.AllDefs.First(r => r.specialProducts.NullOrEmpty())), 0f));
        return Task.CompletedTask;
    }

    // A Normal range hood makes a poisoned meal safe 30% of the time
    private static Task FoodPoisoningReduced(
        ScenarioContext context
    )
    {
        const int Meals = 1000;
        var stove = (Building_WorkTable)context.Build(Def("FueledStove"), 0, 0);
        var bill = BillFor(stove, recipe => recipe.ProducedThingDef?.HasComp(typeof(CompFoodPoisonable)) == true);
        var cook = context.Colonist(4, 4);
        Fit(context, stove, RangeHood);
        context.Check($"the stove's reduction is 30%: {Slots(stove).FoodPoisonReduction:P0}", Near(Slots(stove).FoodPoisonReduction, 0.3f));

        var cleared = 0;
        var control = 0;
        AsIfWorking(cook, bill, () =>
        {
            for (var i = 0; i < Meals; i++)
            {
                // The same draw with no mod code in it, to tell a skewed random stream from a bug
                control += Rand.Chance(0.3f) ? 1 : 0;
                var meal = ThingMaker.MakeThing(bill.recipe.ProducedThingDef);
                var poison = meal.TryGetComp<CompFoodPoisonable>();
                poison.SetPoisoned(FoodPoisonCause.FilthyKitchen);
                ProductEffectPatches.FoodPoison_Postfix(poison, cook);
                cleared += poison.PoisonPercent <= 0f ? 1 : 0;
            }
        });
        context.Check($"{cleared} of {Meals} poisoned meals were made safe, expected about 300 (a plain 30% draw in the same loop gave {control})", cleared is > 240 and < 360);
        return Task.CompletedTask;
    }

    // 400,000 checks of 250 ticks is about 7 mean times between breakdowns: the powered bench's power hammer breaks down
    // (missing that has odds under 0.1%); an unpowered one's, and an anvil, never do
    private static Task OnlyPoweredAttachments(
        ScenarioContext context
    )
    {
        var powered = context.Build(Def("ElectricSmithy"), -4, 0, powered: true);
        var unpowered = context.Build(Def("ElectricSmithy"), 4, 0);
        Stage.Power(unpowered, false);
        var anvilBench = context.Build(Def("FueledSmithy"), 0, 5);
        var hammer = Fit(context, powered, PowerHammer);
        var idle = Fit(context, unpowered, PowerHammer);
        var anvil = Fit(context, anvilBench, Anvil);
        var tracker = UpgradeTracker.For(context.Map);
        for (var i = 0; i < 400000 && !hammer.TryGetComp<CompUpgradeItem>().broken; i++)
        {
            UpgradeBreakdown.Tick(tracker);
        }

        context.Check("the powered bench's power hammer broke down", hammer.TryGetComp<CompUpgradeItem>().broken);
        context.Check("the unpowered bench's didn't", !idle.TryGetComp<CompUpgradeItem>().broken);
        context.Check("the anvil, which doesn't break down, didn't", !anvil.TryGetComp<CompUpgradeItem>().broken);
        return Task.CompletedTask;
    }

    private static Task NoBonusAndAlert(
        ScenarioContext context
    )
    {
        var smithy = context.Build(Def("ElectricSmithy"), 0, 0, powered: true);
        var hammer = Fit(context, smithy, PowerHammer);
        var slots = Slots(smithy);
        var stat = StatDefOf.WorkTableWorkSpeedFactor;
        context.Check($"working, the power hammer gives +30%: {slots.OffsetFor(stat):P0}", Near(slots.OffsetFor(stat), 0.3f));
        var alert = new Alert_UpgradeBrokenDown();
        context.Check("no alert while it works", !alert.GetReport().AllCulprits.Contains(smithy));

        UpgradeBreakdown.BreakDown(slots, slots.Slots.First(slot => slot.item == hammer));
        context.Check($"broken down, it gives nothing: {slots.OffsetFor(stat):P0}", Near(slots.OffsetFor(stat), 0f));
        context.Check("the alert names the bench", alert.GetReport().AllCulprits.Contains(smithy));
        context.Check("the slot still counts as holding what's wanted", slots.Slots.First(slot => slot.item == hammer).Satisfied);
        return Task.CompletedTask;
    }

    // A constructor brings a component and repairs it; a failed attempt (by skill) is tried again
    private static async Task ConstructorRepairs(
        ScenarioContext context
    )
    {
        var smithy = context.Build(Def("ElectricSmithy"), 0, 0, powered: true);
        var hammer = Fit(context, smithy, PowerHammer);
        var slots = Slots(smithy);
        UpgradeBreakdown.BreakDown(slots, slots.Slots.First(slot => slot.item == hammer));
        context.Place(ThingDefOf.ComponentIndustrial, 8, 8, stackCount: 5);
        var constructor = context.Worker(0, -6, WorkTypeDefOf.Construction);
        constructor.skills.GetSkill(SkillDefOf.Construction).Level = 10;
        await context.Until("a constructor repairs the power hammer", () => !hammer.TryGetComp<CompUpgradeItem>().broken, 8000);
        var left = context.Map.listerThings.ThingsOfDef(ThingDefOf.ComponentIndustrial).Where(t => t.Position.InHorDistOf(context.Cell(0, 0), StageSites.Radius)).Sum(t => t.stackCount);
        context.Check($"it used components: {5 - left} of 5", left < 5);
        context.Check("the bonus is back", Near(slots.OffsetFor(StatDefOf.WorkTableWorkSpeedFactor), 0.3f));
    }

    // An extra burner costs 50 steel: a constructor delivers it from an 80 stack, then builds; 30 are left
    private static async Task DeliversAndBuilds(
        ScenarioContext context
    )
    {
        var stove = context.Build(Def("FueledStove"), 0, 0);
        var slot = ModSlot(stove);
        slot.wanted = ExtraBurner;
        context.Place(ThingDefOf.Steel, 8, 8, stackCount: 75);
        context.Place(ThingDefOf.Steel, 9, 8, stackCount: 5);
        context.Worker(0, -6, WorkTypeDefOf.Construction);
        await context.Until("a constructor builds the extra burner", () => slot.built == ExtraBurner, 6000);
        context.Check($"it used 50 steel: {SteelOnSite(context)} of 80 left", SteelOnSite(context) == 30);
        context.Check("the slot is satisfied and holds nothing delivered", slot.Satisfied && slot.delivered.Count == 0);
        context.Check($"the stove is 20% faster: {Slots(stove).OffsetFor(StatDefOf.WorkTableWorkSpeedFactor):P0}",
            Near(Slots(stove).OffsetFor(StatDefOf.WorkTableWorkSpeedFactor), 0.2f));
    }

    private static async Task RemovedRefundsHalf(
        ScenarioContext context
    )
    {
        var stove = context.Build(Def("FueledStove"), 0, 0);
        var slot = ModSlot(stove);
        context.Check("the burner is built", Slots(stove).TryAddModification(ExtraBurner, slot));
        slot.wanted = null;
        context.Worker(0, -6, WorkTypeDefOf.Construction);
        await context.Until("a constructor takes the burner off", () => slot.built == null, 4000);
        context.Check($"half its 50 steel came back: {SteelOnSite(context)}", SteelOnSite(context) == 25);
    }

    // 20 steel delivered toward a burner, then the player wants nothing: the 20 come back
    private static async Task ChangedWishReturnsDeliveries(
        ScenarioContext context
    )
    {
        var stove = context.Build(Def("FueledStove"), 0, 0);
        var slot = ModSlot(stove);
        slot.wanted = ExtraBurner;
        var steel = context.Place(ThingDefOf.Steel, 8, 8, stackCount: 20);
        ModificationWork.Deliver(Slots(stove), slot, steel);
        context.Check($"20 steel delivered: {slot.delivered.Values.Sum()}", slot.delivered.Values.Sum() == 20 && SteelOnSite(context) == 0);
        context.Check($"the tab shows the materials: {string.Join(" | ", Slots(stove).Slots.Select(s => s.delivered.Count))}", slot.deliveredFor == ExtraBurner);

        slot.wanted = null;
        context.Worker(0, -6, WorkTypeDefOf.Construction);
        await context.Until("the delivered steel comes back, with no colonist needed", () => SteelOnSite(context) == 20, 600);
        context.Check("nothing is left delivered", slot.delivered.Count == 0);
    }

    private static Task DeconstructRefunds(
        ScenarioContext context
    )
    {
        // The smithy refunds its own steel when deconstructed, so a plain one is the baseline
        var plain = context.Build(Def("FueledSmithy"), 0, 0);
        plain.Destroy(DestroyMode.Deconstruct);
        var baseline = SteelOnSite(context);
        var smithy = context.Build(Def("FueledSmithy"), 0, 6);
        Slots(smithy).TryAddModification(RefractoryLining);
        smithy.Destroy(DestroyMode.Deconstruct);
        var refund = SteelOnSite(context) - 2 * baseline;
        context.Check($"deconstructed, the lining refunds half its 40 steel: {refund} over the smithy's own {baseline}", refund == 20);
        return Task.CompletedTask;
    }

    // The extra burner burns 30% more fuel; the refractory lining 30% less
    private static Task FuelFactorScenario(
        ScenarioContext context
    )
    {
        foreach (var (bench, upgrade, expected) in new[] { ("FueledStove", ExtraBurner, 1.3f), ("FueledSmithy", RefractoryLining, 0.7f) })
        {
            var building = context.Build(Def(bench), 0, 0);
            var fuel = building.TryGetComp<CompRefuelable>();
            fuel.Refuel(fuel.Props.fuelCapacity);
            var before = fuel.Fuel;
            fuel.ConsumeFuel(1f);
            var bare = before - fuel.Fuel;
            Slots(building).TryAddModification(upgrade);
            before = fuel.Fuel;
            fuel.ConsumeFuel(1f);
            var used = before - fuel.Fuel;
            context.Check($"{bench} with {upgrade.defName} burns {used / bare:F2}× the fuel, expected {expected}", Near(used / bare, expected));
            building.Destroy();
        }

        return Task.CompletedTask;
    }

    private static Task PowerFactorScenario(
        ScenarioContext context
    )
    {
        var smithy = context.Build(Def("ElectricSmithy"), 0, 0, powered: true);
        var power = smithy.TryGetComp<CompPowerTrader>();
        var bare = power.PowerOutput;
        Slots(smithy).TryAddModification(RefractoryLining);
        context.Check($"with the lining the smithy draws {power.PowerOutput / bare:F2}× the power ({bare:F0} to {power.PowerOutput:F0} W), expected 0.7",
            Near(power.PowerOutput / bare, 0.7f));
        Slots(smithy).RemoveModification(RefractoryLining);
        context.Check($"without it, back to {bare:F0} W: {power.PowerOutput:F0}", Near(power.PowerOutput, bare));
        return Task.CompletedTask;
    }

    // Butchering at a table with a drainage channel leaves no blood where the butcher stands; without one, it does
    private static Task NoButcheryBlood(
        ScenarioContext context
    )
    {
        bool BloodAfterButchering(
            int x
        )
        {
            var table = (Building_WorkTable)context.Build(Def("TableButcher"), x, 0);
            if (x > 0)
            {
                Slots(table).TryAddModification(DrainageChannel);
            }

            var bill = BillFor(table, recipe => recipe.specialProducts?.Contains(SpecialProductType.Butchery) == true);
            var butcher = context.Colonist(x, -3);
            var animal = context.Spawn("Muffalo", x + 2, -3, PawnMode.Tamed);
            animal.Kill(null);
            var corpse = animal.Corpse;
            var blood = animal.RaceProps.BloodDef;
            AsIfWorking(butcher, bill, () =>
            {
                foreach (var product in GenRecipe.MakeRecipeProducts(bill.recipe, butcher, new List<Thing> { corpse }, corpse, table))
                {
                    product.Destroy();
                }
            });
            return butcher.Position.GetThingList(context.Map).Any(thing => thing.def == blood);
        }

        context.Check("butchering at a plain table leaves blood", BloodAfterButchering(-5));
        context.Check("at a table with a drainage channel it doesn't", !BloodAfterButchering(5));
        return Task.CompletedTask;
    }

    // Every upgrade in UPGRADES.md that step 8 brings in: each item can be made somewhere, fits at least one bench, and has
    // an effect
    private static Task CatalogueComplete(
        ScenarioContext context
    )
    {
        var upgrades = DefDatabase<WorkbenchUpgradeDef>.AllDefsListForReading.Where(upgrade => upgrade.modContentPack?.PackageId == ModId.ToLowerInvariant()).ToList();
        context.Check($"at least 60 upgrades load: {upgrades.Count}", upgrades.Count >= 60);
        var benches = DefDatabase<ThingDef>.AllDefsListForReading.Where(def => def.HasComp(typeof(CompUpgradeSlots))).ToList();
        foreach (var upgrade in upgrades)
        {
            context.Check($"{upgrade.defName} fits a bench", benches.Any(bench => upgrade.Fits(bench, bench.GetCompProperties<CompProperties_UpgradeSlots>().tier)));
            context.Check($"{upgrade.defName} has an effect", upgrade.effects.Count > 0);
            if (upgrade.IsItem)
            {
                context.Check($"{upgrade.defName} can be made",
                    DefDatabase<RecipeDef>.AllDefsListForReading.Any(recipe => recipe.ProducedThingDef == upgrade.thing && recipe.AllRecipeUsers.Any()));
                context.Check($"{upgrade.defName}'s item knows its upgrade", upgrade.thing.GetCompProperties<CompProperties_UpgradeItem>()?.upgrade == upgrade);
            }
        }

        return Task.CompletedTask;
    }

    // A tool rack gives a smithy a third tool slot; taken out, the slot goes and gives back what it held
    private static Task ToolRackAddsSlot(
        ScenarioContext context
    )
    {
        var smithy = context.Build(Def("FueledSmithy"), 0, 0);
        var slots = Slots(smithy);
        var rack = Fit(context, smithy, Upgrade("Ordo_ToolRack"));
        context.Check($"with a tool rack the smithy has 3 tool slots: {slots.SlotsOf(UpgradeKind.Tool).Count()}", slots.SlotsOf(UpgradeKind.Tool).Count() == 3);
        context.Check($"its tools wear at 75%: {slots.ToolWearFactor:P0}", Near(slots.ToolWearFactor, 0.75f));
        Fit(context, smithy, HammerSet);
        Fit(context, smithy, Upgrade("Ordo_Tongs"));
        var files = Fit(context, smithy, Upgrade("Ordo_FilesWhetstone"));
        slots.TryRemove(rack);
        context.Check($"without it, 2 tool slots: {slots.SlotsOf(UpgradeKind.Tool).Count()}", slots.SlotsOf(UpgradeKind.Tool).Count() == 2);
        context.Check("the third tool was dropped, not lost", !slots.FittedItems.Contains(files) && files.Spawned);
        return Task.CompletedTask;
    }

    private static Task ReinforcedFrame(
        ScenarioContext context
    )
    {
        var smithy = context.Build(Def("FueledSmithy"), 0, 0);
        var hp = smithy.MaxHitPoints;
        var flammability = smithy.GetStatValue(StatDefOf.Flammability);
        Slots(smithy).TryAddModification(Upgrade("Ordo_ReinforcedFrame"));
        context.Check($"reinforced, the smithy has 1.5× the HP: {hp} to {smithy.MaxHitPoints}", Mathf.Abs(smithy.MaxHitPoints - hp * 1.5f) <= 1f);
        context.Check($"and half the flammability: {flammability:F2} to {smithy.GetStatValue(StatDefOf.Flammability):F2}",
            Near(smithy.GetStatValue(StatDefOf.Flammability), flammability * 0.5f));
        return Task.CompletedTask;
    }

    // With an assistant intelligence link (2 levels), a crafter 2 below a recipe's requirement may do it at that bench, 3
    // below may not, and at another bench neither may
    private static Task SkillRequirementOffsetScenario(
        ScenarioContext context
    )
    {
        var fab = context.Build(Def("FabricationBench"), 0, 0);
        var plain = context.Build(Def("FabricationBench"), 0, 5);
        Slots(fab).TryAddModification(Upgrade("Ordo_AssistantLink"));
        var recipe = fab.def.AllRecipes.First(r => r.skillRequirements?.Any(req => req.skill == SkillDefOf.Crafting && req.minLevel >= 4) == true);
        var needed = recipe.skillRequirements.First(req => req.skill == SkillDefOf.Crafting).minLevel;
        var crafter = context.Colonist(4, -4);
        foreach (var skill in crafter.skills.skills)
        {
            skill.Level = 20;
        }

        bool Allowed(
            Thing bench,
            int level
        )
        {
            crafter.skills.GetSkill(SkillDefOf.Crafting).Level = level;
            return BillEffectPatches.At(bench, () => recipe.FirstSkillRequirementPawnDoesntSatisfy(crafter)) == null;
        }

        context.Check($"{recipe.defName} needs Crafting {needed}; at {needed - 2} the linked bench allows it", Allowed(fab, needed - 2));
        context.Check($"at {needed - 3} it doesn't", !Allowed(fab, needed - 3));
        context.Check($"at {needed - 2} a bench with no link doesn't", !Allowed(plain, needed - 2));
        context.Check("outside a bill check nothing changes", recipe.FirstSkillRequirementPawnDoesntSatisfy(crafter) != null);
        return Task.CompletedTask;
    }

    // A cutting table extension makes apparel need 10% less: tribalwear's cloth goes from its count to 90% of it, rounded up
    private static Task IngredientCostScenario(
        ScenarioContext context
    )
    {
        var bench = (Building_WorkTable)context.Build(Def("HandTailoringBench"), 0, 0);
        var bill = BillFor(bench, recipe => recipe.ProducedThingDef?.IsApparel == true && recipe.ingredients.Count > 0);
        var ingredient = bill.recipe.ingredients[0];
        var before = ingredient.CountRequiredOfFor(ThingDefOf.Cloth, bill.recipe, bill);
        Slots(bench).TryAddModification(Upgrade("Ordo_CuttingTableExtension"));
        var after = ingredient.CountRequiredOfFor(ThingDefOf.Cloth, bill.recipe, bill);
        context.Check($"{bill.recipe.defName} needs {after} cloth instead of {before}", after == Mathf.CeilToInt(before * 0.9f - 0.001f));
        return Task.CompletedTask;
    }

    // The cleanroom enclosure's quality bonus only works in a roofed room of sterile tiles
    private static Task CleanroomNeedsCleanRoom(
        ScenarioContext context
    )
    {
        var fab = context.Build(Def("FabricationBench"), 0, 0);
        Slots(fab).TryAddModification(Upgrade("Ordo_CleanroomEnclosure"));
        var product = fab.def.AllRecipes.First(r => r.ProducedThingDef?.HasComp(typeof(CompQuality)) == true).ProducedThingDef;
        context.Check($"outdoors it gives nothing: {Slots(fab).QualityBonusFor(product):F2}", Near(Slots(fab).QualityBonusFor(product), 0f));

        var interior = fab.OccupiedRect().ExpandedBy(2);
        var walls = interior.ExpandedBy(1);
        var roofed = new List<IntVec3>();
        try
        {
            foreach (var cell in walls.EdgeCells)
            {
                context.Build(ThingDefOf.Wall, cell.x - context.Cell(0, 0).x, cell.z - context.Cell(0, 0).z);
            }

            foreach (var cell in walls.Cells)
            {
                context.Map.roofGrid.SetRoof(cell, RoofDefOf.RoofConstructed);
                roofed.Add(cell);
            }

            foreach (var cell in interior.Cells)
            {
                context.Map.terrainGrid.SetTerrain(cell, DefDatabase<TerrainDef>.GetNamed("SterileTile"));
            }

            var room = fab.GetRoom();
            context.Check($"the bench is in a roofed room: {room?.CellCount} cells", room != null && !room.PsychologicallyOutdoors);
            context.Check($"the room is clean: {room?.GetStat(RoomStatDefOf.Cleanliness):F2}", room?.GetStat(RoomStatDefOf.Cleanliness) >= 0.5f);
            context.Check($"in it the enclosure gives +0.3 quality: {Slots(fab).QualityBonusFor(product):F2}", Near(Slots(fab).QualityBonusFor(product), 0.3f));
        }
        finally
        {
            foreach (var cell in roofed)
            {
                context.Map.roofGrid.SetRoof(cell, null);
            }
        }

        return Task.CompletedTask;
    }

    private static Task GestationSpeedScenario(
        ScenarioContext context
    )
    {
        var gestator = (Building_WorkTable)context.Build(Def("MechGestator"), 0, 0, powered: true);
        var bill = (Bill_Mech)gestator.def.AllRecipes.First(r => r.gestationCycles > 0).MakeNewBill();
        gestator.BillStack.AddBill(bill);
        // The gestation speed is the bound mechanitor's stat
        bill.boundPawn = context.Mechanitor(4, -4);
        var bare = bill.WorkSpeedMultiplier;
        Fit(context, gestator, Upgrade("Ordo_MechlinkTuningArray"));
        context.Check($"a tuning array makes gestation {bill.WorkSpeedMultiplier / bare:F2}× as fast, expected 1.18", Near(bill.WorkSpeedMultiplier / bare, 1.18f));
        Slots(gestator).TryAddModification(Upgrade("Ordo_GestationAccelerator"));
        context.Check($"with the accelerator too, {bill.WorkSpeedMultiplier / bare:F2}×, expected 1.61", Near(bill.WorkSpeedMultiplier / bare, 1.61f));
        return Task.CompletedTask;
    }

    // Ingredient Staging finds a bench's staged ingredients as its inner container, the first IThingHolder comp; with tools
    // and attachments fitted, that's still staging's, and staged cloth is still used
    private static Task StagingKeepsItsContainer(
        ScenarioContext context
    )
    {
        var bench = context.Build(Def("HandTailoringBench"), 0, 0);
        var staging = Ordo.IngredientStaging.CompIngredientStaging.For(bench);
        Fit(context, bench, Upgrade("Ordo_Shears"));
        Fit(context, bench, Upgrade("Ordo_DressForm"));
        context.Check("the bench's inner container is staging's", bench.TryGetInnerInteractableThingOwner() == staging.Staged);
        context.Check("not the upgrades", bench.TryGetInnerInteractableThingOwner() != Slots(bench).Container.things);
        return Task.CompletedTask;
    }

    // With a cutting table extension, tribalwear's pre-staged batch is the lowered cloth count, since staging counts through
    // the same method the extension patches
    private static async Task StagingStagesLoweredCount(
        ScenarioContext context
    )
    {
        var bench = (Building_WorkTable)context.Build(Def("HandTailoringBench"), 0, 0);
        Slots(bench).TryAddModification(Upgrade("Ordo_CuttingTableExtension"));
        var bill = BillFor(bench, recipe => recipe.ProducedThingDef?.defName == "Apparel_TribalA");
        var full = bill.recipe.ingredients[0].GetBaseCount();
        var wanted = bill.recipe.ingredients[0].CountRequiredOfFor(ThingDefOf.Cloth, bill.recipe, bill);
        Ordo.IngredientStaging.BillStaging.SetFlagged(bill, true);
        context.Place(ThingDefOf.Cloth, -8, 8, stackCount: 75);
        context.Worker(0, -6, WorkTypeDefOf.Hauling);
        var staging = Ordo.IngredientStaging.CompIngredientStaging.For(bench);
        await context.Until($"a hauler stages {wanted} cloth", () => staging.Staged.TotalStackCountOfDef(ThingDefOf.Cloth) >= wanted, 4000);
        await context.Step(600);
        context.Check($"the bench holds {staging.Staged.TotalStackCountOfDef(ThingDefOf.Cloth)} cloth, the lowered {wanted} of {full}",
            staging.Staged.TotalStackCountOfDef(ThingDefOf.Cloth) == wanted && wanted < full);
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
