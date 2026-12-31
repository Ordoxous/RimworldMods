using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using ReSpliceCore;
using RimWorld;
using UnityEngine;
using Verse;

namespace Ordo.Tweaks;

/// <summary>
/// ReSplice's xenogerm duplicator, with orders like a bill's (setting <c>XenogermDuplicatorOrders</c>). ReSplice lists every
/// xenogerm there is, one row each, makes one copy, and leaves archite genes out of it when there aren't enough capsules.
/// - The "duplicate xenogerm" button opens <see cref="Dialog_DuplicateXenogerm"/>, with a row per kind and repeat modes.
/// - The order is kept by <see cref="CompXenogermDuplicatorOrder"/>, which Patches/XenogermDuplicatorOrders.xml adds. It
///   chooses the xenogerm to copy and leaves it in the machine between copies.
/// - The capsules a copy needs raise the machine's target level while they're missing, so the usual refueling brings them
///   (and the MultiFloors fork, from other levels), and the work waits for them.
/// Without an order (or with the setting off) the machine works as ReSplice made it. ReSplice's types are only touched in
/// methods that run when it's active.
/// </summary>
[StaticConstructorOnStartup]
public static class XenogermDuplicators
{
    public static readonly bool Active = ModsConfig.BiotechActive && ModsConfig.IsActive("ReSplice.XOTR.Core");

    public static readonly ThingDef Def = Active ? DefDatabase<ThingDef>.GetNamedSilentFail("RS_XenoGermDuplicator") : null;

    // The MultiFloors fork brings what a machine was told to use from other levels, by its settings; the Workshop version
    // doesn't, so there only the machine's own level counts
    private static readonly MethodInfo ForkThingsOnLevels = AccessTools.TypeByName("MultiFloors.Ordo.OrdersAcrossLevels") is { } orders
        ? AccessTools.Method(orders, "ThingsOfDefOnLevels")
        : null;

    static XenogermDuplicators()
    {
        if (Def != null)
        {
            Patch(new Harmony(typeof(XenogermDuplicators).Namespace));
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Patch(Harmony harmony)
    {
        // The copies go through this one; without it an order would never finish, so nothing else is changed
        if (!harmony.TryPatch(
                AccessTools.Method(typeof(Building_XenogermDuplicator), "FinishJob"),
                "Building_XenogermDuplicator.FinishJob",
                "the xenogerm duplicator has no repeating orders",
                prefix: new HarmonyMethod(typeof(XenogermDuplicators), nameof(Prefix_FinishJob)))
            || !harmony.TryPatch(
                AccessTools.Method(typeof(Building_XenogermDuplicator), "JobCleanup"),
                "Building_XenogermDuplicator.JobCleanup",
                "the xenogerm duplicator has no repeating orders",
                postfix: new HarmonyMethod(typeof(XenogermDuplicators), nameof(Postfix_JobCleanup)))
            || !harmony.TryPatch(
                AccessTools.Method(typeof(Building_Processor), "DoWork"),
                "Building_Processor.DoWork",
                "the xenogerm duplicator has no repeating orders",
                prefix: new HarmonyMethod(typeof(XenogermDuplicators), nameof(Prefix_DoWork))))
        {
            return;
        }

        harmony.TryPatch(
            AccessTools.Method(typeof(Building_XenogermDuplicator), nameof(Building_XenogermDuplicator.GetGizmos)),
            "Building_XenogermDuplicator.GetGizmos",
            "the xenogerm duplicator keeps its own list of xenogerms",
            postfix: new HarmonyMethod(typeof(XenogermDuplicators), nameof(Postfix_GetGizmos)));
        harmony.TryPatch(
            AccessTools.PropertyGetter(typeof(CompRefuelable), nameof(CompRefuelable.TargetFuelLevel)),
            "CompRefuelable.TargetFuelLevel",
            "archite capsules for an ordered xenogerm copy aren't brought by themselves",
            postfix: new HarmonyMethod(typeof(XenogermDuplicators), nameof(Postfix_TargetFuelLevel)));
        harmony.TryPatch(
            AccessTools.PropertyGetter(typeof(CompRefuelable), nameof(CompRefuelable.ShouldAutoRefuelNow)),
            "CompRefuelable.ShouldAutoRefuelNow",
            "archite capsules for an ordered xenogerm copy aren't topped up from above 30%",
            postfix: new HarmonyMethod(typeof(XenogermDuplicators), nameof(Postfix_ShouldAutoRefuelNow)));
    }

    // The colony's duplicators on the map and its other levels
    public static IEnumerable<Building> On(Map map) =>
        Def == null
            ? []
            : MultiFloorsStack.WithLevels(map).SelectMany(level => level.listerThings.ThingsOfDef(Def)).OfType<Building>()
                .Where(building => building.Faction == Faction.OfPlayer);

    // Whether a duplicator is waiting for this very xenogerm
    public static bool IsWanted(Xenogerm xenogerm) => On(xenogerm.MapHeld).Any(building => WantedBy(building) == xenogerm);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static Xenogerm WantedBy(Building building) => ((Building_XenogermDuplicator)building).xenogermToDuplicate;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static Xenogerm StoredIn(Building building) => ((Building_XenogermDuplicator)building).StoredXenogerm;

    // The things a machine on the map can be brought
    public static IEnumerable<Thing> InReach(Map map, ThingDef def)
    {
        var things = ForkThingsOnLevels != null
            ? (List<Thing>)ForkThingsOnLevels.Invoke(null, [map.listerThings, def])
            : map.listerThings.ThingsOfDef(def);
        return things.Where(thing => thing.Spawned && !thing.Position.Fogged(thing.Map));
    }

    private static CompXenogermDuplicatorOrder OrderOf(ThingWithComps thing) =>
        thing?.def == Def && thing.GetComp<CompXenogermDuplicatorOrder>() is { Working: true } comp ? comp : null;

    public static bool Prefix_FinishJob(Building __instance)
    {
        if (OrderOf(__instance) is not { } comp)
        {
            return true;
        }

        comp.FinishCopy();
        return false;
    }

    // Finished or canceled, by ReSplice's code or ours
    public static void Postfix_JobCleanup(Building __instance) => __instance.GetComp<CompXenogermDuplicatorOrder>()?.Clear();

    public static bool Prefix_DoWork(Building __instance) => OrderOf(__instance) is not { } comp || comp.CanWork;

    public static void Postfix_TargetFuelLevel(CompRefuelable __instance, ref float __result)
    {
        if (OrderOf(__instance.parent) is { } comp)
        {
            __result = Mathf.Max(__result, comp.CapsulesNeeded);
        }
    }

    // Vanilla refuels only from 30% of the target down, which for a target of 3 leaves a machine with 1 waiting forever
    public static void Postfix_ShouldAutoRefuelNow(CompRefuelable __instance, ref bool __result)
    {
        if (!__result && OrderOf(__instance.parent) is { } comp && __instance.Fuel < comp.CapsulesNeeded)
        {
            __result = __instance.ShouldAutoRefuelNowIgnoringFuelPct;
        }
    }

    public static IEnumerable<Gizmo> Postfix_GetGizmos(IEnumerable<Gizmo> __result, Building __instance)
    {
        var comp = TweaksSettings.XenogermDuplicatorOrders && __instance.Faction == Faction.OfPlayer ? __instance.GetComp<CompXenogermDuplicatorOrder>() : null;
        if (comp == null)
        {
            foreach (var gizmo in __result)
            {
                yield return gizmo;
            }

            yield break;
        }

        string duplicate = "RS.DuplicateXenogerm".Translate();
        string cancel = "RS.CancelXenogermDuplication".Translate();
        foreach (var gizmo in __result)
        {
            if (gizmo is Command_Action command && command.defaultLabel == duplicate)
            {
                yield return new Command_Action
                {
                    defaultLabel = duplicate + "...",
                    defaultDesc = "Ordo_Tweaks_DuplicateXenogermDesc".Translate(),
                    icon = command.icon,
                    groupable = false,
                    action = () => Find.WindowStack.Add(new Dialog_DuplicateXenogerm(comp))
                };
            }
            else if (comp.order == null || gizmo is not Command_Action other || other.defaultLabel != cancel)
            {
                yield return gizmo;
            }
        }

        // ReSplice's is only there with a xenogerm chosen or inside, and drops it on the machine's own cell
        if (comp.order != null)
        {
            yield return new Command_Action
            {
                defaultLabel = cancel,
                defaultDesc = "RS.CancelXenogermDuplicationDesc".Translate(),
                activateSound = SoundDefOf.Tick_Tiny,
                icon = ContentFinder<Texture2D>.Get("UI/Designators/Cancel"),
                action = comp.Cancel
            };
        }
    }
}
