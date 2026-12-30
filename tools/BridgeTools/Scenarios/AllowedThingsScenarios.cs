using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using HarmonyLib;
using Ordo.AllowedThings;
using RimWorld;
using UnityEngine;
using Verse;
using Rules = Ordo.AllowedThings.ConditionRules;

namespace Ordo.BridgeTools.Scenarios;

// How the panel looks is checked by eye in a windowed profile; these check what it lists and what its buttons change.
public static class AllowedThingsScenarios
{
    // Suites: "setup" for the patch and defs, "items" for the item list, "conditions" for the toggles, "stock" for the counts,
    // "history" for undo, "presets" for those and the clipboard, "following" for storages that follow a preset, "overview" for the window of all storage,
    // "stored" for what a stockpile no longer allows, "resize" for the tabs, "autoarm" for its weapons in apparel policies,
    // "mods" for the others that use the panel, "levels" for MultiFloors
    public static readonly List<Scenario> All = new()
    {
        new("setup_patch_and_groups", "setup", PatchAndGroups),
        new("items_match_the_original", "items", ItemsMatchOriginal),
        new("items_bulk_edit_notifies_once", "items", BulkEditNotifiesOnce),
        new("items_category_leaves_conditions", "items conditions", CategoryLeavesConditions),
        new("items_search_by_category", "items", SearchByCategory),
        new("items_allow_only", "items", AllowOnly),
        new("items_in_stock", "items stock", InStock),
        new("conditions_apparel_and_weapons_as_one", "conditions", ApparelAndWeaponsAsOne),
        new("conditions_fresh_off_hides_food", "conditions", FreshOffHidesFood),
        new("conditions_all_states_off_hides_corpses", "conditions", AllStatesOffHidesCorpses),
        new("conditions_quality_or_none", "conditions", QualityOrNone),
        new("conditions_quality_saved_apart", "conditions", QualitySavedApart),
        new("stock_counts_the_map", "stock", StockCountsTheMap),
        new("history_undo_and_redo", "history", UndoAndRedo),
        new("history_a_drag_is_one_step", "history", DragIsOneStep),
        new("presets_paste_between_screens", "presets", PasteBetweenScreens),
        new("presets_file", "presets", PresetsFile),
        new("presets_items_added_later", "presets", ItemsAddedLater),
        new("presets_preview", "presets", PresetPreview),
        new("following_changes_with_the_preset", "following presets", FollowersChange),
        new("following_saved_and_copied", "following", FollowingSavedAndCopied),
        new("overview_rows", "overview", OverviewRows),
        new("overview_without_storage", "overview", WithoutStorage),
        new("stored_not_allowed_any_more", "stored", StoredNotAllowed),
        new("resize_sizes_stay_in_bounds", "resize", SizesStayInBounds),
        new("resize_not_with_the_original_panel", "resize", NotWithOriginalPanel),
        new("autoarm_weapons_in_apparel_policies", "autoarm", WeaponsInApparelPolicies, requiresMod: "Snues.AutoArm"),
        new("autoarm_weapons_only_when_it_lists_them", "autoarm", WeaponsOnlyWhenListed, requiresMod: "Snues.AutoArm"),
        new("mods_no_game_loaded", "mods", NoGameLoaded),
        new("mods_item_row_patches_kept", "mods", ItemRowPatchesKept, requiresMod: "Dubwise.DubsMintMenus,VanillaExpanded.Ranching"),
        new("mods_storage_tabs_resize", "mods resize", ModStorageTabsResize, requiresMod: "telardo.MultiFloors,VanillaExpanded.VFEFactory"),
        new("mods_workbench_output_filter", "mods", WorkbenchOutputFilter, requiresMod: "falconne.BWM"),
        new("mods_spoil_time_slider", "mods conditions", SpoilTimeSlider, requiresMod: "SimplePhysics.PerishableSpoilTimeFilter"),
        new("levels_stock_counts_other_levels", "levels stock", StockCountsOtherLevels, requiresMod: "telardo.MultiFloors")
    };

    private static ThingFilter Storable => StorageSettings.EverStorableFixedSettings().filter;

    private static FilterModel Model(
        ThingFilter filter
    )
    {
        var model = new FilterModel(new FilterContext { Filter = filter, Parent = Storable, State = new ThingFilterUI.UIState() });
        model.Refresh();
        return model;
    }

    private static ThingFilter Everything()
    {
        var filter = new ThingFilter();
        filter.SetAllowAll(Storable);
        return filter;
    }

    private static SpecialThingFilterDef Toggle(
        string defName
    ) => DefDatabase<SpecialThingFilterDef>.GetNamed(defName);

    private static ThingDef HumanCorpse => ThingDefOf.Human.race.corpseDef;

    private static Task PatchAndGroups(
        ScenarioContext context
    )
    {
        var target = AccessTools.Method(typeof(ThingFilterUI), nameof(ThingFilterUI.DoThingFilterConfigWindow));
        context.Check("the panel's prefix is on ThingFilterUI.DoThingFilterConfigWindow",
            Harmony.GetPatchInfo(target)?.Prefixes.Any(patch => patch.owner == "Ordo.AllowedThings") == true);
        context.Check($"no screen has failed: {string.Join(", ", Ordo.AllowedThings.Patches.Failed)}", Ordo.AllowedThings.Patches.Failed.Count == 0);

        var freshness = Rules.Groups.FirstOrDefault(group => group.defName == "Ordo_Condition_Freshness");
        context.Check("the freshness group holds fresh and rotten",
            freshness?.members.Count(member => member.Defs.Contains(Toggle("AllowFresh")) || member.Defs.Contains(Toggle("AllowRotten"))) == 2);
        context.Check("a preset's followers are saved and copied",
            new[] { nameof(StorageSettings.ExposeData), nameof(StorageSettings.CopyFrom) }.All(name =>
                Harmony.GetPatchInfo(AccessTools.Method(typeof(StorageSettings), name))?.Postfixes.Any(patch => patch.owner == "Ordo.AllowedThings") == true));
        return Task.CompletedTask;
    }

    // Against the original panel's own rule for which items it shows
    private static Task ItemsMatchOriginal(
        ScenarioContext context
    )
    {
        var filter = Everything();
        var listed = Model(filter).Root.All;
        var original = new Listing_TreeThingFilter(filter, Storable, null, null, null, new QuickSearchFilter());
        var expected = Storable.DisplayRootCategory.catDef.DescendantThingDefs.Where(def => original.Visible(def)).ToHashSet();
        context.Check($"lists the original's {expected.Count} items: {listed.Count}", expected.Count > 100 && listed.SetEquals(expected));
        return Task.CompletedTask;
    }

    private static Task BulkEditNotifiesOnce(
        ScenarioContext context
    )
    {
        var calls = 0;
        var filter = new ThingFilter(() => calls++);
        var model = Model(filter);
        var foods = model.Find(ThingCategoryDefOf.Foods);
        FilterEditor.SetCategory(model, foods, true, false);
        context.Check($"allowed all {foods.All.Count} foods", foods.All.Count > 5 && foods.All.All(filter.Allows));
        context.Check($"told the owner once: {calls}", calls == 1);

        FilterEditor.SetCategory(model, foods, true, false);
        context.Check($"and not at all when nothing changed: {calls}", calls == 1);
        filter.SetAllow(foods.All.First(), false);
        context.Check($"the filter's own changes still tell it: {calls}", calls == 2);
        return Task.CompletedTask;
    }

    private static Task CategoryLeavesConditions(
        ScenarioContext context
    )
    {
        var filter = Everything();
        var tainted = Toggle("AllowDeadmansApparel");
        var model = Model(filter);
        FilterEditor.SetCategory(model, model.Find(ThingCategoryDefOf.Apparel), false, false);
        context.Check("forbidding Apparel leaves tainted on", filter.Allows(tainted));
        context.Check("and forbids every apparel", !model.Find(ThingCategoryDefOf.Apparel).All.Any(filter.Allows));

        filter.SetAllow(tainted, false);
        FilterEditor.SetCategory(model, model.Root, true, false);
        context.Check("allowing everything leaves tainted off", !filter.Allows(tainted));
        return Task.CompletedTask;
    }

    private static Task SearchByCategory(
        ScenarioContext context
    )
    {
        var model = Model(Everything());
        var list = new ItemList();
        list.Update(model, model.Root, "", false);
        var all = list.Found.Count;
        var leathers = model.Find(ThingCategoryDefOf.Leathers);
        list.Update(model, model.Root, leathers.Label, false);
        context.Check($"searching {leathers.Label} finds its {leathers.Items.Count} items: {list.Found.Count} of {all}",
            leathers.Items.Count > 0 && leathers.Items.All(list.Found.Contains) && list.Found.Count < all);
        list.Update(model, model.Root, "steel", false);
        context.Check("searching steel finds steel", list.Found.Contains(ThingDefOf.Steel));
        list.Update(model, model.Root, "no such item", false);
        context.Check("a search with no match is empty", list.Empty);
        return Task.CompletedTask;
    }

    private static Task FreshOffHidesFood(
        ScenarioContext context
    )
    {
        var filter = Everything();
        var model = Model(filter);
        var meal = ThingDefOf.MealSimple;
        context.Check("a meal shows with fresh on", !model.Blocked(meal));

        filter.SetAllow(Toggle("AllowFresh"), false);
        model.MarkDirty();
        model.Refresh();
        context.Check("with fresh off, a meal is hidden", model.Blocked(meal));
        context.Check("steel, which has no freshness, isn't", !model.Blocked(ThingDefOf.Steel));
        context.Check("nor is a corpse, which can still be rotten", !model.Blocked(HumanCorpse));
        context.Check("the meal keeps its tick", filter.Allows(meal));
        context.Check($"the reason given is fresh: {model.BlockedBy()}", model.BlockedBy() == "fresh");

        filter.SetAllow(Toggle("AllowFresh"), true);
        model.MarkDirty();
        model.Refresh();
        context.Check("with fresh on again, it shows", !model.Blocked(meal));
        return Task.CompletedTask;
    }

    private static Task AllStatesOffHidesCorpses(
        ScenarioContext context
    )
    {
        var filter = Everything();
        foreach (var member in Rules.Groups.First(group => group.defName == "Ordo_Condition_Freshness").members)
        {
            foreach (var def in member.Defs)
                filter.SetAllow(def, false);
        }

        var model = Model(filter);
        context.Check("with every freshness off, corpses are hidden", model.Blocked(HumanCorpse));
        context.Check("steel isn't", !model.Blocked(ThingDefOf.Steel));

        var apparel = model.Find(ThingCategoryDefOf.Apparel).All.First(def => def.apparel.careIfWornByCorpse);
        filter.SetAllow(Toggle("AllowDeadmansApparel"), false);
        model.MarkDirty();
        model.Refresh();
        context.Check($"with only tainted off, {apparel.defName} shows", !model.Blocked(apparel));

        filter.SetAllow(ThingDefOf.Steel, false);
        FilterEditor.SetItems(filter, model.Root.All.Where(def => !model.Blocked(def)), false);
        model.MarkDirty();
        model.Refresh();
        context.Check("with only hidden items ticked, it says it accepts nothing", model.AcceptsNothing);
        return Task.CompletedTask;
    }

    // On the floor, where ResourceCounter doesn't look, and things it never counts
    private static Task StockCountsTheMap(
        ScenarioContext context
    )
    {
        StockCounter.Clear();
        var steel = StockCounter.Count(ThingDefOf.Steel, context.Map);
        var parkas = StockCounter.Count(ThingDefOf.Apparel_Parka, context.Map);

        var stack = ThingMaker.MakeThing(ThingDefOf.Steel);
        stack.stackCount = 40;
        GenSpawn.Spawn(stack, context.Cell(0, 0), context.Map);
        GenSpawn.Spawn(ThingMaker.MakeThing(ThingDefOf.Apparel_Parka, ThingDefOf.Cloth), context.Cell(1, 0), context.Map);
        StockCounter.Clear();
        context.Check("40 steel on the floor adds 40", StockCounter.Count(ThingDefOf.Steel, context.Map) == steel + 40);
        context.Check("a parka adds 1", StockCounter.Count(ThingDefOf.Apparel_Parka, context.Map) == parkas + 1);
        context.Check("no map means the current one", StockCounter.Count(ThingDefOf.Steel, null) == steel + 40);
        return Task.CompletedTask;
    }

    private static Task UndoAndRedo(
        ScenarioContext context
    )
    {
        var calls = 0;
        var filter = new ThingFilter(() => calls++);
        var model = Model(filter);
        var history = FilterHistory.For(filter);
        var foods = model.Find(ThingCategoryDefOf.Foods).All;
        filter.SetAllow(ThingDefOf.MealSimple, true);
        history.Record(() => FilterEditor.SetCategory(model, model.Find(ThingCategoryDefOf.Foods), true, false));
        history.Record(() => filter.AllowedHitPointsPercents = new FloatRange(0.5f, 1f));
        // By something other than the panel
        filter.SetAllow(ThingDefOf.Steel, true);

        calls = 0;
        history.Undo();
        context.Check("undoes the hit points first", filter.AllowedHitPointsPercents == FloatRange.ZeroToOne && foods.All(filter.Allows));
        history.Undo();
        context.Check("then the foods, but not the meal allowed before them", foods.Count(filter.Allows) == 1 && filter.Allows(ThingDefOf.MealSimple));
        context.Check("and leaves another change alone", filter.Allows(ThingDefOf.Steel));
        context.Check($"told the owner once for each: {calls}", calls == 2);
        context.Check("nothing is left to undo", history.NextUndo == null);

        history.Redo();
        context.Check("redo allows the foods again", foods.All(filter.Allows) && filter.AllowedHitPointsPercents == FloatRange.ZeroToOne);
        history.Record(() => filter.SetAllow(ThingDefOf.Steel, false));
        context.Check("a new change drops what could be redone", history.NextRedo == null && history.NextUndo != null);
        history.Record(() => { });
        history.Undo();
        context.Check("a click that changes nothing is no step", filter.Allows(ThingDefOf.Steel));
        return Task.CompletedTask;
    }

    // The events the panel gets while ticks are painted, or a slider dragged
    private static Task DragIsOneStep(
        ScenarioContext context
    )
    {
        var filter = Everything();
        var history = FilterHistory.For(filter);
        history.Watch(EventType.layout, false);
        history.Watch(EventType.mouseDown, true);
        filter.SetAllow(ThingDefOf.Steel, false);
        history.Watch(EventType.layout, true);
        history.Watch(EventType.repaint, true);
        filter.SetAllow(ThingDefOf.WoodLog, false);
        history.Watch(EventType.mouseUp, false);
        context.Check("no step until the button is up", history.NextUndo == null);
        history.Watch(EventType.layout, false);
        context.Check("then one", history.NextUndo != null);

        // The click on the undo button is watched too
        history.Watch(EventType.mouseDown, true);
        history.Watch(EventType.mouseUp, false);
        history.Undo();
        history.Watch(EventType.layout, false);
        context.Check("that undoes both", filter.Allows(ThingDefOf.Steel) && filter.Allows(ThingDefOf.WoodLog));
        context.Check("and is no step itself", history.NextUndo == null && history.NextRedo != null);
        return Task.CompletedTask;
    }

    private static Task PasteBetweenScreens(
        ScenarioContext context
    )
    {
        // As a bill that takes only food, with no quality slider
        var ingredients = new ThingFilter();
        ingredients.SetAllow(ThingCategoryDefOf.Foods, true);
        var billFilter = new ThingFilter();
        billFilter.SetAllow(ThingDefOf.MealSimple, true);
        billFilter.SetAllow(Toggle("AllowRotten"), false);
        billFilter.AllowedHitPointsPercents = new FloatRange(0.25f, 1f);
        billFilter.AllowedQualityLevels = new QualityRange(QualityCategory.Good, QualityCategory.Legendary);
        var bill = new FilterModel(new FilterContext { Filter = billFilter, Parent = ingredients, State = new ThingFilterUI.UIState(), HitPoints = true });
        bill.Refresh();

        var stockpile = Everything();
        var target = new FilterModel(new FilterContext
        {
            Filter = stockpile, Parent = Storable, State = new ThingFilterUI.UIState(), HitPoints = true, Quality = true
        });
        target.Refresh();
        var copied = FilterSnapshot.Of(bill);
        context.Check("fits a stockpile", copied.Fits(target));
        FilterMenu.Apply(target, copied);
        var foods = bill.Root.All;
        context.Check($"of {foods.Count} foods only the meal is allowed", foods.Count > 5 && foods.Where(stockpile.Allows).SequenceEqual(new[] { ThingDefOf.MealSimple }));
        context.Check("steel, which the bill doesn't list, stays", stockpile.Allows(ThingDefOf.Steel));
        context.Check("the rotten toggle comes along", !stockpile.Allows(Toggle("AllowRotten")));
        context.Check("so do the hit points", stockpile.AllowedHitPointsPercents == new FloatRange(0.25f, 1f));
        context.Check("but not the quality, which the bill doesn't show", stockpile.AllowedQualityLevels == QualityRange.All);

        FilterHistory.For(stockpile).Undo();
        context.Check("one undo takes it all back", target.Root.All.All(stockpile.Allows) && stockpile.Allows(Toggle("AllowRotten")) &&
                                                    stockpile.AllowedHitPointsPercents == FloatRange.ZeroToOne);

        var apparel = new ThingFilter();
        apparel.SetAllow(ThingCategoryDefOf.Apparel, true);
        var policy = new FilterModel(new FilterContext { Filter = new ThingFilter(), Parent = apparel, State = new ThingFilterUI.UIState() });
        context.Check("isn't offered where none of its items are listed", !copied.Fits(policy));
        return Task.CompletedTask;
    }

    // In a file of its own, not the player's
    private static Task PresetsFile(
        ScenarioContext context
    )
    {
        var path = Path.Combine(GenFilePaths.TempFolderPath, "AllowedThings_PresetsTest.xml");
        try
        {
            var filter = new ThingFilter();
            filter.SetAllow(ThingDefOf.Steel, true);
            filter.AllowedQualityLevels = new QualityRange(QualityCategory.Good, QualityCategory.Masterwork);
            var source = new FilterModel(new FilterContext { Filter = filter, Parent = Storable, State = new ThingFilterUI.UIState(), Quality = true });
            source.Refresh();
            Presets.Write(path, new List<FilterPreset> { new() { Name = "Steel & \"more\"", Snapshot = FilterSnapshot.Of(source) } });
            // An item of a mod that isn't loaded now
            File.WriteAllText(path, File.ReadAllText(path).Replace("<allowed>Steel</allowed>", "<allowed>MissingModItem,Steel</allowed>"));

            var read = Presets.Read(path);
            context.Check($"reads it back: {read.Count}, {read.FirstOrDefault()?.Name}", read.Count == 1 && read[0].Name == "Steel & \"more\"");
            if (read.Count == 0)
                return Task.CompletedTask;
            var stockpile = Everything();
            var target = new FilterModel(new FilterContext { Filter = stockpile, Parent = Storable, State = new ThingFilterUI.UIState(), Quality = true });
            target.Refresh();
            read[0].Snapshot.Apply(target);
            context.Check("leaves only steel allowed", target.Root.All.Where(stockpile.Allows).SequenceEqual(new[] { ThingDefOf.Steel }));
            context.Check("and the quality", stockpile.AllowedQualityLevels == filter.AllowedQualityLevels);
            Presets.Write(path, read);
            context.Check("keeps the name of a missing mod's item", File.ReadAllText(path).Contains("MissingModItem"));
            context.Check($"in {new FileInfo(path).Length / 1024} KB", new FileInfo(path).Length < 1024 * 1024);
            context.Check("no file is no presets", Presets.Read(path + ".none").Count == 0);
        }
        finally
        {
            File.Delete(path);
        }

        return Task.CompletedTask;
    }

    private static Task StoredNotAllowed(
        ScenarioContext context
    )
    {
        var zone = new Zone_Stockpile(StorageSettingsPreset.DefaultStockpile, context.Map.zoneManager);
        context.Map.zoneManager.RegisterZone(zone);
        try
        {
            zone.AddCell(context.Cell(0, 0));
            zone.AddCell(context.Cell(1, 0));
            var steel = ThingMaker.MakeThing(ThingDefOf.Steel);
            steel.stackCount = 30;
            GenSpawn.Spawn(steel, context.Cell(0, 0), context.Map);
            var meal = ThingMaker.MakeThing(ThingDefOf.MealSimple);
            GenSpawn.Spawn(meal, context.Cell(1, 0), context.Map);
            zone.settings.filter.SetAllowAll(Storable);

            Dictionary<ThingDef, int> Counts()
            {
                var counts = new Dictionary<ThingDef, int>();
                StoredHere.Count(zone.GetSlotGroup(), counts);
                return counts;
            }

            context.Check("nothing is marked while all of it is allowed", Counts().Count == 0);
            zone.settings.filter.SetAllow(ThingDefOf.Steel, false);
            context.Check("marks 30 steel once it's forbidden", Counts() is { Count: 1 } one && one.GetValueOrDefault(ThingDefOf.Steel) == 30);
            zone.settings.filter.SetAllow(Toggle("AllowFresh"), false);
            context.Check("and a meal that a condition rules out", Counts() is { Count: 2 } two && two.GetValueOrDefault(ThingDefOf.MealSimple) == 1);

            Find.Selector.ClearSelection();
            context.Check("no storage selected, none found", StoredHere.SelectedWith(zone.settings.filter) == null);
            Find.Selector.Select(zone, false, false);
            context.Check("finds the selected stockpile by its filter", StoredHere.SelectedWith(zone.settings.filter) == zone.GetSlotGroup());
            context.Check("but not for another filter", StoredHere.SelectedWith(Everything()) == null);

            // The panel goes from one storage to another: nothing of the first may stay
            var stored = new StoredHere();
            stored.Update(zone.settings.filter, FilterModel.For(zone.settings).Counted);
            context.Check("the panel marks both", stored.NotAllowed.Count == 2 && stored.Settings == zone.settings);
            Find.Selector.ClearSelection();
            var next = new StorageSettings();
            stored.Update(next.filter, FilterModel.For(next).Counted);
            context.Check("and nothing right after going to another storage", stored.NotAllowed.Count == 0 && stored.Settings == null);
        }
        finally
        {
            Find.Selector.ClearSelection();
            zone.Delete();
        }

        return Task.CompletedTask;
    }

    private static Task SizesStayInBounds(
        ScenarioContext context
    )
    {
        context.Check($"all four tabs were patched: {string.Join(", ", TabResizer.Resizable.Select(type => type.Name))}", TabResizer.Resizable.Count == 4);
        context.Check("storage opens 640 wide", TabResizer.DefaultSize(new ITab_Storage()) == new UnityEngine.Vector2(640f, 480f));
        context.Check("a pen opens at its own size", TabResizer.DefaultSize(new ITab_PenAnimals()) == TabResizer.VanillaSize);

        var room = new UnityEngine.Vector2(1280f, 500f);
        CheckFit(context, "a size that fits is kept", new(700f, 450f), room, new(700f, 450f));
        CheckFit(context, "too small", new(10f, 10f), room, new(300f, 320f));
        CheckFit(context, "too large", new(9000f, 9000f), room, room);
        CheckFit(context, "no room at all", new(640f, 480f), UnityEngine.Vector2.zero, new(300f, 320f));
        return Task.CompletedTask;
    }

    private static void CheckFit(
        ScenarioContext context,
        string name,
        UnityEngine.Vector2 size,
        UnityEngine.Vector2 room,
        UnityEngine.Vector2 expected
    ) => context.Check($"{name}: {size} in {room} gives {TabResizer.Fit(size, room)}", TabResizer.Fit(size, room) == expected);

    private static Task NotWithOriginalPanel(
        ScenarioContext context
    )
    {
        var tab = new ITab_Storage();
        var classic = AllowedThingsMod.Settings.classicScreens;
        var was = classic.Contains(TabResizer.ScreenOf(tab));
        try
        {
            classic.Remove(TabResizer.ScreenOf(tab));
            TabResizer.Prefix_SetSize(tab);
            context.Check($"resized with the new panel: {tab.size}", tab.size == TabResizer.SizeOf(tab));
            classic.Add(TabResizer.ScreenOf(tab));
            TabResizer.Prefix_SetSize(tab);
            context.Check($"back to its own size with the original: {tab.size}", tab.size == TabResizer.VanillaSize);
        }
        finally
        {
            if (!was)
                classic.Remove(TabResizer.ScreenOf(tab));
        }

        return Task.CompletedTask;
    }

    // As the apparel policy window calls the panel
    private static FilterModel ApparelPolicyModel(
        ThingFilter filter
    )
    {
        var model = new FilterModel(new FilterContext
        {
            Filter = filter,
            Parent = Dialog_ManageApparelPolicies.ApparelGlobalFilter,
            State = new ThingFilterUI.UIState(),
            Beside = new List<ThingCategoryDef> { ThingCategoryDefOf.Weapons }
        });
        model.Refresh();
        return model;
    }

    private static Task WeaponsInApparelPolicies(
        ScenarioContext context
    )
    {
        var filter = new ThingFilter();
        filter.SetAllowAll(Dialog_ManageApparelPolicies.ApparelGlobalFilter);
        var model = ApparelPolicyModel(filter);
        var weapons = model.Find(ThingCategoryDefOf.Weapons);
        var apparel = model.Find(ThingCategoryDefOf.Apparel);
        context.Check($"the trees are apparel, then weapons: {string.Join(", ", model.Root.Children.Select(child => child.Label))}",
            model.Root.Children.Count == 2 && model.Root.Children[0] == apparel && model.Root.Children[1] == weapons);

        // Auto Arm draws its category with no parent filter
        var original = new Listing_TreeThingFilter(filter, null, null, null, null, new QuickSearchFilter());
        var expected = ThingCategoryDefOf.Weapons.DescendantThingDefs.Where(def => original.Visible(def)).ToHashSet();
        context.Check($"lists Auto Arm's {expected.Count} weapons: {weapons?.All.Count}", expected.Count > 5 && weapons?.All.SetEquals(expected) == true);
        context.Check("no toggle that's only for weapons is offered",
            !model.Conditions.Any(condition => ThingCategoryDefOf.Weapons.ThisAndChildCategoryDefs.Contains(condition.parentCategory)));

        FilterEditor.SetCategory(model, weapons, true, false);
        model.MarkDirty();
        model.Refresh();
        context.Check($"ticking Weapons allows them all: {model.Summary}", expected.All(filter.Allows) && weapons.State == MultiCheckboxState.On);
        FilterEditor.SetCategory(model, apparel, false, false);
        context.Check("and forbidding Apparel leaves them", expected.All(filter.Allows) && !apparel.All.Except(expected).Any(filter.Allows));

        var list = new ItemList();
        list.Update(model, model.Root, expected.First().label, false);
        context.Check($"a search finds {expected.First().label}", list.Found.Contains(expected.First()));
        return Task.CompletedTask;
    }

    private static Task WeaponsOnlyWhenListed(
        ScenarioContext context
    )
    {
        var integration = AccessTools.TypeByName("AutoArm.UI.ApparelWeaponsIntegration");
        var settings = AccessTools.Field("AutoArm.AutoArmMod:settings").GetValue(null);
        var enabled = AccessTools.Field(settings.GetType(), "modEnabled");
        var was = enabled.GetValue(settings);
        var splits = ModsConfig.IsActive("Ordo.Tweaks") &&
                     (bool)AccessTools.PropertyGetter("Ordo.Tweaks.WeaponPolicies:Enabled").Invoke(null, null);
        context.Check("Auto Arm's state can be read", Ordo.AllowedThings.Compat.AutoArm.Supported);
        context.Check("no weapons outside the apparel policy window", !Listed(ThingCategoryDefOf.Apparel));
        AccessTools.Method(integration, "DoContentsRect_Prefix").Invoke(null, null);
        try
        {
            enabled.SetValue(settings, true);
            context.Check($"weapons in it, unless Tweaks splits the policies ({splits})", Listed(ThingCategoryDefOf.Apparel) == !splits);
            context.Check("not in a panel of something else", !Listed(ThingCategoryDefOf.Foods));
            enabled.SetValue(settings, false);
            context.Check("not with Auto Arm turned off in its settings", !Listed(ThingCategoryDefOf.Apparel));
        }
        finally
        {
            enabled.SetValue(settings, was);
            AccessTools.Method(integration, "DoContentsRect_Finalizer").Invoke(null, null);
        }

        return Task.CompletedTask;

        static bool Listed(
            ThingCategoryDef root
        ) => Ordo.AllowedThings.Compat.AutoArm.CategoriesBeside(root)?.Contains(ThingCategoryDefOf.Weapons) == true;
    }

    // Defaults and Adaptive Storage Global Settings show the panel from the main menu. All of this runs in one frame, so
    // nothing else sees the game gone.
    private static Task NoGameLoaded(
        ScenarioContext context
    )
    {
        var game = Current.Game;
        var state = Current.ProgramState;
        FilterModel withParent;
        FilterModel withoutParent;
        int stock;
        string screen;
        try
        {
            Current.Game = null;
            Current.ProgramState = ProgramState.Entry;
            withParent = Model(Everything());
            // As Adaptive Storage Global Settings calls it
            withoutParent = new FilterModel(new FilterContext { Filter = Everything(), State = new ThingFilterUI.UIState() });
            withoutParent.Refresh();
            FilterEditor.SetCategory(withoutParent, withoutParent.Find(ThingCategoryDefOf.Foods), false, false);
            stock = StockCounter.Count(ThingDefOf.Steel, null);
            screen = FilterContext.CurrentScreen();
        }
        finally
        {
            Current.ProgramState = state;
            Current.Game = game;
        }

        context.Check($"lists items with a parent filter: {withParent.Root.All.Count}", withParent.Root.All.Count > 100);
        context.Check($"and with none: {withoutParent.Root.All.Count}", withoutParent.Root.All.Count > 100);
        context.Check("and edits them", !withoutParent.Filter.Allows(ThingDefOf.MealSimple) && withoutParent.Filter.Allows(ThingDefOf.Steel));
        context.Check($"counts no stock: {stock}", stock == 0);
        context.Check($"names the screen: \"{screen}\"", screen != null);
        return Task.CompletedTask;
    }

    // The panel calls this method for each row in the list, so what they add to it shows there too
    private static Task ItemRowPatchesKept(
        ScenarioContext context
    )
    {
        var patches = Harmony.GetPatchInfo(AccessTools.Method(typeof(Listing_TreeThingFilter), nameof(Listing_TreeThingFilter.DoThingDef)));
        var from = patches?.Prefixes.Concat(patches.Postfixes).Select(patch => patch.PatchMethod.DeclaringType?.Assembly.GetName().Name).ToHashSet() ?? new HashSet<string>();
        context.Check($"Mint Menus and Vanilla Ranching patch the row: {string.Join(", ", from)}", from.Contains("DubsMintMenus") && from.Contains("VanillaRanchingExpanded"));
        context.Check("pens stay a list, for the animals under each kind",
            !FilterPanel.CanShowIcons(new FilterContext { Screen = typeof(ITab_PenAnimals).FullName }));
        context.Check("storage can show icons", FilterPanel.CanShowIcons(new FilterContext { Screen = typeof(ITab_Storage).FullName }));
        return Task.CompletedTask;
    }

    private static Task ModStorageTabsResize(
        ScenarioContext context
    )
    {
        foreach (var name in new[] { "MultiFloors.ITab_StairTransferSetting", "VanillaFurnitureExpandedFactory.ITab_SplitterFilter" })
        {
            var tab = (InspectTabBase)System.Activator.CreateInstance(AccessTools.TypeByName(name));
            context.Check($"{name} is resized, and opens as wide as storage", TabResizer.Resizes(tab) && TabResizer.DefaultSize(tab).x == 640f);
            context.Check($"{name} keeps a size of its own", TabResizer.ScreenOf(tab) == name);
        }

        return Task.CompletedTask;
    }

    private static Task WorkbenchOutputFilter(
        ScenarioContext context
    )
    {
        var dialog = AccessTools.TypeByName("ImprovedWorkbenches.Dialog_ThingFilter");
        var parent = (ThingFilter)AccessTools.Field(dialog, "baseFilter").GetValue(null);
        var filterContext = new FilterContext
        {
            Filter = new ThingFilter(),
            Parent = parent,
            HiddenFilters = (List<SpecialThingFilterDef>)AccessTools.Field(dialog, "specialThingDefs").GetValue(null),
            State = new ThingFilterUI.UIState()
        };
        var model = new FilterModel(filterContext);
        model.Refresh();
        context.Check($"lists items: {model.Root.All.Count}", model.Root.All.Count > 100);
        context.Check($"with no conditions, as it hides them all: {model.Conditions.Count}", model.Conditions.Count == 0);
        context.Check("and no bar for them", !FilterPanel.HasConditions(filterContext, model));
        context.Check($"an empty filter accepts nothing: {model.Summary}", model.Root.Allowed == 0);
        return Task.CompletedTask;
    }

    private static Task SpoilTimeSlider(
        ScenarioContext context
    )
    {
        var type = AccessTools.TypeByName("PerishableSpoilTimeFilter.MyWorldComponent");
        var component = Find.World.GetComponent(type);
        var filter = Everything();
        context.Check("a full range doesn't limit the filter", !Ordo.AllowedThings.Compat.SpoilTime.IsLimited(filter));
        var ranges = (System.Collections.IDictionary)AccessTools.Field(type, "filterSpoilTimes").GetValue(component);
        AccessTools.Field(ranges[filter].GetType(), "value").SetValue(ranges[filter], new IntRange(5, 30));
        context.Check("a narrower one does, so its slider shows", Ordo.AllowedThings.Compat.SpoilTime.IsLimited(filter));
        filter.SetAllow(ThingDefOf.Steel, true);
        FilterHistory.For(filter).Record(() => Ordo.AllowedThings.Compat.SpoilTime.Set(filter, new IntRange(10, 20)));
        context.Check("the range can be set", Ordo.AllowedThings.Compat.SpoilTime.Get(filter) == new IntRange(10, 20));
        FilterHistory.For(filter).Undo();
        context.Check("and undone", Ordo.AllowedThings.Compat.SpoilTime.Get(filter) == new IntRange(5, 30));
        ranges.Remove(filter);
        context.Check("its slider draws in a game", !Ordo.AllowedThings.Compat.SpoilTime.SliderThrows);

        var game = Current.Game;
        bool throws;
        try
        {
            Current.Game = null;
            throws = Ordo.AllowedThings.Compat.SpoilTime.SliderThrows;
        }
        finally
        {
            Current.Game = game;
        }

        context.Check("with no game, the plain hit points slider is used instead", throws);
        return Task.CompletedTask;
    }

    private static Task StockCountsOtherLevels(
        ScenarioContext context
    )
    {
        using var level = new UpperLevel(context);
        if (level.Map == null)
            return Task.CompletedTask;

        StockCounter.Clear();
        var before = StockCounter.Count(ThingDefOf.Steel, context.Map);
        var steel = ThingMaker.MakeThing(ThingDefOf.Steel);
        steel.stackCount = 30;
        GenSpawn.Spawn(steel, context.Cell(10, 10), level.Map);
        level.Map.fogGrid.Unfog(steel.Position);
        StockCounter.Clear();
        context.Check("30 steel on the level above counts below", StockCounter.Count(ThingDefOf.Steel, context.Map) == before + 30);
        context.Check("and the count is the same seen from there", StockCounter.Count(ThingDefOf.Steel, level.Map) == before + 30);
        return Task.CompletedTask;
    }

    private static Task AllowOnly(
        ScenarioContext context
    )
    {
        var calls = 0;
        var filter = new ThingFilter(() => calls++);
        filter.SetAllowAll(Storable);
        filter.SetAllow(Toggle("AllowFresh"), false);
        filter.SetAllow(ThingDefOf.MealSimple, false);
        var model = Model(filter);
        calls = 0;
        FilterEditor.SetOnly(model, new HashSet<ThingDef> { ThingDefOf.Steel });
        context.Check("only steel is left", model.Root.All.Where(filter.Allows).SequenceEqual(new[] { ThingDefOf.Steel }));
        context.Check($"told the owner once: {calls}", calls == 1);

        // Hidden by Fresh being off
        filter.SetAllow(ThingDefOf.MealFine, true);
        var foods = model.Find(ThingCategoryDefOf.Foods);
        FilterEditor.SetOnly(model, foods.All);
        context.Check("a category: steel is forbidden", !filter.Allows(ThingDefOf.Steel));
        context.Check("its hidden items keep their ticks", !filter.Allows(ThingDefOf.MealSimple) && filter.Allows(ThingDefOf.MealFine));
        context.Check("and conditions stay", !filter.Allows(Toggle("AllowFresh")));
        return Task.CompletedTask;
    }

    private static Task QualityOrNone(
        ScenarioContext context
    )
    {
        var with = Toggle("Ordo_AllowWithQuality");
        var without = Toggle("Ordo_AllowWithoutQuality");
        var filter = Everything();
        var model = Model(filter);
        var shirt = ThingMaker.MakeThing(ThingDef.Named("Apparel_BasicShirt"), ThingDefOf.Cloth);
        var steel = ThingMaker.MakeThing(ThingDefOf.Steel);
        var chair = ThingMaker.MakeThing(ThingDef.Named("DiningChair"), ThingDefOf.WoodLog).MakeMinified();
        context.Check("both are on at first, and take a shirt, steel and a packed chair",
            filter.Allows(with) && filter.Allows(without) && filter.Allows(shirt) && filter.Allows(steel) && filter.Allows(chair));
        var root = model.ConditionsFor(model.Root);
        context.Check("both show for all items", root.Contains(with) && root.Contains(without));
        var foods = model.Find(ThingCategoryDefOf.Foods);
        context.Check("neither for food, which never has a quality", !model.ConditionsFor(foods).Contains(with) && !model.ConditionsFor(foods).Contains(without));

        filter.SetAllow(without, false);
        model.MarkDirty();
        model.Refresh();
        context.Check("without 'no quality', steel goes", !filter.Allows(steel) && model.Blocked(ThingDefOf.Steel));
        context.Check("the shirt and the packed chair stay", filter.Allows(shirt) && filter.Allows(chair) && !model.Blocked(shirt.def));
        context.Check($"the reason given is no quality: {model.BlockedBy()}", model.BlockedBy() == "no quality");
        context.Check("and it shows for food while it's off", model.ConditionsFor(foods).Contains(without));

        filter.SetAllow(without, true);
        filter.SetAllow(with, false);
        model.MarkDirty();
        model.Refresh();
        context.Check("without 'has quality', the shirt and the packed chair go", !filter.Allows(shirt) && !filter.Allows(chair) && model.Blocked(shirt.def));
        context.Check("and steel stays", filter.Allows(steel) && !model.Blocked(ThingDefOf.Steel));
        return Task.CompletedTask;
    }

    // The game loads an unknown toggle in its own list as null, and then throws at every item
    private static Task QualitySavedApart(
        ScenarioContext context
    )
    {
        var without = Toggle("Ordo_AllowWithoutQuality");
        var tainted = Toggle("AllowDeadmansApparel");
        var settings = new StorageSettings();
        settings.filter.SetAllow(ThingDefOf.Steel, true);
        settings.filter.SetAllow(tainted, false);

        string Saved() => Scribe.saver.DebugOutputFor(settings).Replace("<saveable", "<settings").Replace("</saveable", "</settings");

        context.Check("with ours on, nothing of ours is saved", !Saved().Contains("Ordo_"));
        settings.filter.SetAllow(without, false);
        var xml = Saved();
        context.Check("it's off after saving too", !settings.filter.Allows(without) && !settings.filter.Allows(tainted));
        context.Check("the game's own list has only its own", !xml.Contains("<li>Ordo_") && xml.Contains("<li>AllowDeadmansApparel</li>"));
        var read = Reloaded(xml);
        context.Check("both are off when loaded", read != null && !read.filter.Allows(without) && !read.filter.Allows(tainted));

        // As the game reads it with the mod gone: nothing takes the extra line
        var gone = Reloaded(xml.Replace(OwnToggles.Label, "nosuchlabel"));
        context.Check("without the mod, the filter loads whole",
            gone != null && !gone.filter.disallowedSpecialFilters.Contains(null) && gone.filter.Allows(ThingMaker.MakeThing(ThingDefOf.Steel)));
        return Task.CompletedTask;
    }

    private static Task InStock(
        ScenarioContext context
    )
    {
        var model = Model(Everything());
        var list = new ItemList();
        var stock = new HashSet<ThingDef> { ThingDefOf.Steel, ThingDefOf.MealSimple };
        list.Update(model, model.Root, "", false, null, stock);
        context.Check($"lists the two in stock: {list.Found.Count}", stock.SetEquals(list.Found));
        stock.Add(ThingDefOf.WoodLog);
        list.Update(model, model.Root, "", false, null, stock);
        context.Check("and one more once it arrives", list.Found.Contains(ThingDefOf.WoodLog));
        list.Update(model, model.Root, ThingDefOf.Plasteel.label, false, null, stock);
        context.Check("a search finds others too", list.Found.Contains(ThingDefOf.Plasteel));
        list.Update(model, model.Root, "", false);
        context.Check("off lists everything again", list.Found.Count > 100);
        return Task.CompletedTask;
    }

    private static Task ApparelAndWeaponsAsOne(
        ScenarioContext context
    )
    {
        var gear = Rules.Groups.First(group => group.defName == "Ordo_Condition_Biocoded");
        context.Check("each of the two holds both toggles", gear.members.Count == 2 && gear.members.All(member => member.Defs.Count == 2));
        context.Check("every group's toggles exist in Core, or are another mod's",
            Rules.Groups.Where(group => group.label == "gear").All(group => group.members.All(member => member.Defs.Count == 2)));

        // Weapons only: apparel must stay
        var off = new List<SpecialThingFilterDef> { Toggle("AllowBiocodedWeapons"), Toggle("AllowNonBiocodedWeapons") };
        var weapon = Storable.AllowedThingDefs.First(def => def.IsRangedWeapon && Rules.CanApply(off[0], def) && Rules.CanApply(off[1], def));
        var shirt = Storable.AllowedThingDefs.First(def => def.IsApparel && Rules.CanApply(Toggle("AllowNonBiocodedApparel"), def));
        context.Check($"both weapon toggles off rule out {weapon.defName}", Rules.RulesOut(off, weapon));
        context.Check($"but not {shirt.defName}", !Rules.RulesOut(off, shirt));
        context.Check("one of them rules out neither", !Rules.RulesOut(new List<SpecialThingFilterDef> { off[0] }, weapon));
        return Task.CompletedTask;
    }

    // Written and read, with an item taken out of the file: as if its mod came later
    private static FilterSnapshot Without(
        FilterSnapshot snapshot,
        params ThingDef[] defs
    )
    {
        var path = Path.Combine(GenFilePaths.TempFolderPath, "AllowedThings_PresetsTest.xml");
        try
        {
            Presets.Write(path, new List<FilterPreset> { new() { Name = "test", Snapshot = snapshot } });
            var text = File.ReadAllText(path);
            foreach (var def in defs)
                text = System.Text.RegularExpressions.Regex.Replace(text, $@"(?<=[,>]){def.defName},|,{def.defName}(?=<)", "");
            File.WriteAllText(path, text);
            return Presets.Read(path)[0].Snapshot;
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static Task ItemsAddedLater(
        ScenarioContext context
    )
    {
        // Every food, and nothing else but steel
        var filter = new ThingFilter();
        var model = Model(filter);
        FilterEditor.SetCategory(model, model.Find(ThingCategoryDefOf.Foods), true, false);
        filter.SetAllow(ThingDefOf.Steel, true);
        var parka = DefDatabase<ThingDef>.GetNamed("Apparel_Parka");
        var saved = Without(FilterSnapshot.Of(model), ThingDefOf.MealSimple, parka, ThingDefOf.WoodLog);

        var stockpile = Everything();
        stockpile.SetAllow(ThingDefOf.MealSimple, false);
        saved.Apply(Model(stockpile));
        context.Check("a new meal is allowed, as every food was", stockpile.Allows(ThingDefOf.MealSimple));
        context.Check("new apparel is forbidden, as all of it was", !stockpile.Allows(parka));
        context.Check("a new resource stays, as those were mixed", stockpile.Allows(ThingDefOf.WoodLog));

        // A screen that lists only part of the foods, all of them ticked
        var some = new ThingFilter();
        some.SetAllow(ThingDefOf.MealSimple, true);
        some.SetAllow(ThingDefOf.MealFine, true);
        some.SetAllow(ThingDefOf.RawPotatoes, true);
        var bill = new FilterModel(new FilterContext { Filter = some, Parent = some, State = new ThingFilterUI.UIState() });
        bill.Refresh();
        var nothing = new ThingFilter();
        FilterSnapshot.Of(bill).Apply(Model(nothing));
        context.Check("foods the screen didn't list aren't taken for new ones", nothing.AllowedThingDefs.ToHashSet().SetEquals(some.AllowedThingDefs));
        return Task.CompletedTask;
    }

    private static Task PresetPreview(
        ScenarioContext context
    )
    {
        var filter = Everything();
        filter.SetAllow(ThingDefOf.Steel, false);
        filter.SetAllow(Toggle("AllowRotten"), false);
        var snapshot = FilterSnapshot.Of(Model(filter));
        context.Check("nothing to change where it came from", snapshot.Compare(Model(filter)).None);

        var other = Everything();
        other.SetAllow(ThingDefOf.WoodLog, false);
        var model = Model(other);
        var change = snapshot.Compare(model);
        context.Check("allows wood", change.Allow.SequenceEqual(new[] { ThingDefOf.WoodLog }));
        context.Check("forbids steel", change.Forbid.SequenceEqual(new[] { ThingDefOf.Steel }));
        context.Check("and one condition", change.Toggles.Count == 1 && change.Sliders.Count == 0);
        context.Check($"says so: {change.Describe().Replace("\n", " / ")}", change.Describe().Contains(ThingDefOf.Steel.LabelCap.ToString()));
        context.Check("looking changes nothing", other.Allows(ThingDefOf.Steel) && !other.Allows(ThingDefOf.WoodLog));
        snapshot.Apply(model);
        context.Check("after applying it nothing is left", snapshot.Compare(model).None);
        return Task.CompletedTask;
    }

    private static Zone_Stockpile Stockpile(
        ScenarioContext context,
        int x,
        int cells = 2
    )
    {
        var zone = new Zone_Stockpile(StorageSettingsPreset.DefaultStockpile, context.Map.zoneManager);
        context.Map.zoneManager.RegisterZone(zone);
        for (var i = 0; i < cells; i++)
            zone.AddCell(context.Cell(x + i, 0));
        zone.settings.filter.SetAllowAll(Storable);
        return zone;
    }

    private static Task FollowersChange(
        ScenarioContext context
    )
    {
        var zones = new[] { Stockpile(context, 0), Stockpile(context, 3), Stockpile(context, 6) };
        FilterPreset preset = null;
        try
        {
            var filters = zones.Select(zone => zone.settings.filter).ToList();
            filters[0].SetAllow(ThingDefOf.Steel, false);
            preset = Presets.Save("Ordo test preset", FilterSnapshot.Of(FilterModel.For(zones[0].settings)));
            Following.Follow(zones[0].settings, preset);
            Following.Follow(zones[1].settings, preset);
            context.Check("following sets it to the preset", !filters[1].Allows(ThingDefOf.Steel));
            context.Check($"two follow it: {Following.Followers(preset).Count}", Following.Followers(preset).Count == 2);

            zones[1].settings.Priority = StoragePriority.Critical;
            filters[0].SetAllow(ThingDefOf.WoodLog, false);
            context.Check("changing one storage leaves the other", filters[1].Allows(ThingDefOf.WoodLog));
            context.Check("and it differs", !preset.Snapshot.Compare(FilterModel.For(zones[0].settings)).None);
            Presets.Replace(preset, preset.Snapshot.UpdatedFrom(FilterModel.For(zones[0].settings)));
            context.Check("updating the preset changes the other", !filters[1].Allows(ThingDefOf.WoodLog));
            context.Check("but not its priority", zones[1].settings.Priority == StoragePriority.Critical);
            context.Check("nor a storage that doesn't follow it", filters[2].Allows(ThingDefOf.WoodLog));
            FilterHistory.For(filters[1]).Undo();
            context.Check("which can be undone there", filters[1].Allows(ThingDefOf.WoodLog));

            // As a weapon rack, which lists only a part
            var weapons = new ThingFilter();
            weapons.SetAllow(ThingCategoryDefOf.Weapons, true);
            var rack = new FilterModel(new FilterContext { Filter = new ThingFilter(), Parent = weapons, State = new ThingFilterUI.UIState() });
            rack.Refresh();
            Presets.Replace(preset, preset.Snapshot.UpdatedFrom(rack));
            var left = rack.Root.All.Where(filters[1].Allows).ToList();
            var unlisted = weapons.AllowedThingDefs.Where(def => filters[1].Allows(def) && !rack.Root.All.Contains(def)).Select(def => def.defName);
            context.Check($"updated from a rack that lists only weapons, all {rack.Root.All.Count} change; not listed, so left: {string.Join(", ", unlisted)}", rack.Root.All.Count > 10 && left.Count == 0);
            context.Check("and the rest of the preset stays", filters[1].Allows(ThingDefOf.MealSimple) && !filters[1].Allows(ThingDefOf.Steel));

            Presets.Rename(preset, "Ordo test renamed");
            context.Check("a renamed preset is still followed", Following.PresetOf(zones[0].settings) == preset);
            Following.Stop(zones[0].settings);
            context.Check("one stops", Following.Followers(preset).Count == 1);
            Presets.Delete(preset);
            context.Check("deleting it leaves the filters, without a preset",
                Following.PresetOf(zones[1].settings) == null && !filters[1].Allows(ThingDefOf.Steel));
            preset = null;
        }
        finally
        {
            if (preset != null)
                Presets.Delete(preset);
            foreach (var zone in zones)
                zone.Delete();
        }

        return Task.CompletedTask;
    }

    private static StorageSettings Reloaded(
        string xml
    )
    {
        var path = Path.Combine(GenFilePaths.TempFolderPath, "AllowedThings_SettingsTest.xml");
        StorageSettings read = null;
        try
        {
            File.WriteAllText(path, $"<test>{xml}</test>");
            Scribe.loader.InitLoading(path);
            Scribe_Deep.Look(ref read, "settings");
            Scribe.loader.FinalizeLoading();
        }
        finally
        {
            File.Delete(path);
        }

        return read;
    }

    private static Task FollowingSavedAndCopied(
        ScenarioContext context
    )
    {
        var settings = new StorageSettings();
        settings.filter.SetAllow(ThingDefOf.Steel, true);
        var preset = Presets.Save("Ordo test preset", FilterSnapshot.Of(FilterModel.For(settings)));
        try
        {
            string Saved(
                StorageSettings saved
            ) => Scribe.saver.DebugOutputFor(saved).Replace("<saveable", "<settings").Replace("</saveable", "</settings");

            context.Check("a storage that follows none saves nothing of ours", !Saved(settings).Contains("Ordo_"));
            Following.Follow(settings, preset);
            var xml = Saved(settings);
            context.Check("one that does saves the preset's id", xml.Contains(preset.Id));
            context.Check("and follows it when loaded", Reloaded(xml) is { } read && Following.PresetOf(read) == preset && read.filter.Allows(ThingDefOf.Steel));
            var gone = Reloaded(xml.Replace(preset.Id, "nosuchpreset"));
            context.Check("a preset that isn't there is no preset", gone != null && Following.PresetOf(gone) == null);

            var copy = new StorageSettings();
            copy.CopyFrom(settings);
            context.Check("a pasted storage follows it too", Following.PresetOf(copy) == preset);
            copy.CopyFrom(new StorageSettings());
            context.Check("and no longer after pasting one that follows none", Following.PresetOf(copy) == null);
        }
        finally
        {
            Presets.Delete(preset);
        }

        return Task.CompletedTask;
    }

    private static Task OverviewRows(
        ScenarioContext context
    )
    {
        var zone = Stockpile(context, 0, 4);
        var shelves = new List<Building_Storage>();
        try
        {
            zone.label = "Ordo test zone";
            var steel = ThingMaker.MakeThing(ThingDefOf.Steel);
            steel.stackCount = 30;
            GenSpawn.Spawn(steel, context.Cell(0, 0), context.Map);
            shelves.Add((Building_Storage)context.Build(ThingDef.Named("Shelf"), 0, 4));
            shelves.Add((Building_Storage)context.Build(ThingDef.Named("Shelf"), 0, 7));
            var linked = context.Map.storageGroups.NewGroup("Ordo test shelves");
            linked.InitFrom(shelves[0]);
            foreach (var shelf in shelves)
                shelf.SetStorageGroup(linked);

            zone.settings.filter.SetAllow(ThingDefOf.Steel, false);
            zone.settings.Priority = StoragePriority.Low;
            linked.GetStoreSettings().Priority = StoragePriority.Critical;
            var rows = Dialog_StorageOverview.RowsFor(context.Map, new List<Dialog_StorageOverview.Row>());
            foreach (var row in rows)
                row.Count();
            var pile = rows.SingleOrDefault(row => row.Label == "Ordo test zone");
            var group = rows.SingleOrDefault(row => row.Storage.Group == linked);
            context.Check("lists the stockpile", pile != null);
            context.Check("and the linked shelves once", group?.Storage.Parents.Count == 2 && rows.Count(row => row.Storage.Parents.Any(shelves.Contains)) == 1);
            if (pile == null || group == null)
                return Task.CompletedTask;
            context.Check($"1 of the stockpile's 4 stacks is used: {pile.Used}/{pile.Room}", pile.Used == 1 && pile.Room == 4);
            context.Check($"the shelves have room for more than their cells: {group.Room}", group.Used == 0 && group.Room > 4);
            context.Check($"30 steel aren't allowed there: {pile.NotAllowed}", pile.NotAllowed == 30);
            var byPriority = Dialog_StorageOverview.Sort(rows, Dialog_StorageOverview.Column.Priority, false);
            context.Check("sorts by priority, highest first", byPriority.IndexOf(group) < byPriority.IndexOf(pile));
            context.Check("and the other way", Dialog_StorageOverview.Sort(rows, Dialog_StorageOverview.Column.Priority, true) is var reversed &&
                                               reversed.IndexOf(group) > reversed.IndexOf(pile));
            context.Check("rows keep their counts when listed again",
                Dialog_StorageOverview.RowsFor(context.Map, rows).Contains(pile));
        }
        finally
        {
            zone.Delete();
            foreach (var shelf in shelves)
                shelf.Destroy();
        }

        return Task.CompletedTask;
    }

    private static Task WithoutStorage(
        ScenarioContext context
    )
    {
        var zone = Stockpile(context, 0);
        try
        {
            var steel = ThingMaker.MakeThing(ThingDefOf.Steel);
            GenSpawn.Spawn(steel, context.Cell(0, 4), context.Map);
            context.Map.fogGrid.Unfog(steel.Position);
            steel.SetForbidden(false, false);
            bool Listed() => Storage.WithoutStorage(new List<Map> { context.Map }).Contains(steel);

            context.Check("steel that the stockpile accepts isn't listed", !Listed());
            zone.settings.filter.SetAllow(ThingDefOf.Steel, false);
            context.Check("it is once nothing accepts it", Listed());
            steel.SetForbidden(true, false);
            context.Check("but not while it's forbidden", !Listed());
        }
        finally
        {
            zone.Delete();
        }

        return Task.CompletedTask;
    }
}
