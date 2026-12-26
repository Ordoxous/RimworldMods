using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Ordo.Tweaks;

/// <summary>
/// MultiFloors for Keyz' Allow Utilities' "items with no storage" alert. Each level of a base is its own map, and the
/// alert only looks at player homes, which a level (a pocket map) isn't, and only at storage on the item's own map. So
/// items lying on an upper level were never listed, and an item whose only storage was on another level was listed though
/// haulers carry it there through the stairs. Here every level of a home counts, and storage on any level of its stack
/// does.
///
/// A transpiler swaps those two lookups in the alert's <c>FindCulprits</c> and leaves the rest of it alone, so what the
/// mod adds there keeps working: a copy of the method used until 2026-12-26 lost the items marked "haul urgently" that
/// the mod's 2026-12-24 version also checks. The mod is patched by name, so Tweaks needs no reference to its assembly.
/// Nothing is patched without both mods.
/// </summary>
[StaticConstructorOnStartup]
public static class NoStorageAlertLevels
{
    private const string TargetName = "KeyzAllowUtilities.Alert_NoStorage:FindCulprits";
    private const string Lost = "the no storage alert ignores MultiFloors levels";
    public static readonly bool Active = ModsConfig.IsActive("keyz182.keyzallowutilities") && ToolsLevels.Active;

    static NoStorageAlertLevels()
    {
        if (!Active)
            return;

        new Harmony(typeof(NoStorageAlertLevels).Namespace + ".NoStorageAlertLevels").TryPatch(
            AccessTools.Method(TargetName),
            TargetName,
            Lost,
            transpiler: new HarmonyMethod(typeof(NoStorageAlertLevels), nameof(Transpiler_FindCulprits))
        );
    }

    // Last, after the MultiFloors fork's own swap of the home check (ModsHomeAcrossLevels), which logs a miss if the call is
    // already gone. So a missing home check here is normal; a missing storage lookup isn't.
    [HarmonyPriority(Priority.Last)]
    public static IEnumerable<CodeInstruction> Transpiler_FindCulprits(
        IEnumerable<CodeInstruction> instructions
    )
    {
        var storage = AccessTools.PropertyGetter(typeof(HaulDestinationManager), nameof(HaulDestinationManager.AllHaulDestinationsListForReading));
        var home = AccessTools.PropertyGetter(typeof(Map), nameof(Map.IsPlayerHome));
        var found = false;
        foreach (var instruction in instructions)
        {
            if (instruction.operand is MethodInfo method && (method == storage || method == home))
            {
                found |= method == storage;
                instruction.opcode = OpCodes.Call;
                instruction.operand = AccessTools.Method(typeof(NoStorageAlertLevels), method == storage ? nameof(StackDestinations) : nameof(IsHome));
            }

            yield return instruction;
        }

        if (!found)
            Log.Warning($"[Ordo.Tweaks] {TargetName} no longer reads AllHaulDestinationsListForReading, so {Lost}.");
    }

    public static bool IsHome(
        Map map
    ) => TweaksSettings.NoStorageAlertLevels ? ToolsLevels.IsHome(map) : map.IsPlayerHome;

    // The storage of every level in the map's stack; a new list, as the map's own one is the game's
    public static List<IHaulDestination> StackDestinations(
        HaulDestinationManager manager
    )
    {
        if (!TweaksSettings.NoStorageAlertLevels)
            return manager.AllHaulDestinationsListForReading;

        var destinations = new List<IHaulDestination>();
        foreach (var level in ToolsLevels.Stack(manager.map))
            destinations.AddRange(level.haulDestinationManager.AllHaulDestinationsListForReading);
        return destinations;
    }
}
