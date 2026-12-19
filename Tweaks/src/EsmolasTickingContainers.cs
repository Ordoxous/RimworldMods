using System;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Ordo.Tweaks;

/// <summary>
/// Performance Esmolas' "static container optimization" prefixes <c>TickManager.RegisterAllTickabilityFor</c> and
/// <c>DeRegisterAllTickabilityFor</c> to skip every <c>Building_OutfitStand</c> and <c>Building_Bookcase</c>. Vanilla puts
/// any <c>IThingHolder</c> in the normal tick list only to tick what it holds, and its outfit stands and bookcases have no
/// ticker of their own. Subclasses can, though: Outfit Stands Plus' mending outfit stands tick rarely and mend in
/// <c>TickRare</c>, so they never mended. When Performance Esmolas skipped the original for such a building whose def
/// ticks, these postfixes register it (or deregister it) as vanilla would. Postfixes run even when a prefix skipped the
/// original, and <c>__runOriginal</c> says whether it did, so Tweaks needs no reference to the mod and doesn't patch its
/// prefix, which is small enough for the JIT to inline.
/// </summary>
[StaticConstructorOnStartup]
public static class EsmolasTickingContainers
{
    public static readonly bool Active = ModsConfig.IsActive("Arkymn.PerformanceEsmolas");

    private static readonly Func<TickManager, Thing, TickList> TickListFor =
        AccessTools.MethodDelegate<Func<TickManager, Thing, TickList>>(AccessTools.Method(typeof(TickManager), "TickListFor"));

    static EsmolasTickingContainers()
    {
        if (!Active)
        {
            return;
        }

        var harmony = new Harmony(typeof(EsmolasTickingContainers).Namespace);
        harmony.TryPatch(
            AccessTools.Method(typeof(TickManager), nameof(TickManager.RegisterAllTickabilityFor)),
            "Verse.TickManager.RegisterAllTickabilityFor",
            "modded outfit stands and bookcases that tick, such as mending outfit stands, still never tick with Performance Esmolas",
            postfix: new HarmonyMethod(typeof(EsmolasTickingContainers), nameof(Postfix_Register))
        );
        harmony.TryPatch(
            AccessTools.Method(typeof(TickManager), nameof(TickManager.DeRegisterAllTickabilityFor)),
            "Verse.TickManager.DeRegisterAllTickabilityFor",
            "modded outfit stands and bookcases that tick may keep ticking after they're despawned",
            postfix: new HarmonyMethod(typeof(EsmolasTickingContainers), nameof(Postfix_DeRegister))
        );
    }

    // The buildings Performance Esmolas skips, when their def ticks
    private static bool TickingContainer(
        Thing t
    ) => t is Building_OutfitStand or Building_Bookcase && t.def.tickerType != TickerType.Never;

    public static void Postfix_Register(
        TickManager __instance,
        Thing t,
        bool __runOriginal
    )
    {
        if (!__runOriginal && TickingContainer(t) && TweaksSettings.EsmolasTickingContainers)
        {
            TickListFor(__instance, t)?.RegisterThing(t);
        }
    }

    // Whatever the setting, so a building registered while it was on isn't left in its tick list. Deregistering one that
    // isn't registered does nothing.
    public static void Postfix_DeRegister(
        TickManager __instance,
        Thing t,
        bool __runOriginal
    )
    {
        if (!__runOriginal && TickingContainer(t))
        {
            TickListFor(__instance, t)?.DeregisterThing(t);
        }
    }
}
