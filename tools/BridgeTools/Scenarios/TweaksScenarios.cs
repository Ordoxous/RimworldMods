using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace Ordo.BridgeTools.Scenarios;

// Most tweaks are XML patches, so most scenarios check the patched def has the change. A patch for another mod requires that
// mod, and shows as skipped on the tweaks profile, which has only Tweaks' hard dependencies; tweaks-mods loads them all. Other
// mods' types are reached by reflection, so BridgeTools needs no reference to them and loads without them. Settings are XML
// Extensions settings, changed through its SettingsManager and restored afterwards; the C# tweaks read them each time.
public static partial class TweaksScenarios
{
    private const string ModId = "Ordo.Tweaks";

    private const string HarmonyId = "Ordo.BridgeTools.TweaksScenarios";

    private const string MultiFloorsId = "telardo.MultiFloors";
    private const string FloorSuperchargerMods = "Ludeon.RimWorld.Ideology,Ludeon.RimWorld.Odyssey,als.biotechgravship,ilyvion.neuralsuperchargerownership";

    // Every def a tweak adds or patches, and the mod's own names, for finding the load errors a tweak caused
    private static readonly string[] Touched =
    {
        "Ordo.Tweaks", "Ordo_Tools", "Ordo_Furnish", "Ordo_FurnishFinishFrames", "Ordo_HaulMechForRepair", "HaulMechForRepair", "Ordo_HaulMechToShutdownZone", "StandardRecharger", "TableMachining", "SubcoreEncoder",
        "LargeMechGestator", "MU_BasicUpgradesAssembler", "MU_AdvancedUpgradesAssembler", "MU_MechUpgrader", "Mech_Lifter",
        "VR_Construct_Lifter", "Mech_Constructoid", "VR_Construct_Constructoid", "FSFMerge", "FSFDeliver", "WorkType_Improving",
        "VSE_Critical", "AMT_Handwear_BlacksmithGloves", "VFE_PortableWoodFiredGenerator", "VFE_PortableChemfuelPoweredGenerator",
        "VFE_IndustrialWoodFiredGenerator", "VFE_IndustrialChemfuelPoweredGenerator", "MechaWeaponChanger", "Ordo_CompactMechaWeaponChanger", "Ordo_MechaWeaponChangerBase", "RS_GeneCentrifuge",
        "RS_XenoGermDuplicator", "VFE_ComponentFabricationBench", "VFE_FabricationCabinet", "VTE_WallMountedHeater",
        "VTE_WallMountedCooler", "VTE_WallMountedVent", "WaterWellInlet", "DeepWaterWellInlet", "Ordo_ToolWork", "ToolWorkDef", "JobGiver_FetchTool", "MainColonistBehaviorCore"
    };

    // Suites: "setup" for loading, "patches" for the XML patches, one per C# tweak ("armor", "haul_mechs", "tools", "hemogen", "deterioration"),
    // "levels" for shutdown zones and chargers across MultiFloors levels, and "settings" for the scenarios that turn a tweak off.
    // The other MultiFloors features moved to the MultiFloors fork, with their scenarios (MultiFloorsScenarios, in its repo).
    public static readonly List<Scenario> All = new()
    {
        new("setup_no_load_errors", "setup", NoLoadErrors),
        new("setup_setting_defaults", "setup settings", SettingDefaults),
        new("setup_minifiable_after_missing_def", "setup", MinifiableAfterMissingDef, requiresMod: "sarg.alphamemes"),
        new("setup_settings_need_mods", "setup settings", SettingsNeedMods),

        new("claimed_storage_takes_nothing", "hauling settings", ClaimedStorage),
        new("generated_storage_takes_nothing", "hauling settings", GeneratedStorage),
        new("bills_skip_fogged_ingredients", "hauling bills settings", FoggedIngredientsScenario),

        new("patch_light_mechs_standard_charger", "patches", LightMechsStandardCharger),
        new("patch_mech_items_at_machining_table", "patches", MechItemsAtMachiningTable),
        new("patch_small_mechs_in_large_gestator", "patches", SmallMechsInLargeGestator),
        new("patch_mu_upgrades_and_upgrader", "patches", MechanoidUpgrades, requiresMod: "GoGaTio.MechanoidUpgrades"),
        new("patch_complex_jobs_lifter", "patches", ComplexJobsLifter, requiresMod: "FrozenSnowFox.ComplexJobs"),
        new("patch_simple_improve_constructoid", "patches", SimpleImproveConstructoid, requiresMod: "Zei33.SimpleImprove"),
        new("patch_vse_critical_passion", "patches", VseCriticalPassion, requiresMod: "vanillaexpanded.skills"),
        new("patch_blacksmith_gloves", "patches", BlacksmithGloves, requiresMod: "Tinda.Medieval.Tailor.Continued"),
        new("patch_vfe_power_generators", "patches", VfePowerGenerators, requiresMod: "VanillaExpanded.VFEPower"),
        new("patch_mecha_weapon_changer_minifiable", "patches", context => Minifiable(context, "BuildingsProduction", "MechaWeaponChanger"), requiresMod: "drilledhead.MechaWeaponChanger"),
        new("patch_compact_mecha_weapon_changer", "patches mecha_weapon_changer", CompactMechaWeaponChangerDef, requiresMod: "drilledhead.MechaWeaponChanger"),
        new("compact_mecha_weapon_changer_swaps", "mecha_weapon_changer", CompactMechaWeaponChangerSwaps, requiresMod: "drilledhead.MechaWeaponChanger"),
        new("mech_changer_weapon_kept_through_death", "mecha_weapon_changer mech_gear", MechGearKept, requiresMod: MechGearMods),
        new("mech_dropped_weapon_replaced_on_resurrection", "mecha_weapon_changer mech_gear", context => MechGearDropped(context, regain: true), requiresMod: MechGearMods),
        new("mech_dropped_weapon_not_replaced_off", "mecha_weapon_changer mech_gear settings", context => MechGearDropped(context, regain: false), requiresMod: MechGearMods),
        new("mech_rearmed_by_repair", "mecha_weapon_changer mech_gear settings", MechRearmedByRepair, requiresMod: "Ludeon.RimWorld.Biotech,drilledhead.MechaWeaponChanger"),
        new("mech_without_manipulation_keeps_weapon", "mecha_weapon_changer mech_gear", MechCrippledKeepsWeapon, requiresMod: "Ludeon.RimWorld.Biotech,drilledhead.MechaWeaponChanger"),
        new("mech_without_manipulation_drops_weapon_off", "mecha_weapon_changer mech_gear settings", MechCrippledDropsWeaponOff, requiresMod: "Ludeon.RimWorld.Biotech,drilledhead.MechaWeaponChanger"),
        new("mech_keep_weapon_only_colony_mechs", "mecha_weapon_changer mech_gear", MechKeepWeaponOnlyColonyMechs, requiresMod: "Ludeon.RimWorld.Biotech,drilledhead.MechaWeaponChanger"),
        new("mech_leftovers_stored", "mech_leftovers", context => MechLeftoversIdle(context, on: true, storage: true), requiresMod: PickUpAndHaulId),
        new("mech_leftovers_dropped_without_storage", "mech_leftovers", context => MechLeftoversIdle(context, on: true, storage: false), requiresMod: PickUpAndHaulId),
        new("mech_leftovers_off", "mech_leftovers settings", context => MechLeftoversIdle(context, on: false, storage: true), requiresMod: PickUpAndHaulId),
        new("mech_leftovers_dormant", "mech_leftovers", MechLeftoversDormant, requiresMod: PickUpAndHaulId),
        new("mech_leftovers_not_for_sale_kept", "mech_leftovers", MechLeftoversNotForSale, requiresMod: PickUpAndHaulId),
        new("mech_leftovers_apex_food_kept", "mech_leftovers", MechLeftoversApex, requiresMod: PickUpAndHaulId + "," + ApexMechanoidsMod),
        new("levels_mech_leftovers", "mech_leftovers levels", LevelsMechLeftovers, requiresMod: PickUpAndHaulId + "," + MultiFloorsId),
        new("autocast_firing_focus_waits_for_threat", "autocast", context => AutocastWaitsForThreat(context, "VPE_FiringFocus"), requiresMod: BetterAutocastId),
        new("autocast_speed_boost_waits_for_threat", "autocast", context => AutocastWaitsForThreat(context, "VPE_SpeedBoost"), requiresMod: BetterAutocastId),
        new("autocast_off", "autocast settings", AutocastOff, requiresMod: BetterAutocastId),
        new("autocast_downed_enemy_ignored", "autocast", AutocastDownedEnemy, requiresMod: BetterAutocastId),
        new("autocast_far_enemy_only_when_attacking", "autocast", AutocastFarEnemy, requiresMod: BetterAutocastId),
        new("autocast_deathshield_not_held", "autocast", AutocastDeathshield, requiresMod: BetterAutocastId),
        new("autocast_mend_in_pod", "autocast", context => AutocastInTransporter(context, "TransportPod", "VPE_Mend"), requiresMod: BetterAutocastId),
        new("autocast_enchant_in_pod", "autocast", context => AutocastInTransporter(context, "TransportPod", "VPE_EnchantQuality"), requiresMod: BetterAutocastId),
        new("autocast_mend_in_shuttle", "autocast", context => AutocastInTransporter(context, "PassengerShuttle", "VPE_Mend"), requiresMod: BetterAutocastId + ",Ludeon.RimWorld.Odyssey"),
        new("autocast_enchant_in_shuttle", "autocast", context => AutocastInTransporter(context, "PassengerShuttle", "VPE_EnchantQuality"), requiresMod: BetterAutocastId + ",Ludeon.RimWorld.Odyssey"),
        new("autocast_in_transporter_off", "autocast settings", AutocastInTransporterOff, requiresMod: BetterAutocastId),
        new("autocast_in_transporter_nothing_to_do", "autocast", AutocastInTransporterNothingToDo, requiresMod: BetterAutocastId),
        new("autocast_in_transporter_item_taken_out", "autocast", AutocastInTransporterItemTakenOut, requiresMod: BetterAutocastId),
        new("levels_autocast_threat_upstairs", "autocast levels", LevelsAutocast, requiresMod: BetterAutocastId + "," + MultiFloorsId),
        new("patch_resplice_minifiable", "patches", context => Minifiable(context, "BuildingsProduction", "RS_GeneCentrifuge", "RS_XenoGermDuplicator", "RS_GeneVault", "RS_GeneRepository"), requiresMod: "ReSplice.XOTR.Core"),
        new("patch_vfe_fabrication_bench", "patches", VfeFabricationBench, requiresMod: "VanillaExpanded.VFEProduction"),
        new("patch_vte_wall_units_minifiable", "patches", context => Minifiable(context, "BuildingsTemperature", "VTE_WallMountedHeater", "VTE_WallMountedCooler", "VTE_WallMountedVent"), requiresMod: "VanillaExpanded.Temperature"),
        new("patch_dubs_wells_on_gravships", "patches", DubsWellsOnGravships, requiresMod: "dubwise.dubsbadhygiene"),
        new("patch_mod_machines_minifiable", "patches", context => MinifiableModBuildings(context, "MinifiableModMachines")),
        new("patch_mod_decor_minifiable", "patches", context => MinifiableModBuildings(context, "MinifiableModDecor")),
        new("patch_dbh_tanks_minifiable", "patches", context => MinifiableModBuildings(context, "MinifiableDbhTanks"), requiresMod: "dubwise.dubsbadhygiene"),
        new("patch_heavy_turrets_minifiable", "patches", context => MinifiableModBuildings(context, "MinifiableHeavyTurrets")),
        new("patch_no_duplicate_thing_categories", "patches", NoDuplicateThingCategories, requiresMod: "Cyber.Miniaturization,sbz.MiniMechRecharger,sbz.MiniWastepackAtomizer"),
        new("furnish_defs", "furnish patches", SkilledConstructionDefs),
        new("furnish_simple_improve", "furnish patches", SkilledConstructionSimpleImprove, requiresMod: "Zei33.SimpleImprove"),
        new("furnish_splits_frames", "furnish", SkilledConstructionSplit),
        new("furnish_priorities_copied", "furnish", SkilledConstructionPriorities),

        new("armor_numbers", "armor", ArmorNumbers),
        new("armor_numbers_killing_blow", "armor", ArmorNumbersKillingBlow),
        new("armor_numbers_off", "armor settings", ArmorNumbersOff),
        new("haul_downed_mech_to_shutdown_zone", "haul_mechs", HaulDownedMech),
        new("haul_downed_mech_off", "haul_mechs settings", HaulDownedMechOff),
        new("haul_downed_mech_charger_free", "haul_mechs", HaulDownedMechChargerFree),
        new("haul_downed_mech_full_charger_free", "haul_mechs", HaulDownedMechFullChargerFree),
        new("haul_unpowered_mech_no_charger", "haul_mechs", HaulUnpoweredMechNoCharger),
        new("haul_unpowered_mech_near_charger", "haul_mechs", HaulUnpoweredMechNearCharger),
        new("haul_unpowered_mech_charger_free", "haul_mechs", HaulUnpoweredMechChargerFree),
        new("haul_unpowered_mech_off", "haul_mechs settings", HaulUnpoweredMechOff),
        new("mech_work_priorities_kept", "mech_priorities", context => MechWorkPrioritiesScenario(context, on: true)),
        new("mech_work_priorities_off", "mech_priorities settings", context => MechWorkPrioritiesScenario(context, on: false)),
        new("mech_work_priorities_saved", "mech_priorities", MechWorkPrioritiesSaved),
        new("levels_hauler_fetches_mech_upstairs", "haul_mechs levels", LevelsHaulerFetchesMech, requiresMod: MultiFloorsId),
        new("bills_count_cache", "bills settings", BillsCountCache),
        new("one_per_adult", "bills one_per_adult", OnePerAdultScenario, requiresMod: EverybodyGetsOneId),
        new("one_per_adult_nice_bill_tab", "bills one_per_adult", OnePerAdultNiceBillTab, requiresMod: EverybodyGetsOneId + ",Andromeda.NiceBillTab"),
        new("one_per_adult_draws", "bills one_per_adult ui", OnePerAdultDraws, requiresMod: EverybodyGetsOneId, needsWindow: true),
        new("bwm_count_unique_and_unfinished", "bills bwm_count", context => BwmCountUniqueAndUnfinishedScenario(context, on: true), requiresMod: BwmCountMods),
        new("bwm_count_unique_and_unfinished_off", "bills bwm_count settings", context => BwmCountUniqueAndUnfinishedScenario(context, on: false), requiresMod: BwmCountMods),
        new("bwm_count_unfinished_shared", "bills bwm_count", BwmCountUnfinishedSharedScenario, requiresMod: BwmId + "," + NoJobAuthorsId),
        new("levels_bwm_count_unfinished", "bills bwm_count levels", BwmCountUnfinishedLevelsScenario, requiresMod: BwmCountMods + "," + MultiFloorsId),
        new("substructure_replace_transparent", "substructure", context => ReplaceSubstructureScenario(context, on: true), requiresMod: TransparentSubstructureId),
        new("substructure_replace_off", "substructure settings", context => ReplaceSubstructureScenario(context, on: false), requiresMod: TransparentSubstructureId),
        new("substructure_under_low_walls", "substructure", context => SubstructureUnderLowWallsScenario(context, on: true), requiresMod: "Ludeon.RimWorld.Odyssey"),
        new("storage_memory_bookcase_saves", "storage_memory", StorageMemoryBookcaseSaves, requiresMod: StorageMemoryId),
        new("substructure_under_low_walls_off", "substructure settings", context => SubstructureUnderLowWallsScenario(context, on: false), requiresMod: "Ludeon.RimWorld.Odyssey"),
        new("gravship_diagonal_lamps_fly", "gravship", context => DiagonalLampsGravshipScenario(context, on: true), requiresMod: DiagonalLampsMods),
        new("gravship_diagonal_lamps_off", "gravship settings", context => DiagonalLampsGravshipScenario(context, on: false), requiresMod: DiagonalLampsMods),
        new("vac_barrier_roofs_let_ships_through", "vacroofs", context => VacBarrierRoofsScenario(context, on: true), requiresMod: VacBarrierRoofsMods),
        new("vac_barrier_roofs_off", "vacroofs settings", context => VacBarrierRoofsScenario(context, on: false), requiresMod: VacBarrierRoofsMods),
        new("vac_barrier_roofs_need_projector", "vacroofs", VacBarrierRoofsNeedProjector, requiresMod: VacBarrierRoofsMods),
        new("vac_barrier_roofs_build_menu", "vacroofs player", VacBarrierRoofsBuildMenu, requiresMod: VacBarrierRoofsMods),
        new("gravship_attachment_blueprints_fly", "gravship", context => AttachmentBlueprintsGravshipScenario(context, on: true), requiresMod: "Ludeon.RimWorld.Odyssey"),
        new("gravship_attachment_blueprints_off", "gravship settings", context => AttachmentBlueprintsGravshipScenario(context, on: false), requiresMod: "Ludeon.RimWorld.Odyssey"),
        new("gravship_away_owners_kept", "gravship", context => GravshipAssignmentsScenario(context, "Bed", on: true), requiresMod: "Ludeon.RimWorld.Odyssey"),
        new("gravship_away_owners_off", "gravship settings", context => GravshipAssignmentsScenario(context, "Bed", on: false), requiresMod: "Ludeon.RimWorld.Odyssey"),
        new("gravship_away_supercharger_owners_kept", "gravship", context => GravshipAssignmentsScenario(context, "BfG_NeuralSupercharger", on: true), requiresMod: FloorSuperchargerMods),
        new("levels_gravship_upstairs_owner_kept", "gravship levels", context => LevelsGravshipAssignments(context, on: true), requiresMod: "Ludeon.RimWorld.Odyssey," + MultiFloorsId),
        new("levels_gravship_upstairs_owner_off", "gravship levels settings", context => LevelsGravshipAssignments(context, on: false), requiresMod: "Ludeon.RimWorld.Odyssey," + MultiFloorsId),
        new("keep_converting_away_kept", "keep_converting", context => KeepConvertingAwayScenario(context, on: true), requiresMod: "Ludeon.RimWorld.Ideology,Linnun.KeepConverting"),
        new("keep_converting_away_off", "keep_converting settings", context => KeepConvertingAwayScenario(context, on: false), requiresMod: "Ludeon.RimWorld.Ideology,Linnun.KeepConverting"),
        new("speakup_caravan_log", "speakup", context => SpeakUpOffMapScenario(context, on: true), requiresMod: "JPT.speakup"),
        new("speakup_caravan_log_off", "speakup settings", context => SpeakUpOffMapScenario(context, on: false), requiresMod: "JPT.speakup"),
        new("prepare_landing_highlights_kept", "gravship worldmap", context => PrepareLandingHighlightsScenario(context, on: true), requiresMod: PrepareLandingMods, needsWindow: true),
        new("prepare_landing_highlights_off", "gravship worldmap settings", context => PrepareLandingHighlightsScenario(context, on: false), requiresMod: PrepareLandingMods, needsWindow: true),
        new("gravship_spark_on_marker", "gravship worldmap", context => WorldMapInMotionGravshipScenario(context, on: true), requiresMod: "choco.worldmapinmotion", needsWindow: true),
        new("gravship_spark_off", "gravship worldmap settings", context => WorldMapInMotionGravshipScenario(context, on: false), requiresMod: "choco.worldmapinmotion", needsWindow: true),
        new("tools_category", "tools", context => ToolsCategory(context, requireTools: false)),
        new("tools_category_power_tools", "tools", context => ToolsCategory(context, requireTools: true), requiresMod: "setosa.power.tools"),
        new("tools_work_jackhammer_away_for_walks", "tools tools_work", context => ToolsWalkWithoutJackhammer(context, on: true), requiresMod: PowerTools),
        new("tools_work_sidearms_alone_walks_with_jackhammer", "tools tools_work settings", context => ToolsWalkWithoutJackhammer(context, on: false), requiresMod: PowerTools),
        new("tools_work_plant_cutter_keeps_scythe", "tools tools_work", ToolsPlantCutterKeepsScythe, requiresMod: DarkAgesTools),
        new("tools_work_bonesaw_not_for_surgery", "tools tools_work", ToolsBonesawNotForSurgery, requiresMod: DarkAgesTools),
        new("tools_work_cleaner_uses_broom", "tools tools_work", context => ToolsCleanerUsesBroom(context, on: true), requiresMod: DarkAgesTools),
        new("tools_work_switch_off", "tools tools_work settings", context => ToolsCleanerUsesBroom(context, on: false), requiresMod: DarkAgesTools),
        new("tools_fetch_miner_fetches", "tools tools_work", context => ToolsMinerFetches(context, on: true), requiresMod: DarkAgesTools),
        new("tools_fetch_off", "tools tools_work settings", context => ToolsMinerFetches(context, on: false), requiresMod: DarkAgesTools),
        new("tools_fetch_skilled_miner_first", "tools tools_work", ToolsSkilledMinerFirst, requiresMod: DarkAgesTools),
        new("tools_fetch_outfit_bans", "tools tools_work", ToolsOutfitBans, requiresMod: DarkAgesTools + ",Snues.AutoArm"),
        new("tools_fetch_auto_arm_forced", "tools tools_work", ToolsAutoArmForced, requiresMod: DarkAgesTools + ",Snues.AutoArm"),
        new("tools_fetch_hand_back", "tools tools_work", ToolsHandBack, requiresMod: DarkAgesTools),
        new("tools_fetch_player_tool_kept", "tools tools_work", ToolsPlayerToolKept, requiresMod: DarkAgesTools),
        new("tools_work_jackhammer_kept_between_adjacent_rocks", "tools tools_work", context => ToolsWalkWithoutJackhammer(context, on: true, adjacent: true), requiresMod: PowerTools),
        new("tools_work_no_jackhammer_as_everyday_weapon", "tools tools_work settings", ToolsNoJackhammerAsEverydayWeapon, requiresMod: PowerTools),
        new("tools_work_side_jobs_no_switch", "tools tools_work", ToolsSideJobsNoSwitch, requiresMod: SidearmsId),
        new("tools_fetch_area_restricted", "tools tools_work", ToolsAreaRestricted, requiresMod: DarkAgesTools),
        new("tools_fetch_needs_autoswitch", "tools tools_work settings", ToolsFetchNeedsAutoswitch, requiresMod: DarkAgesTools),
        new("tools_fetch_copy_stays_fetched", "tools tools_work", ToolsCopyStaysFetched, requiresMod: DarkAgesTools),
        new("tools_fetch_one_of_two_equal", "tools tools_work", ToolsFetchesOneOfTwo, requiresMod: DarkAgesTools),
        new("tools_fetch_spare_copy_goes_back", "tools tools_work", ToolsSpareCopyGoesBack, requiresMod: DarkAgesTools),
        new("tools_fetch_taken_fetched_is_players", "tools tools_work", ToolsTakenFetchedIsPlayers, requiresMod: DarkAgesTools),
        new("tools_fetch_hand_back_needs_storage", "tools tools_work", ToolsHandBackNeedsStorage, requiresMod: DarkAgesTools),
        new("tools_fetch_skilled_work_first", "tools tools_work", ToolsSkilledWorkFirst, requiresMod: DarkAgesTools),
        new("tools_fetch_upgrade_at_cap", "tools tools_work settings", ToolsUpgradeAtCap, requiresMod: PowerTools + ",van.datools"),
        new("tools_limits_weapon_slots_free", "tools tools_work", context => ToolsLimitsWeaponSlots(context, on: true), requiresMod: PowerTools),
        new("tools_limits_off", "tools tools_work settings", context => ToolsLimitsWeaponSlots(context, on: false), requiresMod: PowerTools),
        new("tools_limits_own", "tools tools_work settings", ToolsLimitsOwn, requiresMod: PowerTools + ",van.datools"),
        new("tools_limits_chosen_weapon_counts", "tools tools_work", ToolsLimitsChosenWeapon, requiresMod: PowerTools),
        new("tools_limits_fetched_with_slots_full", "tools tools_work", ToolsLimitsFetchedWithSlotsFull, requiresMod: DarkAgesTools),
        new("tools_panel_apart", "tools tools_work settings", ToolsPanelApart, requiresMod: PowerTools),
        new("tools_panel_draws", "tools_visuals visuals", ToolsPanelDraws, requiresMod: PowerTools + ",van.datools", needsWindow: true),
        new("tools_limits_auto_arm_leaves_tools", "tools tools_work", ToolsLimitsAutoArm, requiresMod: PowerTools + ",Snues.AutoArm"),
        new("auto_arm_arms_tool_holder", "tools tools_work", context => AutoArmArmsToolHolder(context, null), requiresMod: DarkAgesTools + ",setosa.power.tools,Snues.AutoArm"),
        new("auto_arm_arms_tool_holder_with_wood", "tools tools_work", context => AutoArmArmsToolHolder(context, "WoodLog"), requiresMod: DarkAgesTools + ",setosa.power.tools,Snues.AutoArm"),
        new("auto_arm_leaves_armed_tool_holder", "tools tools_work", AutoArmLeavesArmedToolHolder, requiresMod: PowerTools + ",Snues.AutoArm"),
        new("tools_work_melee_pawn_walks_with_gun", "tools tools_work", ToolsMeleePawnWalksWithGun, requiresMod: PowerTools),
        new("tools_draft_takes_weapon", "tools tools_work", context => ToolsDraftTakesWeapon(context, melee: false), requiresMod: DarkAgesTools),
        new("tools_draft_melee_pawn_takes_gun", "tools tools_work", context => ToolsDraftTakesWeapon(context, melee: true), requiresMod: DarkAgesTools),
        new("tools_draft_switch_off", "tools tools_work settings", ToolsDraftSwitchOff, requiresMod: DarkAgesTools),
        new("tools_draft_only_tool_kept", "tools tools_work", ToolsDraftOnlyToolKept, requiresMod: DarkAgesTools),
        new("tools_draft_chosen_tool_kept", "tools tools_work", ToolsDraftChosenToolKept, requiresMod: DarkAgesTools),
        new("tools_fetch_hand_back_from_hand", "tools tools_work", ToolsHandBackFromHand, requiresMod: DarkAgesTools),
        new("levels_tools_miner_upstairs_fetches", "tools levels", ToolsLevelsMinerUpstairs, requiresMod: ToolsLevelsMods),
        new("levels_tools_fetch_from_upstairs", "tools levels", ToolsLevelsFetchUpstairs, requiresMod: ToolsLevelsMods),
        new("levels_tools_fetch_one_of_two_upstairs", "tools levels", ToolsLevelsFetchesOneOfTwo, requiresMod: ToolsLevelsMods),
        new("levels_tools_hand_back_upstairs", "tools levels", ToolsLevelsHandBackUpstairs, requiresMod: ToolsLevelsMods),
        new("hemogen_below_cap_queues", "hemogen", context => Hemogen(context, packs: 0, limit: true, expectBill: true), requiresMod: "biotechpatch.1trickPwnyta"),
        new("hemogen_at_cap_waits", "hemogen", context => Hemogen(context, packs: 30, limit: true, expectBill: false), requiresMod: "biotechpatch.1trickPwnyta"),
        new("hemogen_off_ignores_cap", "hemogen settings", context => Hemogen(context, packs: 30, limit: false, expectBill: true), requiresMod: "biotechpatch.1trickPwnyta"),
        new("hemogen_extraction_marks", "hemogen", HemogenExtractionMarks),
        new("deterioration_alert_skips_tainted", "deterioration", context => DeteriorationAlert(context, skip: true, withClean: true), requiresMod: "MemeGoddess.TDPack"),
        new("deterioration_alert_only_tainted_inactive", "deterioration", context => DeteriorationAlert(context, skip: true, withClean: false), requiresMod: "MemeGoddess.TDPack"),
        new("deterioration_alert_off_counts_tainted", "deterioration settings", context => DeteriorationAlert(context, skip: false, withClean: true), requiresMod: "MemeGoddess.TDPack"),
        new("tattered_apparel_alert_lists_items", "tattered", context => TatteredApparelAlert(context, on: true)),
        new("tattered_apparel_alert_off_names_only", "tattered settings", context => TatteredApparelAlert(context, on: false)),
        new("inspect_tab_kept_across_maps", "inspect", context => KeepInspectTabAcrossMapsScenario(context, on: true)),
        new("inspect_tab_off_closes_across_maps", "inspect settings", context => KeepInspectTabAcrossMapsScenario(context, on: false)),
        new("linked_work_edit_spreads", "linkedwork", LinkedWorkEditSpreads, requiresMod: WorkTabId),
        new("linked_work_only_edits_spread", "linkedwork", LinkedWorkOnlyEditsSpread, requiresMod: WorkTabId),
        new("linked_work_newcomer_and_paste", "linkedwork", LinkedWorkNewcomerAndPaste, requiresMod: WorkTabId),
        new("linked_work_saved", "linkedwork", LinkedWorkSaved, requiresMod: WorkTabId),
        new("linked_work_off", "linkedwork settings", LinkedWorkOff, requiresMod: WorkTabId),
        new("linked_work_tab_clicks", "linkedwork visuals", LinkedWorkTabClicks, requiresMod: WorkTabId, needsWindow: true),
        new("defaults_work", "defaults", DefaultsWork, requiresMod: DefaultsId),
        new("defaults_schedules", "defaults", DefaultsSchedules, requiresMod: DefaultsId),
        new("defaults_buttons", "defaults settings", DefaultsButtons, requiresMod: DefaultsId),
        new("defaults_mech_groups", "defaults", DefaultsMechGroups, requiresMod: DefaultsId),
        new("defaults_medicine", "defaults", DefaultsMedicine, requiresMod: DefaultsId),
        new("defaults_draw", "defaults visuals", DefaultsDraw, requiresMod: DefaultsId, needsWindow: true),
        new("wall_mounted_click_after_workstation", "click", context => WallMountedClickScenario(context, on: true)),
        new("wall_mounted_click_off_vanilla_order", "click settings", context => WallMountedClickScenario(context, on: false)),
        new("unreachable_construction_alert", "unreachable", context => UnreachableConstructionScenario(context, on: true)),
        new("unreachable_construction_alert_off", "unreachable settings", context => UnreachableConstructionScenario(context, on: false)),
        new("levels_unreachable_construction", "unreachable levels", LevelsUnreachableConstruction, requiresMod: MultiFloorsId),
        new("levels_no_storage_alert", "alerts levels", LevelsNoStorageAlert, requiresMod: KeyzId + "," + MultiFloorsId),
        new("no_storage_for_items", "alerts", NoStorageForItems),
        new("no_storage_for_items_off", "alerts settings", NoStorageForItemsOff),
        new("levels_no_storage_for_items", "alerts levels", LevelsNoStorageForItems, requiresMod: MultiFloorsId),
        new("no_storage_for_items_unticked", "alerts settings", NoStorageUnticked),
        new("no_storage_dialog_draws", "alerts visuals", NoStorageDialogDraws, needsWindow: true),
        new("shared_spots_placement", "shared_spots", context => SharedSpotsPlacement(context, on: true)),
        new("shared_spots_placement_off", "shared_spots settings", context => SharedSpotsPlacement(context, on: false)),
        new("shared_spots_one_at_a_time", "shared_spots", context => SharedSpotsOneAtATime(context, on: true), requiresMod: "Ludeon.RimWorld.Biotech"),
        new("shared_spots_one_at_a_time_off", "shared_spots settings", context => SharedSpotsOneAtATime(context, on: false), requiresMod: "Ludeon.RimWorld.Biotech"),
        new("merge_reachable_nearest_target", "merge", context => MergeReachableTargetsScenario(context, on: true)),
        new("merge_off_vanilla_first_target", "merge settings", context => MergeReachableTargetsScenario(context, on: false)),
        new("group_storage_work_type", "merge", GroupStorageWorkType),
        new("group_storage_moves_to_fuller", "merge", GroupStorageMoves),
        new("group_storage_swaps_when_full", "merge", GroupStorageSwaps),
        new("group_storage_adaptive_crates", "merge", GroupStorageCrates, requiresMod: "sbz.neatstorage"),
        new("group_storage_swap_interrupted", "merge", GroupStorageSwapInterrupted),
        new("group_storage_stays", "merge settings", GroupStorageStays),
        new("group_storage_keeps_food_cold", "merge", GroupStorageKeepsFoodCold),
        new("group_gear_categories", "merge", GroupGearCategories),
        new("group_gear_gathers", "merge", GroupGearGathers),
        new("group_gear_swaps_when_full", "merge", GroupGearSwaps),
        new("group_gear_stays", "merge settings", GroupGearStays),
        new("autosurgery_immune_not_treated", "autosurgery", context => AutoSurgeryImmunityScenario(context, on: true), requiresMod: AutoSurgeryId),
        new("autosurgery_immunity_off", "autosurgery settings", context => AutoSurgeryImmunityScenario(context, on: false), requiresMod: AutoSurgeryId),
        new("autosurgery_compatibility_off", "autosurgery settings", context => AutoSurgeryImmunityScenario(context, on: false, key: "ModCompatibility"), requiresMod: AutoSurgeryId),
        new("autosurgery_pain_range", "autosurgery", context => AutoSurgeryPainScenario(context, on: true), requiresMod: AutoSurgeryId),
        new("autosurgery_pain_range_off", "autosurgery settings", context => AutoSurgeryPainScenario(context, on: false), requiresMod: AutoSurgeryId),
        new("autosurgery_xenotype", "autosurgery", AutoSurgeryXenotypeScenario, requiresMod: AutoSurgeryId),
        new("autosurgery_xenotype_draws", "autosurgery visuals", AutoSurgeryXenotypeDraws, requiresMod: AutoSurgeryId, needsWindow: true),
        new("autosurgery_hemogen_marker", "autosurgery hemogen", AutoSurgeryHemogenMarker, requiresMod: AutoSurgeryId),
        new("boxed_buildings_idle", "patches boxed", BoxedBuildingsIdle, requiresMod: ReSpliceId + ",dubwise.dubsbadhygiene,VanillaExpanded.Temperature"),
        new("resplice_boxed_machines", "xenogerms", ReSpliceBoxedScenario, requiresMod: ReSpliceId),
        new("xenogerm_duplicator_order", "xenogerms", XenogermDuplicatorOrder, requiresMod: ReSpliceId),
        new("xenogerm_capsules", "xenogerms", context => XenogermCapsules(context, on: true), requiresMod: ReSpliceId),
        new("xenogerm_capsules_off", "xenogerms settings", context => XenogermCapsules(context, on: false), requiresMod: ReSpliceId),
        new("xenogerm_without_archites", "xenogerms", XenogermWithoutArchites, requiresMod: ReSpliceId),
        new("xenogerm_stock", "xenogerms", XenogermStock, requiresMod: ReSpliceId),
        new("xenogerm_selection_grouped", "xenogerms", context => XenogermSelectionScenario(context, on: true)),
        new("xenogerm_selection_off", "xenogerms settings", context => XenogermSelectionScenario(context, on: false)),
        new("xenogerm_autosurgery_keeps_last", "xenogerms autosurgery", context => AutoSurgeryKeepsXenogerm(context, on: true), requiresMod: AutoSurgeryId + "," + ReSpliceId),
        new("xenogerm_autosurgery_keeps_last_off", "xenogerms autosurgery settings", context => AutoSurgeryKeepsXenogerm(context, on: false), requiresMod: AutoSurgeryId + "," + ReSpliceId),
        new("xenogerm_windows_draw", "xenogerms visuals", XenogermWindowsDraw, requiresMod: ReSpliceId, needsWindow: true),
        new("surgery_split_wiring", "surgery setup", SurgerySplitWiring),
        new("surgery_split_bills", "surgery", SurgerySplitBills),
        new("surgery_split_priorities", "surgery", SurgerySplitPriorities),
        new("levels_surgery_medicine_warning", "surgery levels", LevelsSurgeryMedicineWarning, requiresMod: MultiFloorsId),
        new("levels_surgery_order_checks", "surgery levels", LevelsSurgeryOrderChecks, requiresMod: MultiFloorsId),
        new("levels_xenogerm_order", "surgery levels", LevelsXenogermOrder, requiresMod: MultiFloorsId),
        new("esmolas_ticking_container_ticks", "esmolas", context => EsmolasTickingContainersScenario(context, on: true), requiresMod: EsmolasId),
        new("esmolas_ticking_container_off", "esmolas settings", context => EsmolasTickingContainersScenario(context, on: false), requiresMod: EsmolasId),
        new("faction_territories_fast_ownership", "territories", FactionTerritoriesFastOwnershipScenario, requiresMod: FactionTerritoriesId),
        new("faction_territories_world_map_gui", "territories", FactionTerritoriesWorldMapGuiScenario, requiresMod: FactionTerritoriesId),
        new("threat_letter_incursion", "territories threat_letters", context => ThreatLetterIncursionScenario(context, on: true), requiresMod: FactionTerritoriesId),
        new("threat_letter_incursion_off", "territories threat_letters settings", context => ThreatLetterIncursionScenario(context, on: false), requiresMod: FactionTerritoriesId),
        new("threat_letter_hellpods", "threat_letters", context => ThreatLetterHellpodsScenario(context, on: true), requiresMod: "godsfathermixtape.worksitesexpanded"),
        new("threat_letter_hellpods_off", "threat_letters settings", context => ThreatLetterHellpodsScenario(context, on: false), requiresMod: "godsfathermixtape.worksitesexpanded"),
        new("threat_letter_imperial_response", "threat_letters", context => ThreatLetterResponseScenario(context, on: true), requiresMod: "OskarPotocki.VFE.Deserters"),
        new("threat_letter_imperial_response_off", "threat_letters settings", context => ThreatLetterResponseScenario(context, on: false), requiresMod: "OskarPotocki.VFE.Deserters"),
        new("unspawned_pawns_cache", "pawnlists", context => UnspawnedPawnsCacheScenario(context, on: true)),
        new("unspawned_pawns_cache_off", "pawnlists settings", context => UnspawnedPawnsCacheScenario(context, on: false)),
        new("spoil_time_filter_half_cleared_world", "spoiltime", context => SpoilTimeFilterReloadScenario(context, on: true), requiresMod: SpoilTimeId),
        new("spoil_time_filter_reload_off", "spoiltime settings", context => SpoilTimeFilterReloadScenario(context, on: false), requiresMod: SpoilTimeId),
        new("gear_psycasters_mechanitors_only", "gear", context => GearForPsycastersAndMechanitorsScenario(context, on: true)),
        new("gear_psycasters_mechanitors_off", "gear settings", context => GearForPsycastersAndMechanitorsScenario(context, on: false)),
        new("weapon_policies_split", "weapon_policies", context => WeaponPoliciesScenario(context, on: true), requiresMod: AutoArmId),
        new("weapon_policies_off", "weapon_policies settings", context => WeaponPoliciesScenario(context, on: false), requiresMod: AutoArmId),
        new("weapon_policies_copied", "weapon_policies", WeaponPoliciesCopyScenario, requiresMod: AutoArmId),
        new("biosculpter_strips_unlocked_apparel", "biosculpter", context => BiosculpterStripApparelScenario(context, on: true), requiresMod: IdeologyId),
        new("biosculpter_strip_off", "biosculpter settings", context => BiosculpterStripApparelScenario(context, on: false), requiresMod: IdeologyId),
        new("biosculpter_nmm_dressed_can_enter", "biosculpter", context => BiosculpterNudityMattersMoreScenario(context, on: true), requiresMod: IdeologyId + "," + NudityMattersMoreId),
        new("biosculpter_nmm_off", "biosculpter settings", context => BiosculpterNudityMattersMoreScenario(context, on: false), requiresMod: IdeologyId + "," + NudityMattersMoreId),
        new("trade_filters", "trade", context => TradeFiltersScenario(context, on: true)),
        new("trade_filters_off", "trade settings", context => TradeFiltersScenario(context, on: false)),
        new("trade_groups", "trade", TradeGroupsScenario),
        new("trade_totals", "trade", TradeTotalsScenario),
        new("trade_sorters", "trade", TradeSortersScenario),
        new("trade_from_transporters", "trade", context => TradeFromTransportersScenario(context, on: true)),
        new("trade_from_transporters_off", "trade settings", context => TradeFromTransportersScenario(context, on: false)),
        new("trade_sort_memory", "trade transfer", TradeSortMemoryScenario),
        new("trade_drag_patched", "trade setup", TradeDragPatchedScenario),
        new("harmony_infix_probe", "trade setup", HarmonyInfixProbeScenario),
        new("trade_dialog_draws", "trade visuals", TradeDialogDrawsScenario, needsWindow: true),
        new("trade_drag_events", "trade drag", context => TradeDragEventsScenario(context, on: true), needsWindow: true),
        new("trade_drag_events_off", "trade drag settings", context => TradeDragEventsScenario(context, on: false), needsWindow: true),
        new("trade_drag_select_skipped", "trade drag", TradeDragSelectSkippedScenario, requiresMod: "telardo.DragSelect"),
        new("transfer_filters", "trade transfer", context => TransferFiltersScenario(context, on: true)),
        new("transfer_filters_off", "trade transfer settings", context => TransferFiltersScenario(context, on: false)),
        new("transfer_totals", "trade transfer", TransferTotalsScenario),
        new("transfer_dialog_draws", "trade transfer visuals", TransferDialogDrawsScenario, needsWindow: true),
        new("giddyup_patched", "giddyup setup", GiddyUpPatched, requiresMod: GiddyUpId),
        new("giddyup_rider_fetches_waiting_mount", "giddyup", context => GiddyUpFetch(context, on: true), requiresMod: GiddyUpId),
        new("giddyup_fetch_off", "giddyup settings", context => GiddyUpFetch(context, on: false), requiresMod: GiddyUpId),
        new("giddyup_no_fetch_near_mount", "giddyup", GiddyUpNoFetchNearMount, requiresMod: GiddyUpId),
        new("giddyup_mount_keeps_waiting", "giddyup", context => GiddyUpKeepsWaiting(context, on: true), requiresMod: GiddyUpId),
        new("giddyup_keeps_waiting_off", "giddyup settings", context => GiddyUpKeepsWaiting(context, on: false), requiresMod: GiddyUpId),
        new("giddyup_wait_end_leads_to_pen", "giddyup", context => GiddyUpLedToPen(context, on: true), requiresMod: GiddyUpId),
        new("giddyup_led_to_pen_off", "giddyup settings", context => GiddyUpLedToPen(context, on: false), requiresMod: GiddyUpId)
    };

    private static Type SettingsManager => AccessTools.TypeByName("XmlExtensions.SettingsManager");

    private static string GetSetting(
        string key
    )
    {
        var args = new object[] { ModId, key, null };
        return (bool)SettingsManager.GetMethod("TryGetSetting")!.Invoke(null, args)! ? (string)args[2] : null;
    }

    private static void SetSetting(
        string key,
        string value
    )
    {
        if (value == null)
        {
            SettingsManager.GetMethod("DeleteSetting")!.Invoke(null, new object[] { ModId, key });
            return;
        }

        SettingsManager.GetMethod("SetSetting")!.Invoke(null, new object[] { ModId, key, value });
    }

    // Runs with a setting changed, restoring it afterwards
    // Alpha Memes' tea table only loads with Vanilla Brewing Expanded. While it was missing, the minifiable patch failed at it
    // and skipped the buildings listed after it
    private static Task MinifiableAfterMissingDef(
        ScenarioContext context
    )
    {
        foreach (var defName in new[] { "AM_BaptismalFont", "AM_GrogDispenser" })
        {
            context.Check($"{defName} is minifiable", DefDatabase<ThingDef>.GetNamedSilentFail(defName)?.Minifiable == true);
        }

        return Task.CompletedTask;
    }

    private static async Task WithSetting(
        string key,
        string value,
        Func<Task> run
    )
    {
        var was = GetSetting(key);
        SetSetting(key, value);
        try
        {
            await run();
        }
        finally
        {
            SetSetting(key, was);
        }
    }

    private static ThingDef Thing(
        ScenarioContext context,
        string defName
    )
    {
        var def = DefDatabase<ThingDef>.GetNamedSilentFail(defName);
        context.Check($"{defName} exists", def != null);
        return def;
    }

    // The patches apply and their defs are checked at load, before any scenario runs
    private static Task NoLoadErrors(
        ScenarioContext context
    )
    {
        // An optional mod's type reached while the mod is missing, such as a cached delegate's static field that dev mode's
        // ReportProbablyMissingAttributes reads. The error names only the other mod's assembly, not Tweaks.
        var referenced = typeof(Ordo.Tweaks.ShowArmorIndicators).Assembly.GetReferencedAssemblies().Select(name => $"from assembly '{name.Name},").ToList();
        var typeLoads = LoadErrors.With("Could not load type", referenced);
        context.Check($"no type from a mod Tweaks references failed to load: [{string.Join(" | ", typeLoads.Take(3))}]", typeLoads.Count == 0);
        return LoadErrors.Check(context, "Ordo.Tweaks", Touched);
    }

    // A default lives in the settings menu, in TweaksSettings.cs and in each patch. The menu's must match the C# ones, which
    // are used when no setting is saved.
    private static Task SettingDefaults(
        ScenarioContext context
    )
    {
        var expected = new Dictionary<string, string>
        {
            ["ArmorIndicators"] = "true",
            ["SetDefaults"] = "true",
            ["DeteriorationAlertSkipTainted"] = "true",
            ["TatteredApparelAlertItems"] = "true",
            ["KeepInspectTabAcrossMaps"] = "true",
            ["WorkstationsBeforeWallMounted"] = "true",
            ["SharedInteractionSpots"] = "true",
            ["UnskilledWorkBoxes"] = "true",
            ["LinkedWorkTypes"] = "true",
            ["HaulDownedMechs"] = "true",
            ["HaulUnpoweredMechs"] = "true",
            ["MechsKeepWorkPriorities"] = "true",
            ["SkipFoggedIngredients"] = "true",
            ["GroupStorage"] = "true",
            ["GroupGear"] = "true",
            ["ToolsCategory"] = "true",
            ["LimitHemogenFarming"] = "true",
            ["HemogenPackCap"] = "30",
            ["ToolsSwitchForWork"] = "true",
            ["ToolsFetch"] = "true",
            ["ToolsPerPawn"] = "2",
            ["ToolsMainWorkPriority"] = "2",
            ["SkilledConstruction"] = "true",
            ["GravshipKeepsAssignments"] = "true",
            ["KeepConvertingAway"] = "true",
            ["PrepareLandingKeepHighlights"] = "true",
            ["SpeakUpOffMap"] = "true",
            ["ThreatLetters"] = "true",
            ["EsmolasTickingContainers"] = "true",
            ["MechsRegainWeapons"] = "true",
            ["MechsUnloadLeftovers"] = "true",
            ["CombatOnlyAutocast"] = "true",
            ["AutocastInTransporters"] = "true",
            ["MechsKeepWeaponWithoutManipulation"] = "true",
            ["BiosculpterStripApparel"] = "true",
            ["GearForPsycastersAndMechanitors"] = "true",
            ["TradeDragAcrossRows"] = "true",
            ["TradeListFilters"] = "true",
            ["TradeHighlightChanges"] = "true",
            ["TradeTotals"] = "true",
            ["ModCompatibility"] = "true"
        };
        foreach (var (key, value) in expected)
        {
            // Settings for absent mods are listed too, greyed out, so every key has a default whatever's loaded
            var menu = DefaultSetting(key);
            context.Check($"{key}: the menu's default ({menu ?? "none"}) matches the C# default ({value})", menu != null && string.Equals(menu, value, StringComparison.OrdinalIgnoreCase));
        }

        foreach (var removed in new[]
                 {
                     "UnlockAllTrees", "VfeFactoryComponentResearchFix",
                     // Moved to the MultiFloors fork
                     "ResourcesAcrossLevels", "ReadoutAcrossLevels", "BillsAcrossLevels", "AlertsAcrossLevels", "SuperchargersAcrossLevels",
                     "WorkTabPrioritiesAcrossLevels", "ClaimsAcrossLevels", "MultiFloorsFixes", "ChargersAcrossLevels"
                 })
        {
            context.Check($"{removed} was removed with its tweak", DefaultSetting(removed) == null);
        }

        return Task.CompletedTask;
    }

    // Every tweak for another mod is in the menu, in a RequiresMods that's met exactly when its mods are active, and greyed
    // out with a tooltip naming them when not. Reached by reflection, as XML Extensions is.
    private static Task SettingsNeedMods(
        ScenarioContext context
    )
    {
        var menuType = AccessTools.TypeByName("XmlExtensions.SettingsMenuDef");
        var menu = GenDefDatabase.GetDef(menuType, "Ordo_TweaksSettings", false);
        context.Check("the Tweaks settings menu exists", menu != null);
        if (menu == null)
        {
            return Task.CompletedTask;
        }

        var gates = new List<Ordo.Tweaks.RequiresMods>();
        var all = new List<object>();
        Walk(AccessTools.Field(menuType, "settings").GetValue(menu), all);
        gates.AddRange(all.OfType<Ordo.Tweaks.RequiresMods>());

        var labels = gates.Select(gate => Traverse.Create(gate).Field("label").GetValue<string>()).ToList();
        context.Check($"the menu has a RequiresMods for each mod's tweaks: {gates.Count} [{string.Join(", ", labels.Distinct())}]", gates.Count >= 20);

        foreach (var (gate, label) in gates.Zip(labels, (gate, label) => (gate, label)))
        {
            context.Check($"{label}: names its mods", !label.NullOrEmpty() && gate.mods.Count > 0 && gate.settings.Count > 0);
            var active = gate.anyOf ? gate.mods.Any(ModsConfig.IsActive) : gate.mods.All(ModsConfig.IsActive);
            context.Check($"{label}: met ({gate.Met}) exactly when [{string.Join(",", gate.mods)}] {(gate.anyOf ? "any" : "all")} active ({active})", gate.Met == active);
            if (!gate.Met)
            {
                context.Check($"{label}: its tooltip names it: {gate.MissingTip}", gate.MissingTip.Contains(label));
            }

            // Its settings' keys are registered either way, so the code reading them gets the saved value or the default
            var keyed = new List<object>();
            Walk(gate.settings, keyed);
            foreach (var key in keyed.Select(setting => Traverse.Create(setting).Field("key").GetValue<string>()).Where(key => key != null).Distinct())
            {
                context.Check($"{label}: {key} has a default", DefaultSetting(key) != null);
            }
        }

        context.Check(
            "this profile is missing at least one of the mods, so a gate is shown greyed out",
            gates.Any(gate => !gate.Met)
        );
        return Task.CompletedTask;
    }

    // Every setting in a list, and in the lists inside it, whatever kind of container holds them
    private static void Walk(
        object list,
        List<object> found
    )
    {
        if (list is not System.Collections.IEnumerable settings)
        {
            return;
        }

        foreach (var setting in settings)
        {
            if (setting == null)
            {
                continue;
            }

            found.Add(setting);
            foreach (var field in AccessTools.GetDeclaredFields(setting.GetType()).Concat(AccessTools.GetDeclaredFields(setting.GetType().BaseType)))
            {
                if (field.FieldType.IsGenericType && field.FieldType.GetGenericTypeDefinition() == typeof(List<>) && field.FieldType.GetGenericArguments()[0].Name == "SettingContainer")
                {
                    Walk(field.GetValue(setting), found);
                }
            }
        }
    }

    // The settings menu's default for a key, or null when the menu has no such setting (XML Extensions throws for those)
    private static string DefaultSetting(
        string key
    )
    {
        try
        {
            return (string)SettingsManager.GetMethod("GetDefaultValue")!.Invoke(null, new object[] { ModId, key });
        }
        catch (TargetInvocationException)
        {
            return null;
        }
    }

    private static Task LightMechsStandardCharger(
        ScenarioContext context
    )
    {
        var charger = Thing(context, "StandardRecharger");
        var classes = charger?.building.requiredMechWeightClasses?.Select(weight => weight.defName).ToList() ?? new List<string>();
        context.Check($"the standard recharger takes light mechs: [{string.Join(", ", classes)}]", classes.Contains("Light"));
        return Task.CompletedTask;
    }

    private static Task MechItemsAtMachiningTable(
        ScenarioContext context
    )
    {
        var encoder = Thing(context, "SubcoreEncoder");
        var table = Thing(context, "TableMachining");
        if (encoder == null || table == null)
        {
            return Task.CompletedTask;
        }

        var missing = encoder.AllRecipes.Where(recipe => !table.AllRecipes.Contains(recipe)).Select(recipe => recipe.defName).ToList();
        context.Check($"the subcore encoder has recipes: {encoder.AllRecipes.Count}", encoder.AllRecipes.Count > 0);
        context.Check($"every subcore encoder recipe is also at the machining table; missing: [{string.Join(", ", missing)}]", missing.Count == 0);
        return Task.CompletedTask;
    }

    private static Task SmallMechsInLargeGestator(
        ScenarioContext context
    )
    {
        var small = Thing(context, "MechGestator");
        var large = Thing(context, "LargeMechGestator");
        if (small == null || large == null)
        {
            return Task.CompletedTask;
        }

        var missing = small.AllRecipes.Where(recipe => !large.AllRecipes.Contains(recipe)).Select(recipe => recipe.defName).ToList();
        context.Check($"the mech gestator has recipes: {small.AllRecipes.Count}", small.AllRecipes.Count > 0);
        context.Check($"every mech gestator recipe is also at the large one; missing: [{string.Join(", ", missing)}]", missing.Count == 0);
        return Task.CompletedTask;
    }

    private static Task MechanoidUpgrades(
        ScenarioContext context
    )
    {
        var basic = Thing(context, "MU_BasicUpgradesAssembler");
        var advanced = Thing(context, "MU_AdvancedUpgradesAssembler");
        if (basic != null && advanced != null)
        {
            var missing = basic.AllRecipes.Where(recipe => !advanced.AllRecipes.Contains(recipe)).Select(recipe => recipe.defName).ToList();
            context.Check($"the basic assembler has recipes: {basic.AllRecipes.Count}", basic.AllRecipes.Count > 0);
            context.Check($"every basic assembler recipe is also at the advanced one; missing: [{string.Join(", ", missing)}]", missing.Count == 0);
        }

        return Minifiable(context, "BuildingsProduction", "MU_MechUpgrader");
    }

    private static List<string> WorkTypes(
        ThingDef mech
    )
    {
        return mech?.race.mechEnabledWorkTypes?.Select(work => work.defName).ToList() ?? new List<string>();
    }

    // Complex Jobs always has its deliver work type. Its merge work type is optional and off by default, so lifters get it only
    // when it exists. Fantasy Biotech's lifter gets the same.
    private static Task ComplexJobsLifter(
        ScenarioContext context
    )
    {
        var merge = DefDatabase<WorkTypeDef>.GetNamedSilentFail("FSFMerge") != null;
        foreach (var defName in new[] { "Mech_Lifter", "VR_Construct_Lifter" })
        {
            var lifter = DefDatabase<ThingDef>.GetNamedSilentFail(defName);
            if (lifter == null)
            {
                context.Check("only Fantasy Biotech's lifter can be missing", defName == "VR_Construct_Lifter" && !ModsConfig.IsActive("vr.fantasy.biotech"));
                continue;
            }

            var work = WorkTypes(lifter);
            context.Check($"{defName} can deliver: [{string.Join(", ", work)}]", work.Contains("FSFDeliver"));
            context.Check($"{defName} can merge exactly when Complex Jobs' merge work type exists ({merge}): [{string.Join(", ", work)}]", work.Contains("FSFMerge") == merge);
        }

        return Task.CompletedTask;
    }

    private static Task SimpleImproveConstructoid(
        ScenarioContext context
    )
    {
        foreach (var defName in new[] { "Mech_Constructoid", "VR_Construct_Constructoid" })
        {
            var constructoid = DefDatabase<ThingDef>.GetNamedSilentFail(defName);
            if (constructoid == null)
            {
                context.Check("only Fantasy Biotech's constructoid can be missing", defName == "VR_Construct_Constructoid" && !ModsConfig.IsActive("vr.fantasy.biotech"));
                continue;
            }

            var work = WorkTypes(constructoid);
            context.Check($"{defName} can improve: [{string.Join(", ", work)}]", work.Contains("WorkType_Improving"));
        }

        return Task.CompletedTask;
    }

    private static Task VseCriticalPassion(
        ScenarioContext context
    )
    {
        var type = AccessTools.TypeByName("VSE.Passions.PassionDef");
        var critical = type == null ? null : GenDefDatabase.GetDefSilentFail(type, "VSE_Critical");
        var rate = critical == null ? null : AccessTools.Field(type, "learnRateFactorOther")?.GetValue(critical);
        context.Check($"VSE's Critical passion learns other skills at 0.75: {rate ?? "not found"}", rate is float value && Mathf.Approximately(value, 0.75f));
        return Task.CompletedTask;
    }

    private static Task BlacksmithGloves(
        ScenarioContext context
    )
    {
        var gloves = Thing(context, "AMT_Handwear_BlacksmithGloves");
        var speed = gloves?.equippedStatOffsets?.Where(offset => offset.stat == StatDefOf.WorkSpeedGlobal).Select(offset => offset.value).ToList() ?? new List<float>();
        context.Check($"the blacksmith gloves give exactly one +25% global work speed: [{string.Join(", ", speed)}]", speed.Count == 1 && Mathf.Approximately(speed[0], 0.25f));
        return Task.CompletedTask;
    }

    private static Task VfePowerGenerators(
        ScenarioContext context
    )
    {
        foreach (var (defName, watts) in new[]
                 {
                     ("VFE_PortableWoodFiredGenerator", 200f), ("VFE_PortableChemfuelPoweredGenerator", 200f),
                     ("VFE_IndustrialWoodFiredGenerator", 3000f), ("VFE_IndustrialChemfuelPoweredGenerator", 3000f)
                 })
        {
            var power = Thing(context, defName)?.GetCompProperties<CompProperties_Power>();
            context.Check($"{defName} makes {watts} W: {(power == null ? "no power comp" : -power.PowerConsumption + " W")}", power != null && Mathf.Approximately(-power.PowerConsumption, watts));
        }

        return Minifiable(context, "BuildingsPower", "VFE_IndustrialWoodFiredGenerator", "VFE_IndustrialChemfuelPoweredGenerator");
    }

    // Can be uninstalled, sits in the given stockpile category, and has a mass, which 1.7 needs for anything haulable
    private static Task Minifiable(
        ScenarioContext context,
        string category,
        params string[] defNames
    )
    {
        foreach (var defName in defNames)
        {
            var def = Thing(context, defName);
            if (def == null)
            {
                continue;
            }

            var categories = def.thingCategories?.Select(thingCategory => thingCategory.defName).ToList() ?? new List<string>();
            context.Check($"{defName} can be uninstalled: minifiedDef={def.minifiedDef?.defName ?? "none"}", def.Minifiable);
            context.Check($"{defName} is in {category}: [{string.Join(", ", categories)}]", categories.Contains(category));
            context.Check($"{defName} has a mass: {def.GetStatValueAbstract(StatDefOf.Mass)}", def.statBases?.Any(stat => stat.stat == StatDefOf.Mass && stat.value > 0f) == true);
        }

        return Task.CompletedTask;
    }

    private static Task VfeFabricationBench(
        ScenarioContext context
    )
    {
        var bench = Thing(context, "VFE_ComponentFabricationBench");
        var links = bench?.GetCompProperties<CompProperties_AffectedByFacilities>()?.linkableFacilities?.Select(facility => facility.defName).ToList() ?? new List<string>();
        context.Check($"the component fabrication bench links to the fabrication cabinet: [{string.Join(", ", links)}]", links.Contains("VFE_FabricationCabinet"));
        return Minifiable(context, "BuildingsProduction", "VFE_ComponentFabricationBench");
    }

    private static Task DubsWellsOnGravships(
        ScenarioContext context
    )
    {
        foreach (var defName in new[] { "WaterWellInlet", "DeepWaterWellInlet" })
        {
            var workers = Thing(context, defName)?.placeWorkers?.Select(worker => worker.Name).ToList() ?? new List<string>();
            context.Check($"{defName} can go on substructure: [{string.Join(", ", workers)}]", !workers.Contains("PlaceWorker_InvalidOverSubstructure"));
        }

        return Task.CompletedTask;
    }

    // NoDuplicateThingCategories: no def lists a category twice, and the buildings the minify mods fight over stay
    // minifiable in BuildingsMisc. The patch applies at load, so there's no "off" scenario.
    private static Task NoDuplicateThingCategories(
        ScenarioContext context
    )
    {
        var duplicated = DefDatabase<ThingDef>.AllDefs
            .Where(def => def.thingCategories != null && def.thingCategories.Count != def.thingCategories.Distinct().Count())
            .Select(def => def.defName)
            .ToList();
        context.Check($"no def lists a category twice: [{string.Join(", ", duplicated.Take(10))}]", duplicated.Count == 0);

        var errors = Log.Messages
            .Where(message => message.type == LogMessageType.Error && message.text.Contains("has duplicate thingCategory"))
            .Select(message => message.text.Split('\n')[0])
            .Distinct()
            .ToList();
        context.Check($"no duplicate category load errors: [{string.Join(" | ", errors.Take(6))}]", errors.Count == 0);

        foreach (var defName in new[] { "WastepackAtomizer", "BasicRecharger", "StandardRecharger" })
        {
            var def = Thing(context, defName);
            if (def == null)
                continue;

            var categories = string.Join(", ", def.thingCategories?.Select(c => c.defName) ?? Enumerable.Empty<string>());
            context.Check($"{defName} is minifiable in BuildingsMisc once: [{categories}]",
                def.Minifiable && def.thingCategories?.Count(c => c.defName == "BuildingsMisc") == 1);
        }

        return Task.CompletedTask;
    }

    // Floating text the game threw, recorded by a temporary patch on MoteMaker.ThrowText. Headless, motes aren't drawn, but
    // the call is still made.
    private static readonly List<(string Text, Color Color, Map Map)> Texts = new();

    private static void RecordText(
        string text,
        Color color,
        Map map
    )
    {
        Texts.Add((text, color, map));
    }

    private static async Task RecordingTexts(
        Func<Task> run
    )
    {
        var harmony = new Harmony(HarmonyId);
        var throwText = AccessTools.Method(typeof(MoteMaker), nameof(MoteMaker.ThrowText), new[] { typeof(Vector3), typeof(Map), typeof(string), typeof(Color), typeof(float) });
        Texts.Clear();
        try
        {
            harmony.Patch(throwText, prefix: new HarmonyMethod(typeof(TweaksScenarios), nameof(RecordText)));
            await run();
        }
        finally
        {
            harmony.UnpatchAll(HarmonyId);
        }
    }

    private static bool Struck(
        string text
    )
    {
        return text.Contains('̶');
    }

    private static Pawn Armored(
        ScenarioContext context,
        int x,
        string apparel,
        ThingDef stuff
    )
    {
        var pawn = context.Colonist(x, 0);
        pawn.apparel.Wear((Apparel)ThingMaker.MakeThing(ThingDef.Named(apparel), stuff), false);
        return pawn;
    }

    // For every hit: armor that deflected or reduced it shows the blocked amount struck through, white for metal armor and
    // cyan otherwise, and damage that got through shows in red
    private static Task ArmorNumbers(
        ScenarioContext context
    )
    {
        var problems = new List<string>();
        var seen = new HashSet<string>();
        return RecordingTexts(() =>
        {
            Rand.PushState(4242);
            try
            {
                foreach (var pawn in new[]
                         {
                             Armored(context, -2, "Apparel_PlateArmor", ThingDefOf.Steel),
                             Armored(context, 2, "Apparel_FlakVest", null),
                             context.Colonist(6, 0)
                         })
                {
                    var torso = pawn.RaceProps.body.corePart;
                    for (var hit = 0; hit < 25 && !pawn.Dead; hit++)
                    {
                        Texts.Clear();
                        var result = pawn.TakeDamage(new DamageInfo(DamageDefOf.Cut, 4f, hitPart: torso));
                        var blocked = result.deflected || result.diminished;
                        var struck = Texts.Where(text => Struck(text.Text)).ToList();
                        var red = Texts.Where(text => !Struck(text.Text)).ToList();
                        var metalBlock = result.deflectedByMetalArmor || result.diminishedByMetalArmor;

                        if (blocked != (struck.Count == 1))
                        {
                            problems.Add($"blocked={blocked} but {struck.Count} struck numbers");
                        }
                        else if (blocked)
                        {
                            seen.Add(metalBlock ? "white" : "cyan");
                            if (struck[0].Color != (metalBlock ? Color.white : Color.cyan))
                            {
                                problems.Add($"blocked by {(metalBlock ? "metal" : "other")} armor shown in {struck[0].Color}");
                            }
                        }

                        var dealt = result.totalDamageDealt >= 0.01f;
                        if (dealt != (red.Count == 1) || dealt && (red[0].Color != Color.red || red[0].Text != result.totalDamageDealt.ToString("F0")))
                        {
                            problems.Add($"dealt {result.totalDamageDealt} but shown [{string.Join(", ", red.Select(text => text.Text))}]");
                        }
                        else if (dealt)
                        {
                            seen.Add("red");
                        }
                    }

                }
            }
            finally
            {
                Rand.PopState();
            }

            context.Check($"every hit's numbers matched its result: [{string.Join("; ", problems.Distinct().Take(5))}]", problems.Count == 0);
            context.Check($"metal (white), other armor (cyan) and damage (red) numbers were all seen: [{string.Join(", ", seen)}]", seen.SetEquals(new[] { "white", "cyan", "red" }));
            return Task.CompletedTask;
        });
    }

    // A killing blow despawns the pawn, so the numbers go where its corpse is
    private static Task ArmorNumbersKillingBlow(
        ScenarioContext context
    )
    {
        var pawn = context.Colonist(0, 0);
        return RecordingTexts(() =>
        {
            pawn.TakeDamage(new DamageInfo(DamageDefOf.Bomb, 500f, hitPart: pawn.RaceProps.body.corePart));
            context.Check("the pawn died", pawn.Dead);
            context.Check($"the killing blow's damage was shown on the map: [{string.Join(", ", Texts.Select(text => text.Text))}]", Texts.Any(text => !Struck(text.Text) && text.Map == context.Map));
            return Task.CompletedTask;
        });
    }

    private static Task ArmorNumbersOff(
        ScenarioContext context
    )
    {
        var pawn = Armored(context, 0, "Apparel_PlateArmor", ThingDefOf.Steel);
        return WithSetting("ArmorIndicators", "false", () => RecordingTexts(() =>
        {
            for (var hit = 0; hit < 5; hit++)
            {
                pawn.TakeDamage(new DamageInfo(DamageDefOf.Cut, 4f, hitPart: pawn.RaceProps.body.corePart));
            }

            context.Check($"with the setting off, no numbers: [{string.Join(", ", Texts.Select(text => text.Text))}]", Texts.Count == 0);
            return Task.CompletedTask;
        }));
    }

    // A WVC shutdown zone, made by reflection since BridgeTools has no reference to WVC. Delete it afterwards: stage cleanup
    // doesn't remove zones.
    internal static Zone ShutdownZone(
        ScenarioContext context,
        IEnumerable<IntVec3> cells,
        Map map = null
    )
    {
        map ??= context.Map;
        var type = AccessTools.TypeByName("WVC_WorkModes.Zone_MechanoidShutdown");
        var zone = (Zone)Activator.CreateInstance(type, map.zoneManager);
        map.zoneManager.RegisterZone(zone);
        foreach (var cell in cells)
        {
            zone.AddCell(cell);
        }

        return zone;
    }

    // Downed by losing what it moves with, as a fight would leave it
    internal static Pawn DownedMech(
        ScenarioContext context,
        int x,
        int z
    )
    {
        var mechanitor = context.Mechanitor(-12, 6);
        var mech = context.ControlledMech("Mech_Lifter", mechanitor, x, z);
        foreach (var part in mech.health.hediffSet.GetNotMissingParts().Where(part => part.def.tags.Contains(BodyPartTagDefOf.MovingLimbCore)).ToList())
        {
            mech.health.AddHediff(HediffDefOf.MissingBodyPart, part);
        }

        context.Check($"the mech is downed: {Stage.Describe(mech)}", mech.Downed && !mech.Dead);
        return mech;
    }

    private static Task HaulDownedMech(
        ScenarioContext context
    ) => HaulsDownedMech(context, chargerFree: false);

    private static async Task HaulsDownedMech(
        ScenarioContext context,
        bool chargerFree
    )
    {
        var mech = DownedMech(context, 0, 0);
        if (chargerFree)
        {
            await FreeCharger(context, mech, 6, 6);
        }

        var cells = CellRect.CenteredOn(context.Cell(10, 0), 1).Cells.ToList();
        var zone = ShutdownZone(context, cells);
        var hauler = context.Worker(-6, 0, WorkTypeDefOf.Hauling);
        var hauled = false;
        await context.Until($"the hauler takes the mech to the zone: hauler {Stage.Describe(hauler)}; mech at {mech.PositionHeld}", () =>
        {
            hauled |= hauler.CurJobDef?.defName == "HaulMechForRepair";
            return mech.Spawned && cells.Contains(mech.Position);
        }, 2500);
        context.Check("it was the tweak's job that moved it", hauled);
    }

    private static async Task HaulDownedMechOff(
        ScenarioContext context
    )
    {
        var mech = DownedMech(context, 0, 0);
        var start = mech.Position;
        var zone = ShutdownZone(context, CellRect.CenteredOn(context.Cell(10, 0), 1).Cells);
        await WithSetting("HaulDownedMechs", "false", async () =>
        {
            var hauler = context.Worker(-6, 0, WorkTypeDefOf.Hauling);
            var giver = DefDatabase<WorkGiverDef>.GetNamed("Ordo_HaulMechForRepair").Worker;
            context.Check("with the setting off, the work giver skips", giver.ShouldSkip(hauler));
            await context.Step(600);
            context.Check($"the mech stayed where it was: {mech.PositionHeld}, hauler {Stage.Describe(hauler)}", mech.Spawned && mech.Position == start);
        });
    }

    // A light-mech charger on a power net: a charged battery nearby, which it connects to by itself
    private static async Task<Building_MechCharger> FreeCharger(
        ScenarioContext context,
        Pawn mech,
        int x,
        int z
    )
    {
        var charger = (Building_MechCharger)context.Build(ThingDef.Named("BasicRecharger"), x, z);
        var battery = context.Build(ThingDef.Named("Battery"), x + 2, z);
        battery.GetComp<CompPowerBattery>().SetStoredEnergyPct(1f);
        await context.Until($"the charger is powered: net {charger.PowerComp.PowerNet != null}", () => charger.CanPawnChargeCurrently(mech), 300, 30);
        return charger;
    }

    private static WorkGiver_Scanner DownedGiver => (WorkGiver_Scanner)DefDatabase<WorkGiverDef>.GetNamed("Ordo_HaulMechForRepair").Worker;

    // Vanilla's HaulMechsToCharger takes a downed mech below its recharge limit to a free charger, so the downed-mech tweak leaves
    // it alone instead of carrying it away to the zone
    private static async Task HaulDownedMechChargerFree(
        ScenarioContext context
    )
    {
        var mech = DownedMech(context, 0, 0);
        mech.needs.energy.CurLevelPercentage = 0.1f;
        var charger = await FreeCharger(context, mech, 6, 6);
        var cells = CellRect.CenteredOn(context.Cell(10, 0), 1).Cells.ToList();
        var zone = ShutdownZone(context, cells);
        var hauler = context.Worker(-6, 0, WorkTypeDefOf.Hauling);
        context.Check("the tweak has no job for it while a charger is free", !DownedGiver.HasJobOnThing(hauler, mech));
        var tweak = false;
        var vanilla = false;
        await context.Until($"the hauler takes the mech to the charger: hauler {Stage.Describe(hauler)}; mech {Stage.Describe(mech)} at {mech.PositionHeld}", () =>
        {
            tweak |= hauler.CurJobDef?.defName == "HaulMechForRepair";
            vanilla |= hauler.CurJobDef == JobDefOf.HaulMechToCharger;
            return mech.Spawned && hauler.carryTracker.CarriedThing == null && (mech.Position == charger.InteractionCell || cells.Contains(mech.Position));
        }, 2500);
        context.Check("the tweak's job never ran", !tweak);
        context.Check("vanilla's HaulMechToCharger carried it", vanilla);
        context.Check($"the mech is at the charger, not in the zone: {mech.Position}, charger at {charger.InteractionCell}", mech.Position == charger.InteractionCell);
    }

    // At full energy a downed mech isn't vanilla's to take to a charger, so the tweak still carries it to the zone
    private static Task HaulDownedMechFullChargerFree(
        ScenarioContext context
    ) => HaulsDownedMech(context, chargerFree: true);

    private static WorkGiver_Scanner UnpoweredGiver => (WorkGiver_Scanner)DefDatabase<WorkGiverDef>.GetNamed("Ordo_HaulMechToShutdownZone").Worker;

    // A light mech (a lifter) out of power: its energy need puts it into self-shutdown on its next interval
    internal static async Task<Pawn> UnpoweredMech(
        ScenarioContext context,
        int x,
        int z
    )
    {
        var mechanitor = context.Mechanitor(-12, 6);
        var mech = context.ControlledMech("Mech_Lifter", mechanitor, x, z);
        mech.needs.energy.CurLevel = 0f;
        await context.Until($"the mech shuts down for lack of power: {Stage.Describe(mech)}", () => mech.needs.energy.IsLowEnergySelfShutdown, 900, 30);
        context.Check($"it's not downed: {Stage.Describe(mech)}", !mech.Downed);
        return mech;
    }

    // The hauler carries it to the zone with the tweak's job, and it shuts down there. Once in the zone, it isn't hauled again.
    private static async Task<bool> HauledToZone(
        ScenarioContext context,
        Pawn mech,
        Pawn hauler,
        ICollection<IntVec3> cells
    )
    {
        var hauled = false;
        var arrived = await context.Until($"the hauler takes the mech to the zone: hauler {Stage.Describe(hauler)}; mech at {mech.PositionHeld}", () =>
        {
            hauled |= hauler.CurJobDef?.defName == "Ordo_HaulMechToShutdownZone";
            return mech.Spawned && cells.Contains(mech.Position) && hauler.carryTracker.CarriedThing == null;
        }, 2500);
        context.Check("it was the tweak's job that moved it", hauled);
        await context.Until($"it shuts down again where it was put: {Stage.Describe(mech)}", () => mech.needs.energy.IsLowEnergySelfShutdown, 300, 30);
        context.Check($"it's still in the zone: {mech.Position}", cells.Contains(mech.Position));
        context.Check("in the zone, it isn't hauled again", !UnpoweredGiver.HasJobOnThing(hauler, mech));
        return arrived;
    }

    private static async Task HaulUnpoweredMechNoCharger(
        ScenarioContext context
    )
    {
        var mech = await UnpoweredMech(context, 0, 0);
        var cells = CellRect.CenteredOn(context.Cell(10, 0), 1).Cells.ToList();
        var zone = ShutdownZone(context, cells);
        var hauler = context.Worker(-6, 0, WorkTypeDefOf.Hauling);
        await HauledToZone(context, mech, hauler, cells);
    }

    // A charger with no power net can't charge anything, so vanilla has nowhere to take the mech. The tweak picks the zone cell
    // nearest that charger.
    private static async Task HaulUnpoweredMechNearCharger(
        ScenarioContext context
    )
    {
        var mech = await UnpoweredMech(context, 0, -6);
        var charger = (Building_MechCharger)context.Build(ThingDef.Named("BasicRecharger"), 10, 6);
        context.Check("the charger can't charge the mech", !charger.CanPawnChargeCurrently(mech));
        var cells = Enumerable.Range(-8, 18).Select(x => context.Cell(x, 2)).ToList();
        var zone = ShutdownZone(context, cells);
        var nearest = cells.OrderBy(cell => cell.DistanceToSquared(charger.InteractionCell)).First();
        var hauler = context.Worker(-6, -6, WorkTypeDefOf.Hauling);
        if (await HauledToZone(context, mech, hauler, cells))
        {
            context.Check($"it was put on the zone cell nearest the charger: {mech.Position}, nearest {nearest}, charger at {charger.InteractionCell}", mech.Position == nearest);
        }
    }

    // A charged battery puts the charger on a power net, so vanilla's HaulMechsToCharger takes the mech to it, and the tweak stays
    // out of the way, zone or not.
    private static async Task HaulUnpoweredMechChargerFree(
        ScenarioContext context
    )
    {
        var mech = await UnpoweredMech(context, 0, 0);
        await FreeCharger(context, mech, 6, 6);
        var cells = CellRect.CenteredOn(context.Cell(10, 0), 1).Cells.ToList();
        var zone = ShutdownZone(context, cells);
        var hauler = context.Worker(-6, 0, WorkTypeDefOf.Hauling);
        context.Check("the tweak has no job while a charger is free", !UnpoweredGiver.HasJobOnThing(hauler, mech));
        var tweak = false;
        await context.Until($"the hauler takes the mech to the charger: hauler {Stage.Describe(hauler)}; mech {Stage.Describe(mech)}", () =>
        {
            tweak |= hauler.CurJobDef?.defName == "Ordo_HaulMechToShutdownZone";
            return mech.CurJobDef == JobDefOf.MechCharge;
        }, 2500);
        context.Check("the tweak's job never ran", !tweak);
    }

    // A lifter set to haul at priority 1 is killed and resurrected. With the tweak, it hauls at 1 again; without, vanilla's
    // EnableAndInitialize resets it to the default (3, or Work Tab's default priority)
    private static async Task MechWorkPrioritiesScenario(
        ScenarioContext context,
        bool on
    )
    {
        await WithSetting("MechsKeepWorkPriorities", on ? "true" : "false", async () =>
        {
            var mechanitor = context.Mechanitor(-12, 6);
            var mech = context.ControlledMech("Mech_Lifter", mechanitor, 0, 0);
            var hauling = WorkTypeDefOf.Hauling;
            context.Check($"the lifter can haul: {Stage.Describe(mech)}", mech.workSettings != null && !mech.WorkTypeIsDisabled(hauling));
            mech.workSettings.SetPriority(hauling, 1);

            mech.Kill(null);
            context.Check($"the lifter died: {Stage.Describe(mech)}", mech.Dead && mech.Corpse != null && mech.workSettings == null);
            await context.Step(60);

            context.Check("the lifter came back", ResurrectionUtility.TryResurrect(mech));
            var priority = mech.workSettings?.GetPriority(hauling) ?? -1;
            if (on)
                context.Check($"it hauls at priority 1 again: {priority}", priority == 1);
            else
                context.Check($"with the setting off, its priority was reset: {priority}", priority is > 1 and <= 4);
            var stored = Current.Game.GetComponent<Ordo.Tweaks.GameComponent_MechWorkPriorities>()?.Take(mech);
            context.Check("no copy of its priorities is left behind", stored == null);
        });
    }

    // The game is saved and loaded while the lifter is dead: a dead pawn counts as destroyed, and the game writes a reference to
    // a destroyed thing as null unless told not to
    private static async Task MechWorkPrioritiesSaved(
        ScenarioContext context
    )
    {
        await WithSetting("MechsKeepWorkPriorities", "true", async () =>
        {
            var mechanitor = context.Mechanitor(-12, 6);
            var mech = context.ControlledMech("Mech_Lifter", mechanitor, 0, 0);
            var hauling = WorkTypeDefOf.Hauling;
            mech.workSettings.SetPriority(hauling, 1);
            mech.Kill(null);
            context.Check($"the lifter died: {Stage.Describe(mech)}", mech.Dead && mech.Corpse != null);
            await context.Step(60);

            var component = Ordo.Tweaks.GameComponent_MechWorkPriorities.Instance;
            Ordo.Tweaks.GameComponent_MechWorkPriorities loaded = null;
            var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ordo_mechpriorities_save_test.xml");
            try
            {
                Scribe.saver.InitSaving(path, "test");
                Scribe_Deep.Look(ref component, "component", Current.Game);
                Scribe.saver.FinalizeSaving();
                context.Check("the save names the dead lifter", System.IO.File.ReadAllText(path).Contains($"<li>{mech.GetUniqueLoadID()}</li>"));

                // The mech isn't in this file, so its reference is registered by hand, as the game's own load does
                Scribe.loader.InitLoading(path);
                Scribe.loader.crossRefs.loadedObjectDirectory.RegisterLoaded(mech);
                Scribe_Deep.Look(ref loaded, "component", Current.Game);
                Scribe.loader.FinalizeLoading();
            }
            finally
            {
                Scribe.ForceStop();
                System.IO.File.Delete(path);
            }

            // Only what was loaded may bring the priority back
            component.Take(mech);
            var saved = loaded?.Take(mech);
            context.Check("its priorities were loaded", saved != null);
            if (saved != null)
                component.Set(mech, saved);

            context.Check("the lifter came back", ResurrectionUtility.TryResurrect(mech));
            var priority = mech.workSettings?.GetPriority(hauling) ?? -1;
            context.Check($"it hauls at priority 1 again: {priority}", priority == 1);
        });
    }

    private static async Task HaulUnpoweredMechOff(
        ScenarioContext context
    )
    {
        var mech = await UnpoweredMech(context, 0, 0);
        var start = mech.Position;
        var zone = ShutdownZone(context, CellRect.CenteredOn(context.Cell(10, 0), 1).Cells);
        await WithSetting("HaulUnpoweredMechs", "false", async () =>
        {
            var hauler = context.Worker(-6, 0, WorkTypeDefOf.Hauling);
            context.Check("with the setting off, the work giver skips", UnpoweredGiver.ShouldSkip(hauler));
            await context.Step(600);
            context.Check($"the mech stayed where it was: {mech.PositionHeld}, hauler {Stage.Describe(hauler)}", mech.Spawned && mech.Position == start);
        });
    }

    // A hauler takes the mech to destMap, where jobName (a same-map job) finishes the trip and done becomes true. With
    // crossLevel, the fork's cross-level job must have carried it there; without, it mustn't have.
    internal static async Task<bool> CarriedTo(
        ScenarioContext context,
        Pawn mech,
        Pawn hauler,
        Map destMap,
        string destination,
        string jobName,
        bool crossLevel,
        Func<bool> done,
        string carryJobName = "MF_Ordo_CarryMechToCharger"
    )
    {
        var carried = false;
        var hauled = false;
        // Each change in what the hauler is doing, and who holds the mech, for when it goes wrong
        var trace = new List<string>();
        _tracedHauler = hauler;
        TracedJobEnds.Clear();
        var harmony = new Harmony(HarmonyId);
        harmony.Patch(AccessTools.Method(typeof(Verse.AI.Pawn_JobTracker), nameof(Verse.AI.Pawn_JobTracker.EndCurrentJob)),
            prefix: new HarmonyMethod(typeof(TweaksScenarios), nameof(RecordJobEnd)));
        bool arrived;
        try
        {
            arrived = await context.Until(
                $"the hauler takes the mech to {destination}: hauler {Stage.Describe(hauler)} on {hauler.MapHeld}; mech {Stage.Describe(mech)} on {mech.MapHeld}",
                () =>
                {
                    var holder = (mech.ParentHolder as Pawn_CarryTracker)?.pawn;
                    var state = $"{hauler.CurJobDef?.defName}/{hauler.jobs?.curDriver?.CurToilIndex} at {hauler.PositionHeld} on {hauler.MapHeld}, "
                                + $"mech held by {(holder == null ? "nobody" : $"{holder.LabelShort} ({holder.CurJobDef?.defName})")}";
                    if (trace.Count == 0 || trace[^1] != state)
                    {
                        trace.Add(state);
                    }

                    carried |= hauler.CurJobDef?.defName == carryJobName;
                    hauled |= hauler.CurJobDef?.defName == jobName && hauler.Map == destMap;
                    return done() && hauler.carryTracker.CarriedThing == null;
                }, 4000);
        }
        finally
        {
            harmony.UnpatchAll(HarmonyId);
            _tracedHauler = null;
        }

        var traced = $"hauler's trace: {string.Join(" | ", trace.Take(30))}; jobs ended: {string.Join(" | ", TracedJobEnds.Take(20))}";
        context.Check(traced, arrived && carried == crossLevel && hauled);
        context.Check(crossLevel ? "the cross-level job carried it" : "the cross-level job wasn't needed", carried == crossLevel);
        context.Check($"{jobName} took it to {destination}", hauled);
        return arrived;
    }

    // With chargers on the ground taken or missing, a hauler carries the mech up to the free one upstairs, where it charges
    private static Task<bool> ChargedUpstairs(
        ScenarioContext context,
        Pawn mech,
        Pawn hauler,
        UpperLevel level
    ) => CarriedTo(context, mech, hauler, level.Map, "the charger upstairs", "MF_Ordo_DeliverMechToCharger", crossLevel: true,
        () => mech.Spawned && mech.Map == level.Map && mech.CurJobDef == JobDefOf.MechCharge);

    // Chargers on other levels are the MultiFloors fork's (MultiFloors.Ordo.ChargersAcrossLevels); these scenarios are
    // registered in its scenario list, and use the zone helpers here
    internal static WorkGiver_Scanner ChargerGiver => (WorkGiver_Scanner)DefDatabase<WorkGiverDef>.GetNamed("MF_Ordo_HaulMechToChargerOnOtherLevel").Worker;

    internal static async Task LevelsUnpoweredMechToCharger(
        ScenarioContext context
    )
    {
        var mech = await UnpoweredMech(context, 0, 0);
        using var level = new UpperLevel(context);
        await level.FreeCharger(context, mech);
        var hauler = context.Worker(-6, 0, WorkTypeDefOf.Hauling);
        await ChargedUpstairs(context, mech, hauler, level);
    }

    // Vanilla takes a downed mech below its recharge limit to a free charger, so the tweak does the same across levels
    internal static async Task LevelsDownedMechToCharger(
        ScenarioContext context
    )
    {
        var mech = DownedMech(context, 0, 0);
        mech.needs.energy.CurLevelPercentage = 0.1f;
        using var level = new UpperLevel(context);
        await level.FreeCharger(context, mech);
        var hauler = context.Worker(-6, 0, WorkTypeDefOf.Hauling);
        await ChargedUpstairs(context, mech, hauler, level);
    }

    // A free charger upstairs wins over a zone on the mech's own level: charging beats waiting
    internal static async Task LevelsChargerBeatsZone(
        ScenarioContext context
    )
    {
        var mech = await UnpoweredMech(context, 0, 0);
        using var level = new UpperLevel(context);
        await level.FreeCharger(context, mech);
        var zone = ShutdownZone(context, CellRect.CenteredOn(context.Cell(-6, -8), 1).Cells);
        var hauler = context.Worker(-6, 0, WorkTypeDefOf.Hauling);
        await ChargedUpstairs(context, mech, hauler, level);
    }

    // A mech already waiting in a zone on the ground, which the zone tweaks leave alone, still goes to a charger that's
    // free upstairs
    internal static async Task LevelsParkedMechToCharger(
        ScenarioContext context
    )
    {
        var cells = CellRect.CenteredOn(context.Cell(-6, -8), 1).Cells.ToList();
        var zone = ShutdownZone(context, cells);
        // Hauled into the zone by the zone tweak, as in play: left to itself it shuts down wherever its energy need
        // picks, which can be just outside
        var mech = await UnpoweredMech(context, 0, 0);
        var hauler = context.Worker(-6, 0, WorkTypeDefOf.Hauling);
        if (!await HauledToZone(context, mech, hauler, cells))
        {
            return;
        }

        using var level = new UpperLevel(context);
        await level.FreeCharger(context, mech);
        await ChargedUpstairs(context, mech, hauler, level);
    }

    // While CarriedTo watches a hauler: each job it ends, with how and at which toil, since a job that fails as it starts
    // never shows in the per-tick trace
    private static Pawn _tracedHauler;
    private static readonly List<string> TracedJobEnds = new();

    public static void RecordJobEnd(
        Verse.AI.Pawn_JobTracker __instance,
        Verse.AI.JobCondition condition
    )
    {
        if (__instance.curJob != null && AccessTools.Field(typeof(Verse.AI.Pawn_JobTracker), "pawn").GetValue(__instance) == _tracedHauler)
        {
            TracedJobEnds.Add($"{__instance.curJob.def.defName} {condition} at toil {__instance.curDriver?.CurToilIndex} on {_tracedHauler.MapHeld}");
        }
    }

    // MultiFloors' own work scan: a hauler with nothing to do on its level tries the work givers from a stair on each other
    // level, then takes the stairs to do the job it found. Here, a downed mech upstairs with a zone up there too
    private static async Task LevelsHaulerFetchesMech(
        ScenarioContext context
    )
    {
        var mech = DownedMech(context, 0, 0);
        var mechanitor = mech.GetOverseer();
        using var level = new UpperLevel(context);
        level.MoveHere(mechanitor, context.Cell(3, 3));
        level.MoveHere(mech, context.Cell(4, 11));
        var hauler = context.Worker(-6, 0, WorkTypeDefOf.Hauling);
        var cells = level.ZoneCells(context);
        ShutdownZone(context, cells, level.Map);
        await CarriedTo(context, mech, hauler, level.Map, "the zone upstairs", "HaulMechForRepair", crossLevel: false,
            () => mech.Spawned && mech.Map == level.Map && cells.Contains(mech.Position));
    }

    // Weapons that raise a work stat when equipped, and nothing else, are in the tools category, wherever they came from.
    // Vanilla and the other tested mods have no such weapon, so the check is only meaningful with a mod that adds tools:
    // requireTools makes an empty category fail.
    private static Task ToolsCategory(
        ScenarioContext context,
        bool requireTools
    )
    {
        var tools = DefDatabase<ThingCategoryDef>.GetNamedSilentFail("Ordo_Tools");
        context.Check("the tools category exists, under Weapons", tools?.parent == ThingCategoryDefOf.Weapons);
        if (tools == null)
        {
            return Task.CompletedTask;
        }

        bool IsTool(
            ThingDef def
        )
        {
            return def.IsWeapon && def.equippedStatOffsets?.Any(offset => offset.value > 0f && offset.stat.category == StatCategoryDefOf.PawnWork) == true;
        }

        var expected = DefDatabase<ThingDef>.AllDefsListForReading.Where(def => IsTool(def) && def.thingCategories != null).ToList();
        var listed = tools.childThingDefs;
        var otherOffsets = DefDatabase<ThingDef>.AllDefsListForReading.Count(def => def.IsWeapon && def.equippedStatOffsets?.Count > 0 && !IsTool(def));
        context.Check($"the category holds exactly the work tools: {listed.Count} listed, {expected.Count} expected ({otherOffsets} weapons with other offsets left out)", listed.Count == expected.Count && expected.All(listed.Contains));
        context.Check("each tool lists the category itself", expected.All(def => def.thingCategories.Contains(tools)));
        context.Check("the tree's caches include them, so stockpiles see them", expected.All(def => tools.DescendantThingDefs.Contains(def) && ThingCategoryDefOf.Weapons.DescendantThingDefs.Contains(def)));
        context.Check("the sorted list matches", tools.SortedChildThingDefs.Count == listed.Count);
        context.Check($"there are tools to check: {expected.Count}", !requireTools || expected.Count > 0);
        return Task.CompletedTask;
    }

    // BiotechPatch queues a hemogen extraction on a farmed colonist every 15000 ticks. The tweak stops at the pack cap (30 by
    // default). The game clock is moved to the colonist's next 15000-tick interval, then the comp ticks once.
    private static Task Hemogen(
        ScenarioContext context,
        int packs,
        bool limit,
        bool expectBill
    )
    {
        var settingsType = AccessTools.TypeByName("BiotechPatch.BiotechPatchSettings");
        var anyone = (MemberInfo)AccessTools.Field(settingsType, "HemogenFarmAnyone") ?? AccessTools.Property(settingsType, "HemogenFarmAnyone");
        if (anyone == null)
        {
            context.Fail("BiotechPatchSettings.HemogenFarmAnyone wasn't found");
            return Task.CompletedTask;
        }

        object GetAnyone()
        {
            return anyone is FieldInfo field ? field.GetValue(null) : ((PropertyInfo)anyone).GetValue(null);
        }

        void SetAnyone(
            object value
        )
        {
            if (anyone is FieldInfo field)
            {
                field.SetValue(null, value);
            }
            else
            {
                ((PropertyInfo)anyone).SetValue(null, value);
            }
        }

        var pawn = context.Colonist(0, 0);
        pawn.drafter.Drafted = false;
        var comp = pawn.AllComps.FirstOrDefault(candidate => candidate.GetType().Name == "Comp_HemogenFarm");
        if (comp == null)
        {
            context.Fail("the colonist has no Comp_HemogenFarm");
            return Task.CompletedTask;
        }

        AccessTools.Field(comp.GetType(), "hemogenFarmEnabled").SetValue(comp, true);
        var placed = 0;
        var packX = 3;
        while (placed < packs)
        {
            var stack = Math.Min(packs - placed, ThingDefOf.HemogenPack.stackLimit);
            context.Place(ThingDefOf.HemogenPack, packX++, 0, stackCount: stack);
            placed += stack;
        }

        var wasAnyone = GetAnyone();
        SetAnyone(true);
        return WithSetting("LimitHemogenFarming", limit ? "true" : "false", () =>
        {
            try
            {
                var ticks = Find.TickManager.TicksGame + 1;
                while ((ticks + pawn.HashOffset()) % 15000 != 0)
                {
                    ticks++;
                }

                Find.TickManager.ticksGameInt = ticks;
                comp.CompTick();
                var billed = pawn.BillStack.Bills.Any(bill => bill.recipe == RecipeDefOf.ExtractHemogenPack);
                var onMap = context.Map.listerThings.ThingsOfDef(ThingDefOf.HemogenPack).Sum(thing => thing.stackCount);
                context.Check($"with {onMap} packs on the map and the limit {(limit ? "on" : "off")}, an extraction was {(billed ? "" : "not ")}queued", billed == expectBill);
            }
            finally
            {
                SetAnyone(wasAnyone);
                pawn.BillStack.Clear();
            }

            return Task.CompletedTask;
        });
    }

    // TD Enhancement Pack's alert lists unforbidden things outside, below half their hit points. Two parkas lie in the open at 40%:
    // one tainted, and optionally one clean. A fresh alert's report is read directly, since alerts only update on their own cycle.
    private static Task DeteriorationAlert(
        ScenarioContext context,
        bool skip,
        bool withClean
    )
    {
        var alertType = AccessTools.TypeByName("TD_Enhancement_Pack.Alert_Deterioration");
        if (alertType == null)
        {
            context.Fail("TD_Enhancement_Pack.Alert_Deterioration wasn't found");
            return Task.CompletedTask;
        }

        Apparel Parka(
            int x,
            bool tainted
        )
        {
            var parka = (Apparel)context.Place(ThingDef.Named("Apparel_Parka"), x, 0, ThingDefOf.Cloth);
            parka.HitPoints = (int)(parka.MaxHitPoints * 0.4f);
            parka.WornByCorpse = tainted;
            return parka;
        }

        var taintedParka = Parka(3, tainted: true);
        var cleanParka = withClean ? Parka(5, tainted: false) : null;
        context.Check(
            $"the tainted parka deteriorates where it lies (rate {SteadyEnvironmentEffects.FinalDeteriorationRate(taintedParka):0.##})",
            SteadyEnvironmentEffects.FinalDeteriorationRate(taintedParka) > 0
        );

        // TD's own switch for the alert, on by default
        var tdSettings = AccessTools.Field(AccessTools.TypeByName("TD_Enhancement_Pack.Mod"), "settings")?.GetValue(null);
        var tdAlertOn = tdSettings == null ? null : AccessTools.Field(tdSettings.GetType(), "alertDeteriorating");
        if (tdAlertOn == null)
        {
            context.Fail("TD Enhancement Pack's alertDeteriorating setting wasn't found");
            return Task.CompletedTask;
        }

        var wasTdAlertOn = tdAlertOn.GetValue(tdSettings);
        tdAlertOn.SetValue(tdSettings, true);
        return WithSetting("DeteriorationAlertSkipTainted", skip ? "true" : "false", () =>
        {
            try
            {
                CheckDeteriorationReport(context, alertType, taintedParka, cleanParka, skip);
            }
            finally
            {
                tdAlertOn.SetValue(tdSettings, wasTdAlertOn);
            }

            return Task.CompletedTask;
        });
    }

    private static void CheckDeteriorationReport(
        ScenarioContext context,
        Type alertType,
        Apparel taintedParka,
        Apparel cleanParka,
        bool skip
    )
    {
        var report = ((Alert)Activator.CreateInstance(alertType)).GetReport();
        var culprits = report.culpritsThings ?? new List<Thing>();
        var listsTainted = culprits.Contains(taintedParka);
        context.Check($"with the setting {(skip ? "on" : "off")}, the alert {(listsTainted ? "lists" : "leaves out")} the tainted parka", listsTainted == !skip);
        if (cleanParka != null)
        {
            context.Check("the alert lists the clean parka", report.active && culprits.Contains(cleanParka));
        }
        else
        {
            // The blank test map has nothing else deteriorating, so with only the tainted parka the alert goes quiet
            context.Check($"with only tainted apparel the alert is inactive (culprits: {string.Join(", ", culprits.Select(thing => thing.LabelCap))})", !report.active);
        }
    }

    // A colonist wears a parka at 40% (ratty), a tuque at 10% (tattered) and a shirt at 90%. A fresh alert's explanation lists
    // the parka, the tuque in red and not the shirt; with the setting off, it's vanilla's list of names.
    private static Task TatteredApparelAlert(
        ScenarioContext context,
        bool on
    )
    {
        var pawn = context.Colonist(0, 0);
        pawn.drafter.Drafted = false;

        Apparel Wear(
            string defName,
            float fraction
        )
        {
            var apparel = (Apparel)ThingMaker.MakeThing(ThingDef.Named(defName), ThingDefOf.Cloth);
            apparel.HitPoints = Math.Max(1, (int)(apparel.MaxHitPoints * fraction));
            pawn.apparel.Wear(apparel, false);
            return apparel;
        }

        var parka = Wear("Apparel_Parka", 0.4f);
        var tuque = Wear("Apparel_Tuque", 0.1f);
        var shirt = Wear("Apparel_BasicShirt", 0.9f);
        pawn.needs.mood.thoughts.situational.Notify_SituationalThoughtsDirty();

        return WithSetting("TatteredApparelAlertItems", on ? "true" : "false", () =>
        {
            var alert = new Alert_TatteredApparel();
            var culprits = alert.GetReport().culpritsPawns ?? new List<Pawn>();
            context.Check("the colonist is a culprit of the tattered apparel alert", culprits.Contains(pawn));
            if (!culprits.Contains(pawn))
                return Task.CompletedTask;

            var text = alert.GetExplanation().RawText;
            string Label(Apparel apparel) => apparel.LabelNoCount.CapitalizeFirst();
            context.Check($"the explanation names the colonist:\n{text}", text.Contains(pawn.NameShortColored.Resolve()));
            if (on)
            {
                context.Check($"the ratty parka is listed, not in red:\n{text}", text.Contains("      " + Label(parka) + "\n") || text.Contains("      " + Label(parka) + "\r\n"));
                context.Check($"the tattered tuque is listed in red:\n{text}", text.Contains(Label(tuque).Colorize(ColorLibrary.RedReadable)));
                context.Check($"the shirt at 90% isn't listed:\n{text}", !text.Contains(Label(shirt)));
            }
            else
            {
                context.Check($"with the setting off, no items are listed:\n{text}", !text.Contains(Label(parka)) && !text.Contains(Label(tuque)));
            }

            return Task.CompletedTask;
        });
    }
}
