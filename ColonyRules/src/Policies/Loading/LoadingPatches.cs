using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace Ordo.PolicyThings;

[StaticConstructorOnStartup]
public static class LoadingPatches
{
    static LoadingPatches()
    {
        if (!Ordo.ColonyRules.Parts.Policies)
            return;
        var harmony = new Harmony(PolicyThingsMod.HarmonyId);
        // The one without a map is what the Unload and Cancel load button calls; the game's own cleaning up calls the other
        harmony.TryPatch(AccessTools.Method(typeof(CompTransporter), nameof(CompTransporter.CancelLoad), new System.Type[0]), "CompTransporter.CancelLoad",
            "a shuttle is loaded again right after it's unloaded", postfix: new HarmonyMethod(typeof(LoadingPatches), nameof(CancelLoad_Postfix)));
        harmony.TryPatch(AccessTools.Method(typeof(CompTransporter), nameof(CompTransporter.SubtractFromToLoadList)), "CompTransporter.SubtractFromToLoadList",
            "a policy's shuttle says it's finished loading every time it catches up", prefix: new HarmonyMethod(typeof(LoadingPatches), nameof(SubtractFromToLoadList_Prefix)));
        harmony.TryPatch(AccessTools.Method(typeof(JobDriver_HaulToContainer), "MakeNewToils"), "JobDriver_HaulToContainer.MakeNewToils",
            "an item the policy stops allowing is still loaded if a hauler was already fetching it", postfix: new HarmonyMethod(typeof(LoadingPatches), nameof(MakeNewToils_Postfix)));
    }

    public static void CancelLoad_Postfix(
        CompTransporter __instance
    ) => __instance.parent.GetComp<CompLoadingPolicy>()?.Notify_Unloaded();

    // Haulers give up an item its policy has stopped allowing. The list is remade at once, or it would send them for it again.
    public static void MakeNewToils_Postfix(
        JobDriver_HaulToContainer __instance
    )
    {
        if (__instance is not JobDriver_HaulToTransporter driver || driver.Container?.TryGetComp<CompLoadingPolicy>() is not { } comp)
            return;
        driver.FailOn(() =>
        {
            if (!comp.Refuses(driver.ThingToCarry))
                return false;
            comp.Sync();
            return true;
        });
    }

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
