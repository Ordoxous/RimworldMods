using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Ordo.BridgeTools.Scenarios;

// NoStorageAlertLevels: Keyz' Allow Utilities' "items with no storage" alert across MultiFloors levels. The alert is asked
// directly (a fresh one, its FindCulprits by name), so nothing waits for its 250-tick interval.
public static partial class TweaksScenarios
{
    private const string KeyzId = "keyz182.keyzallowutilities";

    private static async Task LevelsNoStorageAlert(
        ScenarioContext context
    )
    {
        using var level = new UpperLevel(context);
        if (level.Map == null)
            return;

        var steel = GenSpawn.Spawn(ThingDefOf.Steel, context.Cell(4, 11), level.Map);
        // A chunk isn't haulable until it's marked, so only the alert's "haul urgently" part can list it
        var chunk = GenSpawn.Spawn(DefDatabase<ThingDef>.GetNamed("ChunkGranite"), context.Cell(6, 11), level.Map);
        Zone_Stockpile stockpile = null;
        try
        {
            var found = NoStorageCulprits();
            context.Check("steel upstairs with no storage on any level is listed", found.Contains(steel));
            context.Check("an unmarked chunk isn't", !found.Contains(chunk));

            var urgent = DefDatabase<DesignationDef>.GetNamed("KAU_HaulUrgentlyDesignation");
            level.Map.designationManager.AddDesignation(new Designation(chunk, urgent));
            context.Check("the chunk marked \"haul urgently\" is listed", NoStorageCulprits().Contains(chunk));

            stockpile = new Zone_Stockpile(StorageSettingsPreset.DefaultStockpile, context.Map.zoneManager);
            context.Map.zoneManager.RegisterZone(stockpile);
            stockpile.AddCell(context.Cell(-8, -8));
            stockpile.settings.filter.SetAllow(ThingDefOf.Steel, true);
            stockpile.settings.filter.SetAllow(chunk.def, false);
            found = NoStorageCulprits();
            context.Check("with a stockpile for steel on the ground, the steel isn't listed", !found.Contains(steel));
            context.Check("the chunk, which it doesn't take, still is", found.Contains(chunk));

            stockpile.settings.filter.SetAllow(chunk.def, true);
            context.Check("once it takes chunks, the chunk isn't", !NoStorageCulprits().Contains(chunk));

            await WithSetting("NoStorageAlertLevels", "false", () =>
            {
                context.Check("with the setting off, storage on another level doesn't count", NoStorageCulprits().Contains(chunk));
                return Task.CompletedTask;
            });
        }
        finally
        {
            stockpile?.Delete();
        }
    }

    private static List<Thing> NoStorageCulprits()
    {
        var type = AccessTools.TypeByName("KeyzAllowUtilities.Alert_NoStorage");
        var alert = Activator.CreateInstance(type);
        AccessTools.Method(type, "FindCulprits").Invoke(alert, null);
        return ((IEnumerable<Thing>)AccessTools.Field(type, "culprits").GetValue(alert)).ToList();
    }
}
