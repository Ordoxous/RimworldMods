using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using Verse;

namespace Ordo.AllowedThings;

[StaticConstructorOnStartup]
public static class Patches
{
    // Screens whose panel threw: they use the original for the rest of the session
    public static readonly HashSet<string> Failed = new();

    static Patches()
    {
        var harmony = new Harmony(Ordo.ColonyRules.ColonyRulesMod.HarmonyId);
        // Also with the part off, or storages would forget their presets at the next save
        Following.Patch(harmony);
        if (!Ordo.ColonyRules.Parts.Filters)
            return;
        harmony.TryPatch(
            AccessTools.Method(typeof(ThingFilterUI), nameof(ThingFilterUI.DoThingFilterConfigWindow)),
            "ThingFilterUI.DoThingFilterConfigWindow",
            "the original filter panel is used everywhere",
            prefix: new HarmonyMethod(typeof(Patches), nameof(Prefix_DrawPanel))
        );
        TabResizer.Patch(harmony);
    }

    public static bool UsesOriginal(
        string screen
    ) => Failed.Contains(screen) || AllowedThingsMod.Settings.classicScreens.Contains(screen);

    public static bool Prefix_DrawPanel(
        Rect rect,
        ThingFilterUI.UIState state,
        ThingFilter filter,
        ThingFilter parentFilter,
        int openMask,
        IEnumerable<ThingDef> forceHiddenDefs,
        IEnumerable<SpecialThingFilterDef> forceHiddenFilters,
        bool forceHideHitPointsConfig,
        bool forceHideQualityConfig,
        bool showMentalBreakChanceRange,
        List<ThingDef> suppressSmallVolumeTags,
        Map map
    )
    {
        // A filter of toggles only (the effects of a reading policy) has no items to browse
        if (state == null || filter == null || filter.OnlySpecialFilters)
            return true;

        var screen = FilterContext.CurrentScreen();
        if (UsesOriginal(screen))
            return true;

        try
        {
            FilterPanel.For(state).Draw(rect, new FilterContext
            {
                Screen = screen,
                State = state,
                Filter = filter,
                Parent = parentFilter,
                OpenMask = openMask,
                HiddenDefs = forceHiddenDefs,
                HiddenFilters = forceHiddenFilters,
                HitPoints = !forceHideHitPointsConfig && (parentFilter == null || parentFilter.allowedHitPointsConfigurable),
                Quality = !forceHideQualityConfig && (parentFilter == null || parentFilter.allowedQualitiesConfigurable),
                MentalBreak = showMentalBreakChanceRange && ModsConfig.AnomalyActive,
                SmallVolumeHidden = suppressSmallVolumeTags,
                Map = map,
                Beside = Compat.AutoArm.CategoriesBeside((parentFilter?.DisplayRootCategory ?? filter.RootNode)?.catDef)
            });
            return false;
        }
        catch (Exception e)
        {
            Failed.Add(screen);
            Log.Error($"[ColonyRules] The panel failed on {screen}, which uses the original one until the game restarts: {e}");
            return true;
        }
    }
}
