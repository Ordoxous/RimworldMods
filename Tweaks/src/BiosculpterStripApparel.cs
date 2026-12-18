using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Ordo.Tweaks;

/// <summary>
/// A pawn taking off their apparel before going into a biosculpter pod, for every cycle and however they get in (ordered,
/// auto age reversal, or carried). Vanilla's <see cref="CompBiosculpterPod.TryAcceptPawn(Pawn, CompBiosculpterPod_Cycle)"/>
/// moves the whole pawn into the pod, clothes and all. Locked apparel stays on. The rest is dropped unforbidden where the
/// pawn is (the pod's interaction cell, or next to whoever carried them in), so their outfit policy picks it back up
/// once the cycle ends.
/// </summary>
[StaticConstructorOnStartup]
public static class BiosculpterStripApparel
{
    static BiosculpterStripApparel()
    {
        if (!ModsConfig.IdeologyActive)
            return;

        new Harmony(typeof(BiosculpterStripApparel).Namespace).TryPatch(
            AccessTools.Method(
                typeof(CompBiosculpterPod),
                nameof(CompBiosculpterPod.TryAcceptPawn),
                [typeof(Pawn), typeof(CompBiosculpterPod_Cycle)]
            ),
            "CompBiosculpterPod.TryAcceptPawn",
            "pawns go into biosculpter pods with their apparel on",
            prefix: new HarmonyMethod(Prefix_TryAcceptPawn)
        );

        if (ModsConfig.IsActive(NudityMattersMoreId))
            PatchNudityMattersMore();
    }

    // Nudity Matters More's "bioNudity" option refuses the enter job outright (a prefix on its TryMakePreToilReservations)
    // when the pawn wears anything, locked apparel included, so they'd never reach the pod to undress. Its flag is turned
    // off for just that call. Its prefix is small enough to be inlined, so it isn't patched itself.
    private const string NudityMattersMoreId = "dord.nuditymattersmore";

    private static AccessTools.FieldRef<object, bool> _bioNudity;
    private static System.Func<object> _nmmSettings;

    private static void PatchNudityMattersMore()
    {
        var settingsField = AccessTools.Field(AccessTools.TypeByName("NudityMattersMore.NudityMattersMore"), "settings");
        var flagField = AccessTools.Field(AccessTools.TypeByName("NudityMattersMore.NMMSettings"), "bioNudity");
        if (settingsField == null || flagField == null)
        {
            Log.Warning($"[Tweaks] Nudity Matters More's settings ({settingsField != null}) or bioNudity ({flagField != null}) is missing: its biosculpter pod nudity check still refuses dressed pawns");
            return;
        }

        _nmmSettings = () => settingsField.GetValue(null);
        _bioNudity = AccessTools.FieldRefAccess<object, bool>(flagField);

        new Harmony(typeof(BiosculpterStripApparel).Namespace).TryPatch(
            AccessTools.Method(typeof(JobDriver_EnterBiosculpterPod), nameof(Verse.AI.JobDriver.TryMakePreToilReservations)),
            "JobDriver_EnterBiosculpterPod.TryMakePreToilReservations",
            "Nudity Matters More still refuses dressed pawns at the biosculpter pod",
            prefix: new HarmonyMethod(Prefix_TryMakePreToilReservations) { priority = Priority.First },
            finalizer: new HarmonyMethod(Finalizer_TryMakePreToilReservations)
        );
    }

    // __state is the settings object whose flag was turned off, to turn back on
    public static void Prefix_TryMakePreToilReservations(out object __state)
    {
        __state = null;
        if (!TweaksSettings.BiosculpterStripApparel)
            return;

        var settings = _nmmSettings();
        if (settings == null || !_bioNudity(settings))
            return;

        _bioNudity(settings) = false;
        __state = settings;
    }

    public static void Finalizer_TryMakePreToilReservations(object __state)
    {
        if (__state != null)
            _bioNudity(__state) = true;
    }

    public static void Prefix_TryAcceptPawn(CompBiosculpterPod __instance, Pawn pawn, CompBiosculpterPod_Cycle cycle)
    {
        if (!TweaksSettings.BiosculpterStripApparel || pawn?.apparel == null || cycle == null)
            return;

        // The same checks the original makes before taking the pawn, so a refused pawn keeps their clothes.
        // remove: false only looks; the original then takes the ingredients.
        if (!__instance.CanAcceptOnceCycleChosen(pawn) || !__instance.PawnCarryingExtraCycleIngredients(pawn, cycle, remove: false))
            return;

        var map = pawn.MapHeld;
        if (map == null)
            return;

        var pos = pawn.PositionHeld;
        foreach (var apparel in new List<Apparel>(pawn.apparel.WornApparel))
        {
            if (!pawn.apparel.IsLocked(apparel))
                pawn.apparel.TryDrop(apparel, out _, pos, forbid: false);
        }
    }
}
