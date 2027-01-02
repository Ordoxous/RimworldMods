using System.Globalization;
using UnityEngine;
using Verse;
using XmlExtensions;

namespace Ordo.Tweaks;

/// <summary>Reads the settings declared in Defs/TweaksSettings.xml, for features implemented in C#.</summary>
internal static class TweaksSettings
{
    private const string ModId = "Ordo.Tweaks";

    public static bool ArmorIndicators => GetBool("ArmorIndicators", true);
    public static bool DeteriorationAlertSkipTainted => GetBool("DeteriorationAlertSkipTainted", true);
    public static bool TatteredApparelAlertItems => GetBool("TatteredApparelAlertItems", true);
    public static bool KeepInspectTabAcrossMaps => GetBool("KeepInspectTabAcrossMaps", true);
    public static bool WorkstationsBeforeWallMounted => GetBool("WorkstationsBeforeWallMounted", true);
    public static bool XenogermSelectionGrouped => GetBool("XenogermSelectionGrouped", true);
    public static bool SharedInteractionSpots => GetBool("SharedInteractionSpots", true);
    public static bool UnskilledWorkBoxes => GetBool("UnskilledWorkBoxes", true);
    public static bool LinkedWorkTypes => GetBool("LinkedWorkTypes", true);
    public static bool HaulDownedMechs => GetBool("HaulDownedMechs", true);
    public static bool HaulUnpoweredMechs => GetBool("HaulUnpoweredMechs", true);
    public static bool MechsKeepWorkPriorities => GetBool("MechsKeepWorkPriorities", true);
    public static bool LimitHemogenFarming => GetBool("LimitHemogenFarming", true);
    public static int HemogenPackCap => Mathf.RoundToInt(GetFloat("HemogenPackCap", 30f));
    public static bool ToolsCategory => GetBool("ToolsCategory", true);
    public static bool CacheBillCounts => GetBool("CacheBillCounts", true);
    public static bool CacheUnspawnedPawns => GetBool("CacheUnspawnedPawns", true);
    public static bool ReplaceSubstructure => GetBool("ReplaceSubstructure", true);
    public static bool SubstructureUnderLowWalls => GetBool("SubstructureUnderLowWalls", true);
    public static bool AttachmentBlueprintsGravship => GetBool("AttachmentBlueprintsGravship", true);
    public static bool GravshipKeepsAssignments => GetBool("GravshipKeepsAssignments", true);
    public static bool UnreachableConstructionAlert => GetBool("UnreachableConstructionAlert", true);
    public static bool NoStorageAlert => GetBool("NoStorageAlert", true);
    public static bool ClaimedStorageEmpty => GetBool("ClaimedStorageEmpty", true);
    public static bool SkipFoggedIngredients => GetBool("SkipFoggedIngredients", true);
    public static bool MergeReachableTargets => GetBool("MergeReachableTargets", true);
    public static bool GroupStorage => GetBool("GroupStorage", true);
    public static bool GroupGear => GetBool("GroupGear", true);
    public static bool BiosculpterStripApparel => GetBool("BiosculpterStripApparel", true);
    public static bool SplitSurgeryWork => GetBool("SplitSurgeryWork", true);
    public static bool GearForPsycastersAndMechanitors => GetBool("GearForPsycastersAndMechanitors", true);
    public static bool SplitWeaponPolicies => GetBool("SplitWeaponPolicies", true);
    public static bool TradeDragAcrossRows => GetBool("TradeDragAcrossRows", true);
    public static bool TradeListFilters => GetBool("TradeListFilters", true);
    public static bool TradeHighlightChanges => GetBool("TradeHighlightChanges", true);
    public static bool TradeTotals => GetBool("TradeTotals", true);
    public static bool TradeRememberSort => GetBool("TradeRememberSort", true);
    public static bool TradeFromTransporters => GetBool("TradeFromTransporters", true);
    // The "Mod compatibility" category toggle; each compatibility setting is on only with it on too
    public static bool ModCompatibility => GetBool("ModCompatibility", true);
    public static bool AutoSurgeryImmuneHediffs =>
        AutoSurgeryImmunity.Active && ModCompatibility && GetBool("AutoSurgeryImmuneHediffs", true);
    public static bool AutoSurgeryPainRange =>
        AutoSurgeryImmunity.Active && ModCompatibility && GetBool("AutoSurgeryPainRange", true);
    public static bool AutoSurgeryKeepLastXenogerm =>
        AutoSurgeryXenogerms.Active && ModCompatibility && GetBool("AutoSurgeryKeepLastXenogerm", true);
    public static bool XenogermDuplicatorOrders =>
        XenogermDuplicators.Active && ModCompatibility && GetBool("XenogermDuplicatorOrders", true);
    public static bool GiddyUpRidersFetchMounts =>
        GiddyUpMounts.Active && ModCompatibility && GetBool("GiddyUpRidersFetchMounts", true);
    public static bool EsmolasTickingContainers =>
        Tweaks.EsmolasTickingContainers.Active && ModCompatibility && GetBool("EsmolasTickingContainers", true);
    public static bool MechsRegainWeapons =>
        MechMissingWeapon.Active && ModCompatibility && GetBool("MechsRegainWeapons", true);
    public static bool MechsKeepWeaponWithoutManipulation =>
        MechKeepWeapon.Active && ModCompatibility && GetBool("MechsKeepWeaponWithoutManipulation", true);
    public static bool MechsUnloadLeftovers =>
        MechLeftovers.Active && ModCompatibility && GetBool("MechsUnloadLeftovers", true);
    public static bool CombatOnlyAutocast =>
        Tweaks.CombatOnlyAutocast.Active && ModCompatibility && GetBool("CombatOnlyAutocast", true);
    public static bool AutocastInTransporters =>
        Tweaks.AutocastInTransporters.Active && ModCompatibility && GetBool("AutocastInTransporters", true);
    public static bool ImmersiveFilterGravship =>
        Tweaks.ImmersiveFilterGravship.Active && ModCompatibility && GetBool("ImmersiveFilterGravship", true);
    public static bool KeepConvertingAway =>
        Tweaks.KeepConvertingAway.Active && ModCompatibility && GetBool("KeepConvertingAway", true);
    public static bool DiagonalLampsGravship =>
        Tweaks.DiagonalLampsGravship.Active && ModCompatibility && GetBool("DiagonalLampsGravship", true);
    public static bool VacBarrierRoofs =>
        Tweaks.VacBarrierRoofs.Active && ModCompatibility && GetBool("VacBarrierRoofs", true);
    public static bool BandNodeWallMount =>
        Tweaks.BandNodeWallMount.Active && ModCompatibility && GetBool("BandNodeWallMount", true);
    public static bool WorldMapInMotionGravship =>
        Tweaks.WorldMapInMotionGravship.Active && ModCompatibility && GetBool("WorldMapInMotionGravship", true);
    public static bool PrepareLandingKeepHighlights =>
        PrepareLandingHighlights.Active && ModCompatibility && GetBool("PrepareLandingKeepHighlights", true);
    public static bool SpeakUpOffMap =>
        Tweaks.SpeakUpOffMap.Active && ModCompatibility && GetBool("SpeakUpOffMap", true);
    public static bool ThreatLetters =>
        Tweaks.ThreatLetters.Active && ModCompatibility && GetBool("ThreatLetters", true);
    public static bool NumbersInjuriesColumn =>
        Tweaks.NumbersInjuriesColumn.Active && ModCompatibility && GetBool("NumbersInjuriesColumn", true);
    public static bool SpoilTimeFilterReload =>
        Tweaks.SpoilTimeFilterReload.Active && ModCompatibility && GetBool("SpoilTimeFilterReload", true);
    public static bool BwmCountUniqueAndUnfinished =>
        Tweaks.BwmCountUniqueAndUnfinished.Active && ModCompatibility && GetBool("BwmCountUniqueAndUnfinished", true);
    public static bool SetDefaults =>
        ModDefaults.Active && ModCompatibility && GetBool("SetDefaults", true);
    public static bool NoStorageAlertLevels =>
        Tweaks.NoStorageAlertLevels.Active && ModCompatibility && GetBool("NoStorageAlertLevels", true);

    // Off without Simple Sidearms, which carries the tools, so nothing reaches its types
    public static bool ToolsSwitchForWork => ToolsForWork.SimpleSidearmsActive && GetBool("ToolsSwitchForWork", true);
    // Also off with Simple Sidearms' own tool autoswitch off: fetched tools would never come out
    public static bool ToolsFetch => ToolsForWork.SimpleSidearmsActive && GetBool("ToolsFetch", true) && ToolsForWork.SidearmsToolAutoSwitch();
    public static bool ToolsSeparateLimits => ToolsForWork.SimpleSidearmsActive && GetBool("ToolsSeparateLimits", true);
    public static int ToolsCarried => Mathf.Clamp(Mathf.RoundToInt(GetFloat("ToolsCarried", 3f)), 1, 8);
    public static float ToolsMaxMass => Mathf.Clamp(GetFloat("ToolsMaxMass", 7f), 1f, 15f);
    public static int ToolsPerPawn => Mathf.Clamp(Mathf.RoundToInt(GetFloat("ToolsPerPawn", 2f)), 1, 4);
    public static int ToolsMainWorkPriority => Mathf.Clamp(Mathf.RoundToInt(GetFloat("ToolsMainWorkPriority", 2f)), 1, 9);

    private static bool GetBool(string key, bool defaultValue) =>
        SettingsManager.TryGetSetting(ModId, key, out var value) && bool.TryParse(value, out var parsed)
            ? parsed
            : defaultValue;

    private static float GetFloat(string key, float defaultValue) =>
        SettingsManager.TryGetSetting(ModId, key, out var value) && TryParseFloat(value, out var parsed)
            ? parsed
            : defaultValue;

    // XmlExtensions may have saved the value in the player's locale ("30,5"), so fall back to it
    private static bool TryParseFloat(string value, out float parsed) =>
        float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out parsed)
        || float.TryParse(value, NumberStyles.Float, CultureInfo.CurrentCulture, out parsed);
}
