using System.Linq;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace Ordo.AnimalGrazing;

[StaticConstructorOnStartup]
public static class Patches
{
    static Patches()
    {
        var harmony = new Harmony(typeof(Patches).Namespace);

        // The game registers an animal with a hitching spot only for the caravan hitching spot's def
        harmony.TryPatch(
            AccessTools.Method(typeof(Pawn_RopeTracker), nameof(Pawn_RopeTracker.RopeToSpot)),
            "Pawn_RopeTracker.RopeToSpot",
            "animals tied to a grazing post aren't counted by it and are led straight back to their pen",
            postfix: new HarmonyMethod(RopeToSpot_Postfix)
        );

        // Every pen roping goes through here: the work givers, rebalancing and pen ropers picking up extra animals
        harmony.TryPatch(
            AccessTools.Method(typeof(AnimalPenUtility), nameof(AnimalPenUtility.GetPenAnimalShouldBeTakenTo)),
            "AnimalPenUtility.GetPenAnimalShouldBeTakenTo",
            "handlers lead grazing animals back to their pen at once",
            prefix: new HarmonyMethod(GetPenAnimalShouldBeTakenTo_Prefix)
        );

        RopeReach.Apply(harmony);

        // Opening the launch ritual's dialog is the earliest sign of a launch; the confirmation listing animals left behind
        // only comes once the ritual is over, too late to walk them back
        harmony.TryPatch(
            AccessTools.Method(typeof(Precept_GravshipLaunch), nameof(Precept_GravshipLaunch.GetRitualBeginWindow)),
            "Precept_GravshipLaunch.GetRitualBeginWindow",
            "grazing animals aren't recalled when a gravship launch is started",
            postfix: new HarmonyMethod(GetRitualBeginWindow_Postfix)
        );

        // The launch dialog lists ritual notes through DrawExtraInfo every frame, so a line added there stays up to date as
        // handlers bring animals aboard
        harmony.TryPatch(
            AccessTools.Method(typeof(Dialog_BeginRitual), nameof(Dialog_BeginRitual.DrawExtraInfo)),
            "Dialog_BeginRitual.DrawExtraInfo",
            "the gravship launch dialog doesn't list grazing animals not yet aboard",
            postfix: new HarmonyMethod(DrawExtraInfo_Postfix)
        );
    }

    private static void DrawExtraInfo_Postfix(
        Dialog_BeginRitual __instance,
        Rect viewRect,
        ref float curY,
        ref float totalInfoHeight
    )
    {
        if (__instance is not Dialog_BeginGravshipLaunch || __instance.map is not { } map)
            return;
        var text = LaunchLine(map);
        if (text == null)
            return;
        var height = Mathf.Max(Text.CalcHeight(text, viewRect.width) + 3f, 28f);
        Widgets.Label(new Rect(viewRect.x, curY + 4f, viewRect.width, height), text);
        curY += height;
        totalInfoHeight += height;
    }

    /// <summary>The launch dialog's line about grazing animals, or null on a map without grazing posts.</summary>
    public static string LaunchLine(Map map)
    {
        if (map.listerBuildings.AllBuildingsColonistOfDef(GrazingDefOf.Ordo_GrazingPost).Count == 0)
            return null;
        var animals = GrazingUtility.AnimalsNotAboard(map);
        if (animals.Count == 0)
            return "Ordo_AnimalGrazing_LaunchAllAboard".Translate().Colorize(ColorLibrary.Green);
        var names = string.Join(", ", animals.Select(animal => animal.LabelShort));
        return "Ordo_AnimalGrazing_LaunchNotAboard".Translate(animals.Count, names).Colorize(ColorLibrary.RedReadable);
    }

    private static void GetRitualBeginWindow_Postfix(TargetInfo targetInfo)
    {
        if (!ModsConfig.OdysseyActive || !AnimalGrazingMod.Settings.recallBeforeLaunch || targetInfo.Map is not { } map)
            return;
        var recalled = GrazingUtility.RecallForLaunch(map);
        if (recalled > 0)
            Messages.Message("Ordo_AnimalGrazing_RecalledForLaunch".Translate(recalled), MessageTypeDefOf.CautionInput, historical: false);
    }

    private static void RopeToSpot_Postfix(
        Pawn_RopeTracker __instance,
        IntVec3 spot
    )
    {
        if (__instance.hitchingSpotInt != null)
            return;
        var pawn = __instance.pawn;
        if (pawn?.Map == null)
            return;
        var edifice = spot.GetEdifice(pawn.Map);
        var post = edifice?.GetComp<CompGrazingPost>();
        if (post == null)
            return;
        __instance.hitchingSpotInt = edifice;
        post.AddPawn(pawn);
    }

    private static bool GetPenAnimalShouldBeTakenTo_Prefix(
        Pawn animal,
        ref string jobFailReason,
        ref CompAnimalPenMarker __result
    )
    {
        if (animal == null || !GrazingUtility.IsGrazing(animal))
            return true;
        jobFailReason = null;
        __result = null;
        return false;
    }
}
