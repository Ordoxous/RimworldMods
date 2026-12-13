using System;
using HarmonyLib;
using Verse;

namespace Ordo.Saddlebound;

// Mount Ownership (optional, font.mountownership.core) lets the player assign mounts to riders. Read by reflection, so
// there's no build reference; without the mod every call answers as if no mount were assigned.
public static class MountOwnershipAdapter
{
    public const string PackageId = "font.mountownership.core";

    // Its joy kind for leisure rides, used in place of ours when it's loaded
    public const string JoyKindDefName = "CompanionMounts_Joyriding";

    public static readonly bool Active = ModsConfig.IsActive(PackageId);

    private static readonly Func<Pawn, Pawn> GetAssignedRiderFunc = Bind("GetAssignedRider");

    private static Func<Pawn, Pawn> Bind(
        string name
    )
    {
        if (!Active)
        {
            return null;
        }

        var method = AccessTools.Method("CompanionMounts.BondedMountUtility:" + name, [typeof(Pawn)]);
        if (method == null)
        {
            Log.Warning($"[Saddlebound] Mount Ownership is loaded but BondedMountUtility.{name} wasn't found; its mount assignments are ignored.");
            return null;
        }

        return AccessTools.MethodDelegate<Func<Pawn, Pawn>>(method);
    }

    public static bool Bound => GetAssignedRiderFunc != null;

    // The rider Mount Ownership assigned this mount to, or null
    public static Pawn AssignedRider(
        Pawn mount
    )
    {
        if (GetAssignedRiderFunc == null)
        {
            return null;
        }

        try
        {
            return GetAssignedRiderFunc(mount);
        }
        catch (Exception e)
        {
            Log.ErrorOnce($"[Saddlebound] Mount Ownership's GetAssignedRider threw: {e}", 0x5ADD1E01);
            return null;
        }
    }
}
