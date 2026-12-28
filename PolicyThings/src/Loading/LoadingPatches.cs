using HarmonyLib;
using RimWorld;
using Verse;

namespace Ordo.PolicyThings;

[StaticConstructorOnStartup]
public static class LoadingPatches
{
    static LoadingPatches()
    {
        var harmony = new Harmony(PolicyThingsMod.HarmonyId);
        // The one without a map is what the Unload and Cancel load button calls; the game's own cleaning up calls the other
        harmony.TryPatch(AccessTools.Method(typeof(CompTransporter), nameof(CompTransporter.CancelLoad), new System.Type[0]), "CompTransporter.CancelLoad",
            "a shuttle is loaded again right after it's unloaded", postfix: new HarmonyMethod(typeof(LoadingPatches), nameof(CancelLoad_Postfix)));
        harmony.TryPatch(AccessTools.Method(typeof(CompTransporter), nameof(CompTransporter.SubtractFromToLoadList)), "CompTransporter.SubtractFromToLoadList",
            "a policy's shuttle says it's finished loading every time it catches up", prefix: new HarmonyMethod(typeof(LoadingPatches), nameof(SubtractFromToLoadList_Prefix)));
    }

    public static void CancelLoad_Postfix(
        CompTransporter __instance
    ) => __instance.parent.GetComp<CompLoadingPolicy>()?.Notify_Unloaded();

    // "Finished loading" is for what the player asked for, not for each item the policy picks up
    public static void SubtractFromToLoadList_Prefix(
        CompTransporter __instance,
        ref bool sendMessageOnFinished
    )
    {
        if (sendMessageOnFinished && __instance.parent.GetComp<CompLoadingPolicy>() is { Policy: not null, OnlyOursLeft: true })
            sendMessageOnFinished = false;
    }
}
