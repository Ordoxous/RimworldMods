using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;
using PickUpAndHaul;
using RimWorld;
using Verse;
using Verse.AI;

namespace Ordo.Tweaks;

/// <summary>
/// Colony mechs put away things stuck in their inventory, with Pick Up And Haul. It unloads only what's on its own list of
/// hauled things, so anything that drops off the list stays with the mech for good: colonists have the game's own unloading
/// (<see cref="JobGiver_UnloadYourInventory"/>) to fall back on, but it isn't in the mechs' think tree. When a mech at home has
/// nothing left to do but wander, charge or shut down, what it holds off the list goes back on it, and it unloads first.
/// </summary>
[StaticConstructorOnStartup]
public static class MechLeftovers
{
    // A mech that can't get rid of something does its usual thing for a while before it tries again
    private const int RetryTicks = 2500;

    // Frostivus keep food cold in their inventory, and Lashers carry food for the animals they handle
    private const string ApexMechanoidsId = "mortis.apexmechanoids";

    public static readonly bool Active = ModsConfig.IsActive("MemeGoddess.PickUpAndHaul");

    // Its types are only named in methods of their own, called when it's there: naming them in the static constructor made that fail
    // without it, even with nothing to patch
    private static readonly bool WorkModesActive = ModsConfig.IsActive("wvc.sergkart.biotech.MoreMechanoidsWorkModes");

    private static readonly Dictionary<int, int> LastUnload = new();

    static MechLeftovers()
    {
        if (!Active)
            return;

        // What a mech falls back on once it has no work, in vanilla's work modes and in WVC's
        var harmony = new Harmony(typeof(MechLeftovers).Namespace);
        var givers = new List<Type>
        {
            typeof(JobGiver_Wander), typeof(JobGiver_SelfShutdown),
            typeof(JobGiver_GetEnergy_Charger), typeof(JobGiver_GetEnergy_SelfShutdown)
        };
        if (WorkModesActive)
            givers.AddRange(WorkModesGivers());

        foreach (var giver in givers)
        {
            harmony.TryPatch(AccessTools.DeclaredMethod(giver, "TryGiveJob"), $"{giver.FullName}.TryGiveJob",
                "mechs may keep things stuck in their inventory",
                postfix: new HarmonyMethod(typeof(MechLeftovers), nameof(Postfix)) { priority = Priority.Last });
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Type[] WorkModesGivers() =>
    [
        typeof(WVC_WorkModes.JobGiver_GetEnergy_Charger), typeof(WVC_WorkModes.JobGiver_GetEnergy_SelfShutdown),
        typeof(WVC_WorkModes.JobGiver_GoToShutdownZone)
    ];

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool IsWorkModesEscort(
        ThinkNode_JobGiver giver
    ) => giver is WVC_WorkModes.JobGiver_SmartWanderOverseer;

    public static void Postfix(
        ThinkNode_JobGiver __instance,
        Pawn pawn,
        ref Job __result
    )
    {
        if (__result == null || pawn.inventory is not { innerContainer.Count: > 0 } || !pawn.IsColonyMech || !TweaksSettings.MechsUnloadLeftovers)
            return;

        // An escort stays with its mechanitor
        if (__instance is JobGiver_WanderOverseer || (WorkModesActive && IsWorkModesEscort(__instance)))
            return;

        if (CanUnloadNow(pawn) && UnloadJob(pawn) is { } job)
        {
            LastUnload[pawn.thingIDNumber] = Find.TickManager.TicksGame;
            __result = job;
        }
    }

    private static bool CanUnloadNow(
        Pawn mech
    )
    {
        // Away from home, what a mech holds is the caravan's
        if (!mech.Spawned || !MultiFloorsStack.IsHome(mech.Map) || mech.needs?.energy?.IsLowEnergySelfShutdown == true)
            return false;

        // The game also asks for a better job during one: charging goes on, and a haul between levels still needs what it picked up
        if (mech.CurJobDef is { } current && (current == JobDefOf.MechCharge || current.defName.StartsWith("MF_")))
            return false;

        if (mech.def.modContentPack?.PackageId.StartsWith(ApexMechanoidsId, StringComparison.OrdinalIgnoreCase) == true)
            return false;

        // An earlier save may have been loaded since, with a time before the last unload
        var since = LastUnload.TryGetValue(mech.thingIDNumber, out var last) ? Find.TickManager.TicksGame - last : RetryTicks;
        return since is < 0 or >= RetryTicks;
    }

    // Pick Up And Haul's own unload job, or null when nothing is stuck. Its check also says no for a mech in a caravan or other
    // group, and with its mech setting off
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Job UnloadJob(
        Pawn mech
    )
    {
        if (!PawnUnloadChecker.isAutoUnloadInventoryAllowed(mech) || InventoryUtilities.HauledToInventoryComp(mech) is not { } hauled)
            return null;

        var stuck = mech.inventory.innerContainer.Where(thing => !hauled.Contains(thing) && !mech.inventory.NotForSale(thing)).ToList();
        if (stuck.Count == 0)
            return null;

        foreach (var thing in stuck)
            hauled.RegisterHauledItem(thing);

        return PawnUnloadChecker.CheckIfPawnShouldUnloadInventoryAsJob(mech, true);
    }
}
