using System.Collections.Generic;
using HarmonyLib;
using Verse;

namespace Ordo.Tweaks;

/// <summary>
/// Keep Converting's target survives its guide's trips. <c>GameComponent_ConvertWatcher.GameComponentTick</c> clears the
/// target of any guide who isn't spawned when it checks: in a shuttle, transport pod or caravan, but also in a biosculpter
/// or carried. A prefix takes guides who are only away off its list for the length of the check, and a finalizer puts them
/// back, so it goes on when they return. Guides gone for good are left to the mod, which drops them as before.
/// </summary>
[StaticConstructorOnStartup]
public static class KeepConvertingAway
{
    public static readonly bool Active = ModsConfig.IsActive("Linnun.KeepConverting");

    private static readonly AccessTools.FieldRef<object, List<Pawn>> trackedGuides;

    static KeepConvertingAway()
    {
        if (!Active)
            return;

        const string lost = "Keep Converting forgets its target when the guide leaves the map";
        var watcher = AccessTools.TypeByName("KeepConverting.GameComponent_ConvertWatcher");
        if (watcher == null || AccessTools.Field(watcher, "trackedGuides")?.FieldType != typeof(List<Pawn>))
        {
            Log.Warning($"[Tweaks] Couldn't find Keep Converting's list of guides, so {lost}.");
            return;
        }

        trackedGuides = AccessTools.FieldRefAccess<List<Pawn>>(watcher, "trackedGuides");
        new Harmony(typeof(KeepConvertingAway).Namespace).TryPatch(
            AccessTools.DeclaredMethod(watcher, nameof(GameComponent.GameComponentTick)),
            "GameComponent_ConvertWatcher.GameComponentTick",
            lost,
            prefix: new HarmonyMethod(typeof(KeepConvertingAway), nameof(Prefix_GameComponentTick)),
            finalizer: new HarmonyMethod(typeof(KeepConvertingAway), nameof(Finalizer_GameComponentTick))
        );
    }

    public static void Prefix_GameComponentTick(object __instance, out List<Pawn> __state)
    {
        __state = null;
        var guides = trackedGuides(__instance);
        for (var i = guides.Count - 1; i >= 0; i--)
        {
            var guide = guides[i];
            if (guide == null || guide.Spawned || !AwayPawns.IsAway(guide) || !TweaksSettings.KeepConvertingAway)
                continue;
            (__state ??= new List<Pawn>()).Add(guide);
            guides.RemoveAt(i);
        }
    }

    public static void Finalizer_GameComponentTick(object __instance, List<Pawn> __state)
    {
        if (__state != null)
            trackedGuides(__instance).AddRange(__state);
    }
}
