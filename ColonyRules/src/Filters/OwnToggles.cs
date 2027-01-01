using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Ordo.AllowedThings;

// By the kind of item, as the game's quality range. A minified thing arrives here as what's inside.
public class SpecialThingFilterWorker_WithQuality : SpecialThingFilterWorker
{
    public override bool Matches(
        Thing t
    ) => t.def.FollowQualityThingFilter();

    public override bool AlwaysMatches(
        ThingDef def
    ) => def.FollowQualityThingFilter();

    public override bool CanEverMatch(
        ThingDef def
    ) => def.FollowQualityThingFilter();
}

public class SpecialThingFilterWorker_WithoutQuality : SpecialThingFilterWorker
{
    public override bool Matches(
        Thing t
    ) => !t.def.FollowQualityThingFilter();

    public override bool AlwaysMatches(
        ThingDef def
    ) => !def.FollowQualityThingFilter();

    public override bool CanEverMatch(
        ThingDef def
    ) => !def.FollowQualityThingFilter();
}

/// <summary>
/// Saves this mod's own toggles beside the game's list of turned off ones, not in it. The game loads an unknown toggle in that
/// list as null, and the filter then throws at every item, so a save would break once the mod is removed.
/// </summary>
public static class OwnToggles
{
    public const string Label = "Ordo_AllowedThings_off";

    public static void Patch(
        Harmony harmony
    ) => harmony.TryPatch(
        AccessTools.Method(typeof(ThingFilter), nameof(ThingFilter.ExposeData)),
        "ThingFilter.ExposeData",
        "a save with the quality toggles turned off needs this mod",
        prefix: new HarmonyMethod(typeof(OwnToggles), nameof(Prefix_TakeOut)),
        postfix: new HarmonyMethod(typeof(OwnToggles), nameof(Postfix_SaveApart)),
        finalizer: new HarmonyMethod(typeof(OwnToggles), nameof(Finalizer_PutBack))
    );

    private static bool IsOwn(
        SpecialThingFilterDef def
    ) => def?.workerClass?.Assembly == typeof(OwnToggles).Assembly;

    // The state is the filter's list while a copy without the own toggles is saved in its place
    public static void Prefix_TakeOut(
        ThingFilter __instance,
        out List<SpecialThingFilterDef> __state
    )
    {
        __state = null;
        if (Scribe.mode != LoadSaveMode.Saving || __instance.disallowedSpecialFilters?.Any(IsOwn) != true)
            return;
        __state = __instance.disallowedSpecialFilters;
        __instance.disallowedSpecialFilters = __state.Where(def => !IsOwn(def)).ToList();
    }

    public static void Postfix_SaveApart(
        ThingFilter __instance,
        List<SpecialThingFilterDef> __state
    )
    {
        if (Scribe.mode != LoadSaveMode.Saving && Scribe.mode != LoadSaveMode.LoadingVars)
            return;
        var names = __state == null ? null : string.Join(",", __state.Where(IsOwn).Select(def => def.defName));
        Scribe_Values.Look(ref names, Label);
        if (Scribe.mode != LoadSaveMode.LoadingVars || names.NullOrEmpty())
            return;
        __instance.disallowedSpecialFilters ??= new List<SpecialThingFilterDef>();
        foreach (var name in names.Split(','))
        {
            var def = DefDatabase<SpecialThingFilterDef>.GetNamedSilentFail(name);
            if (def != null && !__instance.disallowedSpecialFilters.Contains(def))
                __instance.disallowedSpecialFilters.Add(def);
        }
    }

    // Also when saving threw
    public static void Finalizer_PutBack(
        ThingFilter __instance,
        List<SpecialThingFilterDef> __state
    )
    {
        if (__state != null)
            __instance.disallowedSpecialFilters = __state;
    }
}
