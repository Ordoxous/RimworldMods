using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace Ordo.Tweaks;

/// <summary>
/// Buildings may share an interaction spot, but only one of those sharing it is used at a time. Vanilla refuses the overlap
/// when the building being placed has <see cref="PlaceWorker_PreventInteractionSpotOverlap"/>, which only some have. In use, it
/// covers just the jobs that reserve the spot itself (bills, research): most others, such as drills, scanners, turrets and mech
/// chargers, reserve only their building, so two of those on one spot would be used at once. Here a building can't be reserved
/// while another pawn has reserved one that shares its spot, and a job the player forces interrupts that pawn, as it does for
/// the building itself.
/// </summary>
[StaticConstructorOnStartup]
public static class SharedInteractionSpots
{
    private static readonly AccessTools.FieldRef<ReservationManager, List<ReservationManager.Reservation>> Reservations;

    static SharedInteractionSpots()
    {
        var harmony = new Harmony(typeof(SharedInteractionSpots).Namespace);
        var field = AccessTools.Field(typeof(ReservationManager), "reservations");
        if (field == null)
        {
            Log.Warning("[Tweaks] Couldn't find ReservationManager.reservations, so buildings can't share interaction spots.");
            return;
        }

        Reservations = AccessTools.FieldRefAccess<ReservationManager, List<ReservationManager.Reservation>>(field);
        // Placement last, so spots are never shared without the rest
        if (harmony.TryPatch(
                AccessTools.Method(typeof(ReservationManager), nameof(ReservationManager.CanReserve)),
                "ReservationManager.CanReserve",
                "buildings can't share interaction spots",
                postfix: new HarmonyMethod(Postfix_CanReserve)
            )
            && harmony.TryPatch(
                AccessTools.Method(typeof(ReservationManager), nameof(ReservationManager.Reserve)),
                "ReservationManager.Reserve",
                "buildings can't share interaction spots",
                postfix: new HarmonyMethod(Postfix_Reserve)
            ))
        {
            harmony.TryPatch(
                AccessTools.Method(typeof(PlaceWorker_PreventInteractionSpotOverlap), nameof(PlaceWorker.AllowsPlacing)),
                "PlaceWorker_PreventInteractionSpotOverlap.AllowsPlacing",
                "buildings can't share interaction spots",
                prefix: new HarmonyMethod(Prefix_AllowsPlacing)
            );
        }
    }

    public static bool Prefix_AllowsPlacing(
        ref AcceptanceReport __result
    )
    {
        if (!TweaksSettings.SharedInteractionSpots)
            return true;

        __result = true;
        return false;
    }

    // Called very often, so the cheap checks come first
    public static void Postfix_CanReserve(
        ReservationManager __instance,
        Pawn claimant,
        LocalTargetInfo target,
        ReservationLayerDef layer,
        bool ignoreOtherReservations,
        ref bool __result
    )
    {
        if (!__result || ignoreOtherReservations || layer != null
            || target.Thing is not Building { Spawned: true, def.hasInteractionCell: true } building
            || !TweaksSettings.SharedInteractionSpots)
            return;

        var spot = building.InteractionCell;
        for (var i = 0; i < 4; i++)
        {
            if (Sharing(building, spot, i) is { } other
                && __instance.FirstRespectedReserver(other, claimant) is { Spawned: true } user && user != claimant
                // A pawn already using the building keeps it
                && !__instance.ReservedBy(building, claimant))
            {
                __result = false;
                return;
            }
        }
    }

    public static void Postfix_Reserve(
        ReservationManager __instance,
        Pawn claimant,
        Job job,
        LocalTargetInfo target,
        ReservationLayerDef layer,
        bool canReserversStartJobs,
        bool __result
    )
    {
        if (!__result || job is not { playerForced: true } || layer != null
            || target.Thing is not Building { Spawned: true, def.hasInteractionCell: true } building
            || !TweaksSettings.SharedInteractionSpots)
            return;

        var spot = building.InteractionCell;
        for (var i = 0; i < 4; i++)
        {
            if (Sharing(building, spot, i) is not { } other || __instance.FirstRespectedReserver(other, claimant) == null)
                continue;

            // A copy: ending a job releases its reservations
            foreach (var reservation in Reservations(__instance).Where(held => held.Target == other).ToList())
            {
                var user = reservation.Claimant;
                if (user != claimant && user.Spawned && __instance.IsReservedAndRespected(other, claimant))
                    user.jobs.EndCurrentOrQueuedJob(reservation.Job, JobCondition.InterruptForced, canReserversStartJobs);
            }
        }
    }

    // The building on the given side of the spot, if it's another one used from there. As in vanilla's own check for sitting
    // spots (ReservationUtility.CanReserveSittableOrSpot), only buildings that touch the spot count.
    private static Building Sharing(
        Building building,
        IntVec3 spot,
        int side
    )
    {
        var cell = spot + GenAdj.CardinalDirections[side];
        if (!cell.InBounds(building.Map))
            return null;

        var other = cell.GetEdifice(building.Map);
        return other != null && other != building && other.def.hasInteractionCell && other.InteractionCell == spot ? other : null;
    }
}
