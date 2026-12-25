using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Ordo.Tweaks;

/// <summary>
/// MultiFloors for Keyz' Allow Utilities' "items with no storage" alert. Each level of a base is its own map, and the
/// alert only looked at player homes, which a level (a pocket map) isn't, and only at storage on the item's own map. So
/// items lying on an upper level were never listed, and an item whose only storage was on another level was listed though
/// haulers carry it there through the stairs. Here every level of a home counts, and storage on any level of its stack
/// does. A prefix replaces the alert's <c>FindCulprits</c>, found by name so Tweaks needs no reference to the mod's
/// assembly. Nothing is patched without both mods.
/// </summary>
[StaticConstructorOnStartup]
public static class NoStorageAlertLevels
{
    private const string AlertTypeName = "KeyzAllowUtilities.Alert_NoStorage";
    public static readonly bool Active = ModsConfig.IsActive("keyz182.keyzallowutilities") && ToolsLevels.Active;

    private static AccessTools.FieldRef<object, List<Thing>> culprits;

    static NoStorageAlertLevels()
    {
        if (!Active)
            return;

        var alert = AccessTools.TypeByName(AlertTypeName);
        if (alert == null || AccessTools.Field(alert, "culprits") == null)
        {
            Log.Warning($"[Ordo.Tweaks] {AlertTypeName} or its culprits field is gone; the no storage alert ignores MultiFloors levels");
            return;
        }

        culprits = AccessTools.FieldRefAccess<List<Thing>>(alert, "culprits");
        new Harmony(typeof(NoStorageAlertLevels).Namespace + ".NoStorageAlertLevels").TryPatch(
            AccessTools.Method(alert, "FindCulprits"),
            $"{AlertTypeName}.FindCulprits",
            "the no storage alert ignores MultiFloors levels",
            prefix: new HarmonyMethod(typeof(NoStorageAlertLevels), nameof(Prefix_FindCulprits))
        );
    }

    public static bool Prefix_FindCulprits(object __instance)
    {
        if (!TweaksSettings.NoStorageAlertLevels)
            return true;

        var found = culprits(__instance);
        found.Clear();
        foreach (var map in Find.Maps)
        {
            if (!ToolsLevels.IsHome(map))
                continue;

            List<IHaulDestination> destinations = null;
            foreach (var thing in map.listerHaulables.ThingsPotentiallyNeedingHauling())
            {
                if (!thing.Spawned || thing.IsForbidden(Faction.OfPlayer))
                    continue;

                // Only gathered once the level has something to check
                destinations ??= StackDestinations(map);
                if (!AnyAccepts(thing, destinations))
                    found.Add(thing);
            }
        }

        return false;
    }

    private static List<IHaulDestination> StackDestinations(Map map)
    {
        var destinations = new List<IHaulDestination>();
        foreach (var level in ToolsLevels.Stack(map))
            destinations.AddRange(level.haulDestinationManager.AllHaulDestinationsListForReading);
        return destinations;
    }

    private static bool AnyAccepts(Thing thing, List<IHaulDestination> destinations)
    {
        for (var i = 0; i < destinations.Count; i++)
        {
            var destination = destinations[i];
            if (destination.HaulDestinationEnabled && destination.Accepts(thing))
                return true;
        }

        return false;
    }
}
