using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Defaults.StockpileZones;
using Defaults.StockpileZones.Buildings;
using Ordo.AllowedThings;
using Ordo.AllowedThings.Compat;
using RimWorld;
using Verse;
using Settings = Defaults.Settings;

namespace Ordo.BridgeTools.Scenarios;

// Allowed Things' line about what 1trickPwnyta's Defaults gives new storage. Each scenario puts the defaults it changes back.
public static class ColonyRulesFiltersDefaultsScenarios
{
    private const string DefaultsId = "defaults.1trickPwnyta";

    public static readonly List<Scenario> All = new()
    {
        new("defaults_stockpile", "defaults filters", Stockpile, requiresMod: DefaultsId),
        new("defaults_new_kind", "defaults filters", NewKind, requiresMod: DefaultsId),
        new("defaults_shelf", "defaults filters", Shelf, requiresMod: DefaultsId),
        new("defaults_storage_draws", "defaults ui filters", Draws, requiresMod: DefaultsId, needsWindow: true)
    };

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static List<ZoneType> Kinds() => Settings.Get<List<ZoneType>>(Settings.STOCKPILE_ZONES);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static ZoneType ShelfDefault() => Settings.Get<Dictionary<ThingDef, ZoneType_Building>>(Settings.BUILDING_STORAGE)[ThingDefOf.Shelf];

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task WithDefaults(
        Func<Task> run
    )
    {
        var kinds = Kinds().ToList();
        var kept = kinds.Append(ShelfDefault()).Select(kind =>
        {
            var filter = new ThingFilter();
            filter.CopyAllowancesFrom(kind.filter);
            return (Kind: kind, Filter: filter, kind.priority);
        }).ToList();
        try
        {
            await run();
        }
        finally
        {
            Kinds().Clear();
            Kinds().AddRange(kinds);
            foreach (var (kind, filter, priority) in kept)
            {
                kind.filter.CopyAllowancesFrom(filter);
                kind.priority = priority;
            }

            Defaults.DefaultsMod.SaveSettings();
        }
    }

    private static Task Stockpile(
        ScenarioContext context
    ) => WithDefaults(() =>
    {
        var zone = Stage.Stockpile(context.Map, context.Cell(0, 0));
        var storage = StorageDefaults.Of(zone.settings, null, zone);
        var model = FilterModel.For(zone.settings);
        context.Check($"it goes with the kind it was made as: {storage?.Own.Label}, of {storage?.Defaults.Count}", storage?.Defaults.Count >= 2);
        StorageDefaults.Update(storage, storage.Own, model);
        context.Check("made the default, it's the same", StorageDefaults.Compare(storage, storage.Own, model).None);

        zone.settings.filter.SetAllow(ThingDefOf.Steel, !zone.settings.filter.Allows(ThingDefOf.Steel));
        zone.settings.Priority = StoragePriority.Critical;
        var change = StorageDefaults.Compare(storage, storage.Own, model);
        context.Check($"an item and the priority differ: {change.Describe(false)}",
            !change.None && change.Describe(false).Contains(ThingDefOf.Steel.label, StringComparison.OrdinalIgnoreCase) && change.Describe(false).Contains('\n'));

        var steel = zone.settings.filter.Allows(ThingDefOf.Steel);
        StorageDefaults.Reset(storage, storage.Own, model);
        context.Check("reset, the storage is as the default", StorageDefaults.Compare(storage, storage.Own, model).None && zone.settings.filter.Allows(ThingDefOf.Steel) != steel);

        zone.settings.filter.SetAllow(ThingDefOf.Steel, steel);
        var other = storage.Defaults[1];
        var ownAllows = storage.Own.Filter.Allows(ThingDefOf.Steel);
        StorageDefaults.Update(storage, other, model);
        context.Check($"another kind can be updated instead: {other.Label}",
            StorageDefaults.Compare(storage, other, model).None && storage.Own.Filter.Allows(ThingDefOf.Steel) == ownAllows);
        return Task.CompletedTask;
    });

    private static Task NewKind(
        ScenarioContext context
    ) => WithDefaults(() =>
    {
        var zone = Stage.Stockpile(context.Map, context.Cell(0, 0));
        zone.settings.filter.SetDisallowAll();
        zone.settings.filter.SetAllow(ThingDefOf.Steel, true);
        zone.settings.Priority = StoragePriority.Important;
        var storage = StorageDefaults.Of(zone.settings, null, zone);
        var before = storage.Defaults.Count;
        var window = new Dialog_NameStockpileKind(storage);
        context.Check("a name in use isn't taken", !window.NameIsValid(storage.Own.Label).Accepted);
        context.Check("a new one is", window.NameIsValid("Steel only (test)").Accepted);
        StorageDefaults.SaveNew(storage, "Steel only (test)");

        storage = StorageDefaults.Of(zone.settings, null, zone);
        var made = storage.Defaults.FirstOrDefault(kind => kind.Label == "Steel only (test)");
        context.Check($"there's one kind more: {storage.Defaults.Count}", storage.Defaults.Count == before + 1 && made != null);
        context.Check("as the stockpile", made != null && StorageDefaults.Compare(storage, made, FilterModel.For(zone.settings)).None);
        return Task.CompletedTask;
    });

    private static Task Shelf(
        ScenarioContext context
    ) => WithDefaults(() =>
    {
        var shelf = (Building_Storage)context.Build(ThingDefOf.Shelf, 0, 0);
        Stage.Select(shelf);
        var settings = shelf.GetStoreSettings();
        var storage = StorageDefaults.SelectedWith(settings.filter);
        context.Check($"the selected shelf has a default: {storage?.Own.Label}", storage is { Defaults.Count: 1, Zone: null });
        context.Check("a filter that isn't the selection's has none", StorageDefaults.SelectedWith(new ThingFilter()) == null);

        var model = FilterModel.For(settings);
        settings.filter.SetAllow(ThingDefOf.Steel, !settings.filter.Allows(ThingDefOf.Steel));
        StorageDefaults.Update(storage, storage.Own, model);
        var another = (Building_Storage)context.Build(ThingDefOf.Shelf, 3, 0);
        context.Check("a new shelf is as the first",
            another.GetStoreSettings().filter.Allows(ThingDefOf.Steel) == settings.filter.Allows(ThingDefOf.Steel) && another.GetStoreSettings().Priority == settings.Priority);

        var was = AllowedThingsMod.Settings.storageDefaults;
        AllowedThingsMod.Settings.storageDefaults = false;
        var off = StorageDefaults.SelectedWith(settings.filter);
        AllowedThingsMod.Settings.storageDefaults = was;
        context.Check("nothing with the setting off", off == null);
        return Task.CompletedTask;
    });

    private static Task Draws(
        ScenarioContext context
    ) => WithDefaults(async () =>
    {
        var errors = ScenarioRunner.LoggedErrorCount();
        var zone = Stage.Stockpile(context.Map, context.Cell(0, 0));
        var storage = StorageDefaults.Of(zone.settings, null, zone);
        StorageDefaults.Update(storage, storage.Own, FilterModel.For(zone.settings));
        zone.settings.filter.SetAllow(ThingDefOf.Steel, !zone.settings.filter.Allows(ThingDefOf.Steel));
        try
        {
            Find.Selector.ClearSelection();
            Find.Selector.Select(zone);
            Find.MainTabsRoot.SetCurrentTab(MainButtonDefOf.Inspect, false);
            InspectPaneUtility.OpenTab(typeof(ITab_Storage));
            await context.Frames(40);
            await context.Screenshot("allowedthings_default_differs");
            FilterMenu.OpenKinds(StorageDefaults.Of(zone.settings, null, zone), FilterModel.For(zone.settings));
            await context.Frames(5);
            await context.Screenshot("allowedthings_default_kinds");
            context.Check("the tab and the menu drew", ScenarioRunner.LoggedErrorCount() == errors);
        }
        finally
        {
            Find.WindowStack.TryRemove(typeof(FloatMenu), false);
            Find.Selector.ClearSelection();
        }
    });
}
