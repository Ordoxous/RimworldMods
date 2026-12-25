using System.Runtime.CompilerServices;
using FactionTerritories.Invasions;
using HarmonyLib;
using UnityEngine;
using Verse;

namespace Ordo.Tweaks;

/// <summary>
/// Faction Territories draws on the world map from postfixes on Map Mode Framework's <c>WorldLayer_MapMode.OnGUI</c>,
/// which runs on every GUI event (layout and input as well as repaint, at least twice a frame) while the world is shown.
/// - Its invasion icons (<c>Patches_WorldLayer_MapMode_OnGUI_Invasions.Postfix</c>) look up, for each settlement and
///   vassal outpost, an invasion by scanning every world object: in the player's colony about 400 settlements against 490
///   world objects, per event, and the postfix is applied twice (under two Harmony IDs). The world map's GUI took 3.1 ms an
///   event. A prefix runs it only on repaint, once a frame, and only while some invasion is live and unresolved, which is
///   when it draws anything.
/// - Its territory labels (<c>WorldLayer_MapMode_OnGUI_FactionTerritoriesLabels.Postfix</c>) draw each label nine times
///   (an outline, then the label). A prefix runs them only on repaint, which draws the same. (In the player's game another
///   mod had taken that postfix off.)
/// </summary>
[StaticConstructorOnStartup]
public static class FactionTerritoriesLabelsOnRepaint
{
    private const string LabelsName = "FactionTerritories.WorldLayer_MapMode_OnGUI_FactionTerritoriesLabels:Postfix";
    private const string InvasionsName = "FactionTerritories.Invasions.Patches_WorldLayer_MapMode_OnGUI_Invasions:Postfix";

    // The frame the invasion icons last ran in, so the second copy of the postfix doesn't draw them again
    private static int invasionsFrame = -1;

    static FactionTerritoriesLabelsOnRepaint()
    {
        if (ModsConfig.IsActive("jaeger972.factionterritories"))
        {
            Patch();
        }
    }

    // Kept out of the static constructor so Faction Territories' types are only resolved when the mod is active
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Patch()
    {
        var harmony = new Harmony(typeof(FactionTerritoriesLabelsOnRepaint).Namespace);
        harmony.TryPatch(AccessTools.Method(LabelsName), LabelsName, "Faction Territories draws its world map labels on every GUI event",
            prefix: new HarmonyMethod(typeof(FactionTerritoriesLabelsOnRepaint), nameof(Prefix_Labels)));
        harmony.TryPatch(AccessTools.Method(InvasionsName), InvasionsName, "Faction Territories looks for invasions to draw on every GUI event",
            prefix: new HarmonyMethod(typeof(FactionTerritoriesLabelsOnRepaint), nameof(Prefix_Invasions)));
    }

    public static bool Prefix_Labels() => Event.current == null || Event.current.type == EventType.Repaint;

    public static bool Prefix_Invasions()
    {
        if (Event.current != null && Event.current.type != EventType.Repaint)
        {
            return false;
        }

        var frame = Time.frameCount;
        if (frame == invasionsFrame)
        {
            return false;
        }

        invasionsFrame = frame;
        return AnyLiveInvasion();
    }

    // Whether the postfix has anything to draw: it draws an icon only for an invasion that isn't destroyed or resolved
    private static bool AnyLiveInvasion()
    {
        var objects = Find.WorldObjects?.AllWorldObjects;
        if (objects == null)
        {
            return false;
        }

        foreach (var worldObject in objects)
        {
            if (worldObject is Invasion { Destroyed: false, resolved: false })
            {
                return true;
            }
        }

        return false;
    }
}
