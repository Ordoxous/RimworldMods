# AllowedThings

A new panel for the game's item filter, wherever it's shown: stockpiles and shelves, bill ingredients, apparel, food and reading policies, pens, and other mods' windows. It replaces only the window. Filters stay vanilla's `ThingFilter`, nothing is saved in the game, and it can be added or removed at any time.

**Status (2026-12-26): all 4 steps are done.** All 23 scenarios pass, and the mod logs no errors. Seen with other mods: a pen with its animals expanded (Vanilla Ranching Expanded), the stair and splitter tabs, apparel (with Auto Arm), food and reading policies, the output filter, the spoil time slider, Mint Menus' click on a name, and Defaults' and Adaptive Storage Global Settings' windows at the main menu. Checked in a window: the storage tab (list and icons, 640 and 440 px wide), pen animals, wind turbine auto-cut, a cooking bill and an apparel policy. From step 4: undo after None, listing what's stored but not allowed, saving a preset, and both menus. Not checked yet: the preset menu's rename and delete buttons, dragging with a real mouse (resizing a tab, painting across ticks) and speed with a full mod list.

## Dependencies

- Harmony
- No DLC

## Behaviour that was decided

- **Category ticks, All and None change items only.** In vanilla, unticking a category also turns off the "allow ..." toggles under it, and Clear all and Allow all turn every toggle on. Here toggles change only when clicked.
- **A toggle hides the items it rules out.** With Fresh off, meals go, as a meal is always fresh. A corpse stays until rotten (and dessicated) are off too. Hidden items keep their ticks. A line says how many are hidden and by what, with a button to show them. When everything ticked is hidden, it says in red that the filter accepts nothing.
- **Allowing changes only the items shown; forbidding also changes hidden ones,** so nothing forbidden comes back with a toggle.
- **Never per category rules** (quality for apparel only): they need a patch on `ThingFilter.Allows`, a hot path, and save data.
- **Copies and presets change only the items and conditions their screen listed.** A food policy pasted into a stockpile leaves the weapons alone. The priority isn't part of them.
- **Undo is per filter, until the game is closed.** A click, a drag over many ticks or a menu choice is one step, and undoing it leaves alone what other code changed since. Vanilla Ranching Expanded's ticks for single animals aren't part of the filter, so they aren't undone.

## How it works

A prefix on `ThingFilterUI.DoThingFilterConfigWindow` draws the panel in place of the original. The original is used when the filter holds only toggles (a reading policy's effects), when the player chose it for that screen (the panel's "..." menu, undone in the mod settings), and for the rest of the session on a screen where the panel threw.

| File | Job |
|---|---|
| `Patches` | The prefix and the fallbacks |
| `FilterContext` | One call's arguments, and which screen it's on |
| `FilterPanel` | Layout and selection, kept per `ThingFilterUI.UIState`. Under 420 px wide the category pane becomes a menu |
| `FilterModel` | Categories, items, counts and what's ruled out. Rebuilt every 5 s, counted again after an edit or every 0.5 s, since other code can change a filter |
| `ConditionRules`, `ConditionGroupDef` | Which toggles belong together, and which items they rule out |
| `ItemList` | The rows. Each item's row is drawn by vanilla's `Listing_TreeThingFilter.DoThingDef`, so other mods' patches on it still work |
| `ItemTile` | An item in the icon view; right-click for its info card |
| `StockCounter` | How much is on the map and the other MultiFloors levels, stored or not. Counted for the items in view, kept for 1 s. A pen's animals are the colony's own |
| `TabResizer` | Sizes of the storage, pen and wind turbine tabs, saved per tab in the mod settings |
| `PriorityRow` | The storage tab's priorities as a row of buttons from 520 px wide, else the original menu |
| `ConditionList` | Sliders (vanilla's own methods, patches included) and toggles. Side by side when there's room |
| `FilterEditor` | Bulk edits, which tell the filter's owner once instead of once per item |
| `FilterSummary` | The "Accepts: ..." line |
| `FilterHistory` | Undo and redo. Compares the filter from before a mouse button goes down to after it's up, as rows and sliders are vanilla's and other mods' code |
| `FilterSnapshot` | What a filter allows and forbids, by name: the clipboard and the presets |
| `Presets`, `Dialog_PresetName` | The saved presets, shared by all saves: `AllowedThings_Presets.xml` in the game's Config folder. Items of a missing mod are kept. An unreadable file is kept as `.broken` |
| `FilterMenu` | The "..." and Presets menus. Only presets with items the screen lists are offered |
| `StoredHere` | What the selected storage holds but doesn't accept, by item or condition: the orange counts and the line under the list. Linked shelves count together |
| `Compat/` | One file per mod that needs an adapter |

**Resizing.** Those tabs draw to a static 300x480 `WinSize`, so a transpiler makes their `FillTab` read the tab's own `size`, which a prefix on `DoTabGUI` sets before each draw. The top and right edges drag, as a tab stands on the inspect pane; a double-click restores the default (storage 640x480, the others 300x480). A tab goes back to its own size with the original panel, and a derived tab made in another size is left alone. The bill window stays fixed.

`Defs/ConditionGroups.xml` groups the toggles; one in no group is shown on its own.

## Plan

1. **Done:** panel, list view, conditions, original panel as fallback.
2. **Done:** icon view with a toggle per screen, stock counts, resizing, priority row.
3. **Done:** support for the mods below.
4. **Done:** presets, undo and redo, copy and paste between screens, and marking what's stored here but no longer allowed.

Later: linked presets, "where else is this accepted?".

## Other mods

Every active mod in the player's list whose DLL names the panel, its tree or the storage tab (checked 2026-12-26).

| Mod | What it does | Support |
|---|---|---|
| Perishable Spoil Time Filter | Postfix on `DrawHitPointsFilterConfig` adds a slider | Drawn by calling that method. `Compat/SpoilTime` reads its value, so it shows while active. The postfix throws with no world, so at the main menu the panel draws the hit points slider itself |
| Dubs Mint Menus | Prefix on `DoThingDef`: click a name for its info card | Inherited in list view; right-click in icon view |
| Vanilla Ranching Expanded | Patches `DoThingDef` to list a pen's animals | Inherited; rows are measured as drawn. With it, pens stay in list view |
| MultiFloors (fork) | Transpiles `DoThingDef`'s count; stair tab derives from `ITab_Storage` with a checkbox at the top | Counts are the panel's own, across levels. The stair tab is resized like storage, and the top edge's handle starts right of the checkbox |
| Auto Arm | Adds a Weapons category to apparel policies from `ListCategoryChildren` | `Compat/AutoArm` adds it beside Apparel, under "All items", when Auto Arm would: in that window, with Auto Arm on, and not while Tweaks' weapon policies are. As there, the toggles that are only for weapons aren't shown |
| Defaults | Transpiles the panel's view height; shows it with no game loaded | Height not needed. The panel works with no game |
| Adaptive Storage Global Settings | Shows the panel in its settings, with no game loaded and no parent filter | The panel works with neither |
| VFE Factory | Splitter tab derived from `ITab_Storage` | Inherited, resizing included |
| Better Workbench Management; Tweaks, MechUpgradesUi and AnimalGrazing here | Call the panel | Inherited |
| Butcher Rotten | Adds the "dessicated" toggle | In the freshness group |

## Testing

**Profiles**, each with a `-headless` twin: `allowedthings` (Harmony, Core, RimBridgeServer and the mod), `allowedthings-autoarm` (adds Auto Arm), `allowedthings-mods` (adds every mod in the table above except Butcher Rotten and the own ones) and `allowedthings-tweaks` (Tweaks, Auto Arm and what else `tweaks-tools` loads).

**To look at a screen:** `ordo/stage_allowedthings` opens each one by name (`screen`: storage, menu, presets, preset-name, pen, stairs, splitter, apparel, food, reading, output, defaults-storage, defaults-bill, asgs).

**Scenarios** (`tools/BridgeTools/Scenarios/AllowedThingsScenarios.cs`), each passed on 2026-12-26: the `mods` and `levels` ones on `allowedthings-mods-headless`, the `autoarm` ones on `allowedthings-autoarm-headless` and `allowedthings-tweaks-headless`, the rest on all of them. Those for a mod skip without it:

| Suite | Scenario | What it checks |
|---|---|---|
| `setup` | `setup_patch_and_groups` | The prefix, no failed screens, the freshness group |
| `items` | `items_match_the_original` | The same items as the original panel lists |
| | `items_bulk_edit_notifies_once` | One notification per bulk edit, none for no change |
| | `items_category_leaves_conditions` | Category ticks and All leave toggles alone |
| | `items_search_by_category` | Search by item and category |
| `conditions` | `conditions_fresh_off_hides_food` | Fresh off hides meals, not corpses or steel; ticks are kept |
| | `conditions_all_states_off_hides_corpses` | Every freshness off hides corpses; "accepts nothing" |
| `stock` | `stock_counts_the_map` | Things on the floor count, resources or not |
| `history` | `history_undo_and_redo` | Undo, redo, and that other changes are left alone |
| | `history_a_drag_is_one_step` | The events of a drag, and of the click on undo |
| `presets` | `presets_paste_between_screens` | A bill's filter pasted into a stockpile, and undone |
| | `presets_file` | Saving and reading, with an item of a missing mod |
| `stored` | `stored_not_allowed_any_more` | Forbidden items and ones a condition rules out |
| `resize` | `resize_sizes_stay_in_bounds` | All four tabs patched; default sizes and limits |
| | `resize_not_with_the_original_panel` | The original panel gets the original size |
| `autoarm` | `autoarm_weapons_in_apparel_policies` | The same weapons as Auto Arm lists; ticking and search |
| | `autoarm_weapons_only_when_it_lists_them` | Not elsewhere, not with Auto Arm off, not with Tweaks splitting policies |
| `mods` | `mods_no_game_loaded` | The panel's model works at the main menu, with and without a parent filter |
| | `mods_item_row_patches_kept` | Mint Menus' and Vanilla Ranching's row patches; pens stay a list |
| | `mods_storage_tabs_resize` | MultiFloors' stair tab and VFE Factory's splitter tab |
| | `mods_workbench_output_filter` | Better Workbench Management's filter |
| | `mods_spoil_time_slider` | Whether the slider shows, and the plain one with no world |
| `levels` | `levels_stock_counts_other_levels` | Stock on the MultiFloors level above counts |

Headless draws nothing, so the layout needs a windowed run. Two things to know when driving it through the bridge: `click_ui_point` doesn't work on toggles that can be dragged across (use `click_ui_target`), and a menu it opens closes at once, as the real cursor is far from it.

Controls that come and go with the search must be drawn after the search box. A text field loses focus when the number of controls before it changes, so typing stopped at the first letter.
