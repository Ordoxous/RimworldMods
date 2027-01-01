using System;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Ordo.AnimalGrazing;

/// <summary>
/// Leaves mounts to their riders. Giddy-Up keeps the game's pen roping off an animal that's ridden or waiting for its rider
/// by patching the pen work giver, which the grazing posts' own one doesn't go through. Mount Ownership keeps handlers off an
/// assigned mount parked where its rider works. Both are optional: their jobs are known by name, and the parked mounts are
/// read by reflection.
/// </summary>
public static class MountCompat
{
    private const string MountOwnershipId = "font.mountownership.core";

    private static readonly Func<object> usageComponent;

    // MountUsageGameComponent.TryGetParkedWorkAnchor(Pawn mount, out Pawn rider, out IntVec3 anchor)
    private static readonly MethodInfo tryGetParked;

    static MountCompat()
    {
        if (!ModsConfig.IsActive(MountOwnershipId))
            return;
        var type = AccessTools.TypeByName("CompanionMounts.MountUsageGameComponent");
        var current = AccessTools.PropertyGetter(type, "Current");
        var parked = AccessTools.Method(type, "TryGetParkedWorkAnchor", [typeof(Pawn), typeof(Pawn).MakeByRefType(), typeof(IntVec3).MakeByRefType()]);
        if (current == null || !current.IsStatic || parked == null || parked.ReturnType != typeof(bool))
        {
            Log.Warning("[AnimalGrazing] Mount Ownership has changed: handlers may lead mounts parked where their riders work to grazing posts.");
            return;
        }
        usageComponent = () => current.Invoke(null, null);
        tryGetParked = parked;
    }

    /// <summary>Whether Mount Ownership's parked mounts can be read.</summary>
    public static bool MountOwnershipBound => tryGetParked != null;

    /// <summary>
    /// Whether <paramref name="animal" /> is being ridden, waits for its rider, or is parked where its rider works, and
    /// <paramref name="handler" /> isn't that rider. Riders may lead their own mount to a post.
    /// </summary>
    public static bool LeftForRider(
        Pawn handler,
        Pawn animal
    )
    {
        var rider = RiderInJob(animal.CurJob);
        if (rider == null && animal.jobs?.jobQueue is { Count: > 0 } queue)
            // After a dismount the mount wanders a few seconds before its queued wait starts
            for (var i = 0; i < queue.Count && rider == null; i++)
                rider = RiderInJob(queue[i].job);
        rider ??= ParkedFor(animal);
        return rider != null && rider != handler;
    }

    // Giddy-Up's jobs for a mount, both aimed at the rider
    private static Pawn RiderInJob(Verse.AI.Job job) =>
        job?.def.defName is "Mounted" or "WaitForRider" ? job.targetA.Thing as Pawn : null;

    private static Pawn ParkedFor(Pawn animal)
    {
        if (tryGetParked == null || usageComponent() is not { } component)
            return null;
        var arguments = new object[] { animal, null, null };
        if (!(bool)tryGetParked.Invoke(component, arguments))
            return null;
        // As Mount Ownership: once the rider is asleep or away, the mount is anyone's to lead
        return arguments[1] is Pawn { Spawned: true } rider && rider.Map == animal.Map && rider.Awake() ? rider : null;
    }
}
