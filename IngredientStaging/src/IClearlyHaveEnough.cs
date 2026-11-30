using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Verse;

namespace Ordo.IngredientStaging;

/// <summary>
/// I Clearly Have Enough (mlie.iclearlyhaveenough), patched by name only when it's active. It keeps its own count of every
/// spawned resource on the map, for the build panel's "enough materials" readout, apart from vanilla's resource counter;
/// staged items aren't spawned, so they'd drop out of it.
/// </summary>
public static class IClearlyHaveEnough
{
    public const string PackageId = "mlie.iclearlyhaveenough";

    private static FieldInfo countsField;

    public static void Patch(
        Harmony harmony
    )
    {
        if (!ModsConfig.IsActive(PackageId))
        {
            return;
        }

        var counter = AccessTools.TypeByName("IClearlyHaveEnough.AllResourcesCounter_MapComponent");
        countsField = counter == null ? null : AccessTools.Field(counter, "resourceCounts");
        if (countsField == null)
        {
            Log.Warning("[IngredientStaging] Couldn't find I Clearly Have Enough's resource counts, so its build readout doesn't count staged items.");
            return;
        }

        harmony.TryPatch(
            AccessTools.Method(counter, "UpdateResourceCounts"),
            "I Clearly Have Enough's AllResourcesCounter_MapComponent.UpdateResourceCounts",
            "its build readout doesn't count staged items",
            postfix: new HarmonyMethod(typeof(IClearlyHaveEnough), nameof(UpdateResourceCounts_Postfix))
        );
    }

    private static void UpdateResourceCounts_Postfix(
        MapComponent __instance
    )
    {
        if (countsField.GetValue(__instance) is Dictionary<ThingDef, int> counts)
        {
            StagingTracker.AddStagedTo(__instance.map, counts);
        }
    }
}
