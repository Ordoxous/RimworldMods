using System;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Ordo.Tweaks;

/// <summary>
/// Selecting a pawn on another map keeps the inspect tab (Gear, Needs, Bio...) that was open, as selecting one on the same map
/// does. Vanilla's <see cref="MapInterface.Notify_SwitchedMap"/> has every main button drop its window, and the inspect pane
/// that replaces it starts with no tab open.
/// </summary>
[StaticConstructorOnStartup]
public static class KeepInspectTabAcrossMaps
{
    static KeepInspectTabAcrossMaps()
    {
        var harmony = new Harmony(typeof(KeepInspectTabAcrossMaps).Namespace);

        harmony.TryPatch(
            AccessTools.Method(typeof(MapInterface), nameof(MapInterface.Notify_SwitchedMap)),
            "MapInterface.Notify_SwitchedMap",
            "selecting a pawn on another map closes the open inspect tab",
            prefix: new HarmonyMethod(Prefix_Notify_SwitchedMap),
            postfix: new HarmonyMethod(Postfix_Notify_SwitchedMap)
        );
    }

    public static void Prefix_Notify_SwitchedMap(
        out Type __state
    )
    {
        __state = null;
        if (!TweaksSettings.KeepInspectTabAcrossMaps || Find.MainTabsRoot.OpenTab != MainButtonDefOf.Inspect)
        {
            return;
        }

        __state = (MainButtonDefOf.Inspect.TabWindow as MainTabWindow_Inspect)?.OpenTabType;
    }

    // The new pane opens once the pawn is selected. Each frame it's open, it closes its tab if the selection has no such tab,
    // as when switching between a colonist and an animal on one map.
    public static void Postfix_Notify_SwitchedMap(
        Type __state
    )
    {
        if (__state is not null && MainButtonDefOf.Inspect.TabWindow is MainTabWindow_Inspect pane)
        {
            pane.OpenTabType = __state;
        }
    }
}
