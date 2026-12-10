using HarmonyLib;
using RimWorld;
using Unity.Collections;
using Verse;

namespace Ordo.DisallowedZone;

[StaticConstructorOnStartup]
public static class Patches
{
    static Patches()
    {
        var harmony = new Harmony("Ordo.DisallowedZone");

        // The path finder must know the effective area before any pawn is given one, so the restriction waits on it
        if (harmony.TryPatch(
                AccessTools.Method(typeof(AreaSource), nameof(AreaSource.DataForArea)),
                "AreaSource.DataForArea",
                "the zone does nothing",
                prefix: new HarmonyMethod(DataForArea_Prefix)
            ))
        {
            harmony.TryPatch(
                AccessTools.PropertyGetter(typeof(Pawn_PlayerSettings), nameof(Pawn_PlayerSettings.EffectiveAreaRestrictionInPawnCurrentMap)),
                "Pawn_PlayerSettings.EffectiveAreaRestrictionInPawnCurrentMap",
                "the zone does nothing",
                postfix: new HarmonyMethod(EffectiveAreaRestriction_Postfix)
            );
        }

        harmony.TryPatch(
            AccessTools.Method(typeof(Area), nameof(Area.MarkDirty)),
            "Area.MarkDirty",
            "the zone doesn't update when cells are added to or removed from an allowed area",
            postfix: new HarmonyMethod(AreaMarkDirty_Postfix)
        );
        harmony.TryPatch(
            AccessTools.Method(typeof(Area), nameof(Area.Invert)),
            "Area.Invert",
            "the zone doesn't update when an allowed area is inverted",
            postfix: new HarmonyMethod(AreaChanged_Postfix)
        );
        harmony.TryPatch(
            AccessTools.Method(typeof(Area), nameof(Area.Clear)),
            "Area.Clear",
            "the zone doesn't update when an allowed area is cleared",
            postfix: new HarmonyMethod(AreaChanged_Postfix)
        );
        harmony.TryPatch(
            AccessTools.Method(typeof(AreaManager), nameof(AreaManager.Remove)),
            "AreaManager.Remove",
            "the zone doesn't notice when an allowed area is deleted",
            postfix: new HarmonyMethod(AreaRemoved_Postfix)
        );
        harmony.TryPatch(
            AccessTools.Method(typeof(PlaySettings), nameof(PlaySettings.DoPlaySettingsGlobalControls)),
            "PlaySettings.DoPlaySettingsGlobalControls",
            "there's no button to show or hide the zone",
            postfix: new HarmonyMethod(PlaySettings_Postfix)
        );
    }

    /// <summary>
    /// While a zone is on, a pawn that respects allowed areas gets its area minus the zone. Every
    /// vanilla allowed-area check reads this property, so they all see the zone.
    /// </summary>
    private static void EffectiveAreaRestriction_Postfix(
        Pawn_PlayerSettings __instance,
        ref Area __result
    )
    {
        if (DisallowedZone.ActiveZones.Count == 0)
            return;
        var map = __instance.pawn.MapHeld;
        if (map == null)
            return;
        var zone = DisallowedZone.ActiveOn(map);
        if (zone == null)
            return;
        // A null result is either an unrestricted pawn or one that ignores allowed areas.
        if (__result == null && !__instance.RespectsAllowedArea)
            return;
        var effective = zone.EffectiveAreaFor(__result);
        // Vanilla takes an area with no cells for no restriction at all. A pawn whose area is empty, or lies wholly in the
        // zone, would then be free to go anywhere, the zone included, so it gets everywhere but the zone instead.
        if (effective.TrueCount == 0 && __result != null)
            effective = zone.EffectiveAreaFor(null);
        __result = effective;
    }

    /// <summary>The path finder's bit grids cover only the area manager's areas.</summary>
    private static bool DataForArea_Prefix(
        Area area,
        ref NativeBitArray __result
    )
    {
        if (area is not EffectiveArea effective)
            return true;
        __result = effective.Bits;
        return false;
    }

    private static void AreaMarkDirty_Postfix(
        Area __instance,
        IntVec3 c
    )
    {
        if (__instance is not EffectiveArea)
            DisallowedZone.For(__instance.Map)?.Notify_BaseAreaCellChanged(__instance, c);
    }

    private static void AreaChanged_Postfix(Area __instance)
    {
        if (__instance is not EffectiveArea)
            DisallowedZone.For(__instance.Map)?.Notify_BaseAreaChanged(__instance);
    }

    private static void AreaRemoved_Postfix(
        AreaManager __instance,
        Area area
    )
    {
        DisallowedZone.For(__instance.map)?.Notify_BaseAreaRemoved(area);
    }

    /// <summary>A show/hide icon for the zone's overlay among the bottom-right toggles, while the zone is on.</summary>
    private static void PlaySettings_Postfix(
        WidgetRow row,
        bool worldView
    )
    {
        if (worldView || Find.CurrentMap == null)
            return;
        var zone = DisallowedZone.For(Find.CurrentMap);
        // Only while it's on: a ticked icon beside a zone that's off read as "on"
        if (!ShowsVisibilityIcon(zone))
            return;
        var value = zone.Visible;
        row.ToggleableIcon(ref value, Textures.Visibility, VisibilityTip(zone), SoundDefOf.Mouseover_ButtonToggle);
        zone.Visible = value;
    }

    /// <summary>Whether the play-settings icon is shown for the zone: only while it's on.</summary>
    public static bool ShowsVisibilityIcon(DisallowedZone zone) => zone is { Active: true };

    /// <summary>The play-settings icon's tooltip, naming the zone's state and what the icon does.</summary>
    public static string VisibilityTip(DisallowedZone zone) =>
        "Ordo_DisallowedZone_VisibilityTip".Translate((zone.Visible ? "Ordo_DisallowedZone_Shown" : "Ordo_DisallowedZone_Hidden").Translate());
}
