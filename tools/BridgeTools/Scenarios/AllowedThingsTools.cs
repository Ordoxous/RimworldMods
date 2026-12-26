using System;
using System.Linq;
using System.Threading;
using HarmonyLib;
using RimBridgeServer.Sdk;
using RimWorld;
using Verse;

namespace Ordo.BridgeTools.Scenarios;

public sealed class AllowedThingsTools
{
    [Tool("ordo/stage_allowedthings", Description = "Open a screen that shows the Allowed Things filter panel, to look at. screen: storage (a stockpile that holds hay but forbids it), menu, presets, item or preset-name (its menus, an item's right-click menu and the window that names a preset), follow (a stockpile that differs from the preset it follows, which stays in the profile's config as \"Freezer\"), overview (that, a second stockpile and linked shelves, in the window of all storage), pen (a fenced pen with animals), stairs (MultiFloors), splitter (VFE Factory conveyor), apparel, food or reading (policy windows), output (Better Workbench Management's output filter), defaults-storage or defaults-bill (Defaults; also work at the main menu), or asgs (Adaptive Storage Global Settings; also at the main menu). Closes the windows and clears the site of the last one. Don't save afterwards.")]
    public static object StageAllowedThings(
        IRimBridgeContext bridge,
        CancellationToken cancellationToken,
        string screen = "storage"
    )
    {
        foreach (var open in Find.WindowStack.Windows.Where(open => open.layer == WindowLayer.Dialog).ToList())
            open.Close(false);

        switch (screen)
        {
            case "defaults-storage":
                var categories = AccessTools.TypeByName("Defaults.Defs.DefaultSettingsCategoryDef");
                var opened = Open("Defaults.StockpileZones.Dialog_StockpileZones", GenDefDatabase.GetDef(categories, "Storage"));
                var worker = AccessTools.Property(categories, "Worker").GetValue(GenDefDatabase.GetDef(categories, "Storage"));
                AccessTools.Field(AccessTools.TypeByName("Defaults.StockpileZones.Dialog_StockpileZones"), "selectedZoneType").SetValue(null, AccessTools.Property(worker.GetType(), "DefaultStockpileZone").GetValue(worker));
                return opened;
            case "defaults-bill":
                var template = Activator.CreateInstance(AccessTools.TypeByName("Defaults.WorkbenchBills.BillTemplate"), DefDatabase<RecipeDef>.GetNamed("CookMealSimple"));
                return Open("Defaults.WorkbenchBills.Dialog_Bill", template);
            case "asgs":
                return Open("AdaptiveStorageGlobalSettings.Dialog_GlobalBuildingSettings");
        }

        if (Find.CurrentMap == null)
            return new { success = false, message = "No map is loaded" };
        switch (screen)
        {
            case "apparel":
                return Open(new Dialog_ManageApparelPolicies(Current.Game.outfitDatabase.AllOutfits.First()));
            case "food":
                return Open(new Dialog_ManageFoodPolicies(Current.Game.foodRestrictionDatabase.AllFoodRestrictions.First()));
            case "reading":
                return Open(new Dialog_ManageReadingPolicies(Current.Game.readingPolicyDatabase.AllReadingPolicies.First()));
        }

        var map = Find.CurrentMap;
        Find.Selector.ClearSelection();
        // The clearing leaves zones, and a second stockpile on the same cells logs errors
        foreach (var zone in map.zoneManager.AllZones.ToList())
            zone.Delete();
        StageSites.ClearOfVisitors(map);
        var sites = StageSites.FindAndClear(map);
        if (sites.Count == 0)
            return new { success = false, message = $"No clear {StageSites.Radius * 2}-cell site" };
        var stage = new ScenarioContext(bridge, map, sites[0], cancellationToken);
        switch (screen)
        {
            case "storage":
                return ShowTab(Stockpile(stage), typeof(ITab_Storage));
            case "menu":
            case "presets":
            case "item":
            case "preset-name":
                var zone = Stockpile(stage);
                ShowTab(zone, typeof(ITab_Storage));
                return OpenMenu(zone, screen);
            case "overview":
            case "follow":
                return Overview(stage, screen == "follow");
            case "pen":
                return ShowTab(Pen(stage), typeof(ITab_PenAnimals));
            case "stairs":
                return ShowTab(stage.Build(ThingDef.Named("MF_HandrailStairsSUpA"), 0, 0), AccessTools.TypeByName("MultiFloors.ITab_StairTransferSetting"));
            case "splitter":
                // Its tab shows only on a conveyor that splits
                var conveyor = ThingDef.Named("VFEFactory_Conveyor");
                var splitter = stage.Build(conveyor, 0, 0);
                foreach (var direction in new[] { Rot4.North, Rot4.East, Rot4.West })
                    GenSpawn.Spawn(ThingMaker.MakeThing(conveyor), splitter.Position + direction.FacingCell, map, direction).SetFaction(Faction.OfPlayer);
                return ShowTab(splitter, AccessTools.TypeByName("VanillaFurnitureExpandedFactory.ITab_SplitterFilter"));
            case "output":
                var bench = (Building_WorkTable)stage.Build(ThingDef.Named("HandTailoringBench"), 0, 0);
                var bill = (Bill_Production)DefDatabase<RecipeDef>.GetNamed("Make_Apparel_Parka").MakeNewBill();
                bench.BillStack.AddBill(bill);
                var main = AccessTools.Property(AccessTools.TypeByName("ImprovedWorkbenches.Main"), "Instance").GetValue(null);
                var storage = AccessTools.Method(main.GetType(), "GetExtendedBillDataStorage").Invoke(main, null);
                var data = AccessTools.Method(storage.GetType(), "GetOrCreateExtendedDataFor").Invoke(storage, [bill]);
                return Open("ImprovedWorkbenches.Dialog_ThingFilter", data, new Dialog_BillConfig(bill, bench.Position));
            default:
                return new { success = false, message = $"No screen \"{screen}\"" };
        }
    }

    private static Zone_Stockpile Stockpile(
        ScenarioContext stage
    )
    {
        var zone = new Zone_Stockpile(StorageSettingsPreset.DefaultStockpile, stage.Map.zoneManager);
        stage.Map.zoneManager.RegisterZone(zone);
        foreach (var cell in CellRect.CenteredOn(stage.Cell(0, 0), 2))
            zone.AddCell(cell);
        var x = -2;
        foreach (var def in new[] { ThingDefOf.MealSimple, ThingDefOf.Hay, ThingDefOf.Steel })
        {
            var stack = ThingMaker.MakeThing(def);
            stack.stackCount = Math.Min(8, def.stackLimit);
            GenSpawn.Spawn(stack, stage.Cell(x++, 0), stage.Map);
        }

        // So one is marked as stored but not allowed
        zone.settings.filter.SetAllow(ThingDefOf.Hay, false);

        return zone;
    }

    private static object Overview(
        ScenarioContext stage,
        bool justOne
    )
    {
        var zone = Stockpile(stage);
        var preset = Ordo.AllowedThings.Presets.Save("Freezer", Ordo.AllowedThings.FilterSnapshot.Of(Ordo.AllowedThings.FilterModel.For(zone.settings)));
        Ordo.AllowedThings.Following.Follow(zone.settings, preset);
        zone.settings.filter.SetAllow(ThingDefOf.Steel, false);
        var shown = ShowTab(zone, typeof(ITab_Storage));
        if (justOne)
            return shown;

        var second = new Zone_Stockpile(StorageSettingsPreset.DumpingStockpile, stage.Map.zoneManager);
        stage.Map.zoneManager.RegisterZone(second);
        for (var x = -2; x <= 2; x++)
            second.AddCell(stage.Cell(x, 5));
        var third = new Zone_Stockpile(StorageSettingsPreset.DefaultStockpile, stage.Map.zoneManager);
        stage.Map.zoneManager.RegisterZone(third);
        third.AddCell(stage.Cell(-2, 7));
        Ordo.AllowedThings.Following.Follow(third.settings, preset);
        third.settings.Priority = StoragePriority.Important;
        var group = stage.Map.storageGroups.NewGroup();
        foreach (var x in new[] { -2, 1 })
        {
            var shelf = (Building_Storage)stage.Build(ThingDef.Named("Shelf"), x, -5);
            if (group.MemberCount == 0)
                group.InitFrom(shelf);
            shelf.SetStorageGroup(group);
        }

        Ordo.AllowedThings.Dialog_StorageOverview.Open();
        return new { success = true };
    }

    private static Thing Pen(
        ScenarioContext stage
    )
    {
        foreach (var cell in CellRect.CenteredOn(stage.Cell(0, 0), 5).EdgeCells)
            GenSpawn.Spawn(ThingMaker.MakeThing(ThingDef.Named("Fence"), ThingDefOf.WoodLog), cell, stage.Map).SetFaction(Faction.OfPlayer);
        var marker = stage.Build(ThingDef.Named("PenMarker"), 0, 0);
        var x = -3;
        foreach (var kind in new[] { "Cow", "Cow", "Chicken", "Chicken", "Chicken" })
            GenSpawn.Spawn(PawnGenerator.GeneratePawn(PawnKindDef.Named(kind), Faction.OfPlayer), stage.Cell(x++, 2), stage.Map);
        return marker;
    }

    // They stay open, as nobody's mouse is near them
    private static object OpenMenu(
        Zone_Stockpile zone,
        string menu
    )
    {
        var model = new Ordo.AllowedThings.FilterModel(new Ordo.AllowedThings.FilterContext
        {
            Filter = zone.settings.filter,
            Parent = zone.GetParentStoreSettings().filter,
            State = new ThingFilterUI.UIState(),
            HitPoints = true,
            Quality = true
        });
        model.Refresh();
        if (menu == "preset-name")
            return Open(Ordo.AllowedThings.FilterMenu.NameNew(model));
        if (menu == "item")
            Ordo.AllowedThings.FilterMenu.OpenFor(model, ThingDefOf.Hay);
        else if (menu == "menu")
            Ordo.AllowedThings.FilterMenu.Open(model, typeof(ITab_Storage).FullName);
        else
            Ordo.AllowedThings.FilterMenu.OpenPresets(model);
        Find.WindowStack.WindowOfType<FloatMenu>().vanishIfMouseDistant = false;
        return new { success = true };
    }

    private static object ShowTab(
        ISelectable target,
        Type tab
    )
    {
        Find.Selector.ClearSelection();
        Find.Selector.Select(target, false, false);
        Find.MainTabsRoot.SetCurrentTab(MainButtonDefOf.Inspect, false);
        var opened = InspectPaneUtility.OpenTab(tab);
        return new { success = opened != null, tab = tab.FullName, size = opened?.size.ToString() };
    }

    private static object Open(
        string type,
        params object[] args
    )
    {
        return AccessTools.TypeByName(type) is { } found
            ? Open((Window)Activator.CreateInstance(found, args))
            : new { success = false, message = $"{type} isn't loaded" };
    }

    private static object Open(
        Window window
    )
    {
        Find.WindowStack.Add(window);
        return new { success = true, window = window.GetType().FullName, size = window.InitialSize.ToString() };
    }
}
