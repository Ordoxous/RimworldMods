using System;
using System.Collections;
using System.Reflection;
using HarmonyLib;
using Verse;

namespace Ordo.AllowedThings.Compat;

/// <summary>
/// Perishable Spoil Time Filter draws its slider from a postfix on vanilla's hit points slider, so it needs nothing to show.
/// This tells whether it's limiting the filter, so the slider also shows while only the active conditions do.
/// </summary>
public static class SpoilTime
{
    private static readonly Type ComponentType = ModsConfig.IsActive("SimplePhysics.PerishableSpoilTimeFilter")
        ? AccessTools.TypeByName("PerishableSpoilTimeFilter.MyWorldComponent")
        : null;

    private static readonly MethodInfo GetSpoilTime =
        ComponentType == null ? null : AccessTools.Method(ComponentType, "getSpoilTime", new[] { typeof(ThingFilter) });

    private static readonly FieldInfo Ranges = ComponentType == null ? null : AccessTools.Field(ComponentType, "filterSpoilTimes");

    private static readonly IntRange Full = new(0, 30);

    // Its postfix on the hit points slider throws with no world, such as in Defaults' windows at the main menu
    public static bool SliderThrows => ComponentType != null && Find.World?.GetComponent(ComponentType) == null;

    public static bool IsLimited(
        ThingFilter filter
    )
    {
        return Get(filter) is { } range && range != Full;
    }

    // Null without the mod, or with no game loaded
    public static IntRange? Get(
        ThingFilter filter
    )
    {
        if (GetSpoilTime == null || Current.Game == null || Find.World?.GetComponent(ComponentType) is not { } component)
            return null;
        // Returns a ref, which Invoke reads. It also makes the filter's entry when there is none.
        return GetSpoilTime.Invoke(component, new object[] { filter }) as IntRange?;
    }

    public static void Set(
        ThingFilter filter,
        IntRange range
    )
    {
        if (Get(filter) == null || Ranges?.GetValue(Find.World.GetComponent(ComponentType)) is not IDictionary ranges || ranges[filter] is not { } entry)
            return;
        AccessTools.Field(entry.GetType(), "value")?.SetValue(entry, range);
    }
}
