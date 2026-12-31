using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Ordo.Tweaks;

/// <summary>
/// Shelves and other storage found on a map take nothing once they're the player's, until the player sets them up. They come
/// with their default filter otherwise, so haulers start carrying the colony's items out to a ruin. They become the player's when
/// claimed, or are from the start: Vanilla Expanded Framework gives its structures the map's faction, which is the player where a
/// gravship lands.
/// </summary>
[StaticConstructorOnStartup]
public static class ClaimedStorageEmpty
{
    static ClaimedStorageEmpty()
    {
        var harmony = new Harmony(typeof(ClaimedStorageEmpty).Namespace);
        harmony.TryPatch(
            AccessTools.Method(typeof(Building), nameof(Building.SetFaction)),
            "Building.SetFaction",
            "claimed shelves keep their default storage settings",
            prefix: new HarmonyMethod(Prefix_SetFaction),
            postfix: new HarmonyMethod(Postfix_SetFaction)
        );
        harmony.TryPatch(
            AccessTools.Method(typeof(MapGenerator), nameof(MapGenerator.GenerateContentsIntoMap)),
            "MapGenerator.GenerateContentsIntoMap",
            "shelves generated as the player's keep their default storage settings",
            postfix: new HarmonyMethod(Postfix_GenerateContentsIntoMap)
        );
    }

    // Built storage has its faction before it spawns. Only during play: a scenario's own starting base is made the player's
    // while its map is being set up, and should work as it is.
    public static void Prefix_SetFaction(Building __instance, Faction newFaction, out bool __state) =>
        __state = Current.ProgramState == ProgramState.Playing
                  && IsShelf(__instance)
                  && __instance.Spawned
                  && newFaction != null
                  && newFaction == Faction.OfPlayer
                  && __instance.Faction != newFaction;

    public static void Postfix_SetFaction(Building __instance, bool __state)
    {
        if (__state && TweaksSettings.ClaimedStorageEmpty && !LinkedToOwnStorage(__instance))
            Clear((IHaulDestination)__instance);
    }

    // The map holds only what its generation steps made: a gravship and a scenario's starting base are placed later
    public static void Postfix_GenerateContentsIntoMap(Map map)
    {
        // Map Preview generates maps without most of their managers
        if (!TweaksSettings.ClaimedStorageEmpty || map.haulDestinationManager == null)
            return;
        foreach (var storage in map.haulDestinationManager.AllHaulDestinationsListInPriorityOrder.ToList())
        {
            if (storage is Building { Faction: { IsPlayer: true } } building && IsShelf(building))
                Clear(storage);
        }
    }

    // Bookcases and outfit stands too, but not graves
    private static bool IsShelf(Building building) => building is IStorageGroupMember and IHaulDestination;

    // Tells the haulers' lists too, through the settings' own callback
    private static void Clear(IHaulDestination storage) => storage.GetStoreSettings()?.filter.SetDisallowAll();

    // Linked storage shares one filter, so clearing it would clear the colony's own shelves
    private static bool LinkedToOwnStorage(Building building)
    {
        if (((IStorageGroupMember)building).Group is not { } group)
            return false;
        foreach (var member in group.members)
        {
            if (member != building && member is Thing { Faction: { IsPlayer: true } })
                return true;
        }
        return false;
    }
}
