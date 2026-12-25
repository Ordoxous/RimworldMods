using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Ordo.Tweaks;

/// <summary>
/// Brings back Quick Area's double click to fill a room with a zone (growing zones fill the clicked terrain) when
/// Disconnected Zones is also loaded. Both put a prefix on <c>Designator_ZoneAdd.DesignateMultiCell</c> at the same
/// priority, and Disconnected Zones' comes first and always returns false (it replaces vanilla's method). Harmony skips a
/// later prefix once one has returned false if it could change the original's arguments, and to Harmony Quick Area's
/// <c>IEnumerable&lt;IntVec3&gt; cells</c> parameter counts, as any reference type does. So Quick Area never saw a click.
/// This moves Quick Area's prefix in front. On the second click it fills the zone the first click made, and Disconnected
/// Zones then only selects that zone, as it does for any single click on an existing zone.
/// </summary>
[StaticConstructorOnStartup]
public static class QuickAreaDisconnectedZones
{
    private const string QuickAreaHarmonyId = "HellRevenger.QuickArea";

    static QuickAreaDisconnectedZones()
    {
        if (!ModsConfig.IsActive("hellrevenger.quickarea") || !ModsConfig.IsActive("weefbellington.disconnectedzones"))
            return;

        // Both mods patch from their own [StaticConstructorOnStartup] constructors, which may run after this one
        LongEventHandler.ExecuteWhenFinished(MoveQuickAreaFirst);
    }

    private static void MoveQuickAreaFirst()
    {
        var original = AccessTools.Method(typeof(Designator_ZoneAdd), nameof(Designator_ZoneAdd.DesignateMultiCell));
        // Missing when Quick Area fell back to postfixes, which Disconnected Zones doesn't stop
        var quickArea = Harmony.GetPatchInfo(original)?.Prefixes.FirstOrDefault(p => p.owner == QuickAreaHarmonyId);
        if (quickArea == null)
            return;

        var harmony = new Harmony(typeof(QuickAreaDisconnectedZones).Namespace);
        harmony.Unpatch(original, quickArea.PatchMethod);
        harmony.TryPatch(
            original,
            "Designator_ZoneAdd.DesignateMultiCell",
            "Quick Area's double click doesn't fill zones (Disconnected Zones' prefix stops it)",
            prefix: new HarmonyMethod(quickArea.PatchMethod, Priority.First)
        );
    }
}
