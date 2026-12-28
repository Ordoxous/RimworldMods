using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Ordo.Tweaks;
using RimWorld;
using Verse;

namespace Ordo.BridgeTools.Scenarios;

// NoStorageAlert: kinds of item no storage of the base is set to take. No item is ever placed: only storage settings count.
// A fresh alert is asked each time, so nothing waits for its interval.
public static partial class TweaksScenarios
{
    private static Task NoStorageForItems(
        ScenarioContext context
    )
    {
        NoStorageReady(context);
        var chunk = NoStorageChunk;
        var missing = NoStorageMissing(context.Map);
        context.Check($"with no storage, all is missing ({missing.Count}), steel and chunks too", missing.Contains(ThingDefOf.Steel) && missing.Contains(chunk));
        var tree = DefDatabase<ThingDef>.GetNamed("Plant_TreeOak");
        context.Check("a storage tab lists trees, which can be extracted, but the alert doesn't", StorageSettings.EverStorableFixedSettings().filter.Allows(tree) && !missing.Any(def => def.category == ThingCategory.Plant));
        context.Check("the alert is up, with no such item on the map", NoStorageAlertNow().GetReport().active);

        var normal = NoStorageZone(context.Map, context.Cell(-6, -6), StorageSettingsPreset.DefaultStockpile);
        missing = NoStorageMissing(context.Map);
        context.Check("with a normal stockpile, steel isn't missing and chunks are", !missing.Contains(ThingDefOf.Steel) && missing.Contains(chunk));
        var alert = NoStorageAlertNow();
        var active = alert.GetReport().active;
        var explanation = alert.GetExplanation().Resolve();
        var chunks = ThingCategoryDefOf.Chunks.label;
        context.Check($"the alert names the whole category ({chunks}), not each chunk: {explanation}", active && explanation.Contains($"- {chunks} (", StringComparison.OrdinalIgnoreCase) && !explanation.Contains(chunk.label, StringComparison.OrdinalIgnoreCase));

        var dumping = NoStorageZone(context.Map, context.Cell(-6, -4), StorageSettingsPreset.DumpingStockpile);
        context.Check("with a dumping stockpile too, chunks aren't missing", !NoStorageMissing(context.Map).Contains(chunk));

        normal.settings.filter.SetAllow(ThingDefOf.Steel, false);
        context.Check("steel is once the stockpile stops taking it", NoStorageMissing(context.Map).Contains(ThingDefOf.Steel));
        dumping.settings.filter.SetAllowAll(StorageSettings.EverStorableFixedSettings().filter);
        missing = NoStorageMissing(context.Map);
        context.Check($"with a stockpile for everything, nothing is missing ({string.Join(", ", missing.Take(5))})", missing.Count == 0);
        context.Check("and the alert is down", !NoStorageAlertNow().GetReport().active);
        normal.Delete();
        dumping.Delete();
        return Task.CompletedTask;
    }

    private static async Task NoStorageForItemsOff(
        ScenarioContext context
    )
    {
        NoStorageReady(context);
        context.Check("with the setting on, the alert is up", NoStorageAlertNow().GetReport().active);
        await WithSetting("NoStorageAlert", "false", () =>
        {
            context.Check("with it off, it's down", !NoStorageAlertNow().GetReport().active);
            return Task.CompletedTask;
        });
    }

    // What's unticked in the window no longer counts, until it's ticked again
    private static Task NoStorageUnticked(
        ScenarioContext context
    )
    {
        NoStorageReady(context);
        var saved = TweaksMod.Settings.NoStorageNeeded.ToList();
        var steelOnly = NoStorageZone(context.Map, context.Cell(-6, -6), StorageSettingsPreset.DumpingStockpile);
        steelOnly.settings.filter.SetAllowAll(StorageSettings.EverStorableFixedSettings().filter);
        steelOnly.settings.filter.SetAllow(ThingDefOf.Steel, false);
        try
        {
            TweaksMod.Settings.NoStorageNeeded.Clear();
            var alert = NoStorageAlertNow();
            var active = alert.GetReport().active;
            context.Check($"only steel is missing, and the label says so: {alert.GetLabel()}", active && alert.GetLabel().Contains(ThingDefOf.Steel.label));

            NoStorageDialog(alert).Want(ThingDefOf.Steel, false);
            Find.WindowStack.TryRemove(typeof(Dialog_ItemsWithNoStorage), false);
            context.Check("once steel is unticked, the same alert goes down at once", !alert.GetReport().active);

            // The alert can't be clicked while it's down; it opens the window for what's missing, unticked included
            NoStorageDialog(alert).Want(ThingDefOf.Steel, true);
            Find.WindowStack.TryRemove(typeof(Dialog_ItemsWithNoStorage), false);
            context.Check("ticked again, it's back", alert.GetReport().active);
        }
        finally
        {
            Find.WindowStack.TryRemove(typeof(Dialog_ItemsWithNoStorage), false);
            TweaksMod.Settings.NoStorageNeeded.Clear();
            TweaksMod.Settings.NoStorageNeeded.UnionWith(saved);
            TweaksMod.Settings.Write();
            steelOnly.Delete();
        }

        return Task.CompletedTask;
    }

    private static Task LevelsNoStorageForItems(
        ScenarioContext context
    )
    {
        NoStorageReady(context);
        using var level = new UpperLevel(context);
        if (level.Map == null)
            return Task.CompletedTask;

        var dumping = NoStorageZone(context.Map, context.Cell(-6, -6), StorageSettingsPreset.DumpingStockpile);
        NoStorageZone(level.Map, context.Cell(10, 10), StorageSettingsPreset.DefaultStockpile);
        foreach (var map in new[] { context.Map, level.Map })
        {
            var missing = NoStorageMissing(map);
            context.Check($"from {map}, chunks go to the ground and steel upstairs", !missing.Contains(NoStorageChunk) && !missing.Contains(ThingDefOf.Steel));
        }

        dumping.settings.filter.SetAllowAll(StorageSettings.EverStorableFixedSettings().filter);
        context.Check("a stockpile for everything on the ground does for both levels", !NoStorageAlertNow().GetReport().active);
        dumping.Delete();
        context.Check("without it, the alert is up", NoStorageAlertNow().GetReport().active);
        return Task.CompletedTask;
    }

    // Leaves the window up for a few frames, so anything it throws while drawing is logged and fails the check
    private static async Task NoStorageDialogDraws(
        ScenarioContext context
    )
    {
        NoStorageReady(context);
        var normal = NoStorageZone(context.Map, context.Cell(-6, -6), StorageSettingsPreset.DefaultStockpile);
        var dialog = NoStorageDialog(NoStorageAlertNow());
        try
        {
            await context.Step(60);
            context.Check("the window is still open after drawing", Find.WindowStack.IsOpen(dialog));
        }
        finally
        {
            Find.WindowStack.TryRemove(dialog, false);
            normal.Delete();
        }
    }

    private static ThingDef NoStorageChunk => DefDatabase<ThingDef>.GetNamed("ChunkGranite");

    // Somebody to haul on a home map with no storage of its own
    private static void NoStorageReady(
        ScenarioContext context
    )
    {
        context.Colonist(2, 2);
        context.Check("the test map is a player home", context.Map.IsPlayerHome);
        var storage = context.Map.haulDestinationManager.AllHaulDestinationsListForReading.Count;
        context.Check($"the test map starts with no storage ({storage})", storage == 0);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Alert_ItemsWithNoStorage NoStorageAlertNow() => new();

    private static List<ThingDef> NoStorageMissing(
        Map map
    ) => Alert_ItemsWithNoStorage.Missing(map);

    private static Dialog_ItemsWithNoStorage NoStorageDialog(
        Alert_ItemsWithNoStorage alert
    )
    {
        alert.OnClick();
        return Find.WindowStack.WindowOfType<Dialog_ItemsWithNoStorage>() ?? throw new InvalidOperationException("Clicking the alert opened no window");
    }

    private static Zone_Stockpile NoStorageZone(
        Map map,
        IntVec3 cell,
        StorageSettingsPreset preset
    )
    {
        var zone = new Zone_Stockpile(preset, map.zoneManager);
        map.zoneManager.RegisterZone(zone);
        zone.AddCell(cell);
        return zone;
    }
}
