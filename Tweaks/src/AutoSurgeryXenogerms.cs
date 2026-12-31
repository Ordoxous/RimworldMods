using System.Linq;
using System.Runtime.CompilerServices;
using AutoSurgeryPolicy;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Ordo.Tweaks;

/// <summary>
/// An Auto Surgery Policy rule that implants a xenogerm takes any with the rule's name: the last one, leaving nothing for
/// ReSplice's duplicator to copy, or a copy made without its archite genes. With <c>AutoSurgeryKeepLastXenogerm</c> it takes
/// the ones with the most genes, and in a colony with a duplicator it leaves the last. One inside a duplicator counts as
/// kept, so with a repeating order every copy can be used. Without a duplicator the last one is no use kept, so it's taken.
/// </summary>
[StaticConstructorOnStartup]
public static class AutoSurgeryXenogerms
{
    public static readonly bool Active = AutoSurgeryImmunity.Active && XenogermDuplicators.Active;

    static AutoSurgeryXenogerms()
    {
        if (Active)
        {
            Patch(new Harmony(typeof(AutoSurgeryXenogerms).Namespace));
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Patch(Harmony harmony) =>
        harmony.TryPatch(
            AccessTools.Method(typeof(AutoSurgeryWorker), nameof(AutoSurgeryWorker.FindAvailableXenogerm), [typeof(Map), typeof(string)]),
            "AutoSurgeryPolicy.AutoSurgeryWorker.FindAvailableXenogerm",
            "surgery policies may implant the last xenogerm of a kind",
            postfix: new HarmonyMethod(typeof(AutoSurgeryXenogerms), nameof(Postfix_FindAvailableXenogerm)));

    public static void Postfix_FindAvailableXenogerm(Map map, string xenogermName, ref Xenogerm __result)
    {
        if (__result == null || !TweaksSettings.AutoSurgeryKeepLastXenogerm)
        {
            return;
        }

        // The mod's own conditions, and not one that's about to be copied
        var best = map.listerThings.ThingsOfDef(ThingDefOf.Xenogerm).OfType<Xenogerm>()
            .Where(xenogerm => xenogerm.xenotypeName == xenogermName && xenogerm.Spawned && !xenogerm.Position.Fogged(map)
                && xenogerm.GeneSet != null && XenogermGroup.IsFree(xenogerm))
            .OrderByDescending(xenogerm => xenogerm.GeneSet.GenesListForReading.Count)
            .FirstOrDefault();
        __result = best != null && !IsLast(best, map) ? best : null;
    }

    private static bool IsLast(Xenogerm xenogerm, Map map)
    {
        var duplicators = XenogermDuplicators.On(map).ToList();
        if (duplicators.Count == 0)
        {
            return false;
        }

        var kind = XenogermKind.Of(xenogerm);
        if (duplicators.Any(duplicator => kind.Matches(XenogermDuplicators.StoredIn(duplicator))))
        {
            return false;
        }

        // Forbidden ones are kept too, but not those that are about to be implanted
        return !MultiFloorsStack.WithLevels(map)
            .SelectMany(level => level.listerThings.ThingsOfDef(ThingDefOf.Xenogerm))
            .OfType<Xenogerm>()
            .Any(other => other != xenogerm && other.targetPawn == null && !other.PositionHeld.Fogged(other.MapHeld) && kind.Matches(other));
    }
}
