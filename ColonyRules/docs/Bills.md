# Bills

A part of [Colony Rules](../README.md), and the mod Bill Things (`Ordo.BillThings`) until 2027-01-01.

Everything about bills: a clearer bills tab, bill groups and crafting policies. Made of two earlier mods, Crafting Policies (`Ordo.BillPolicies`) and Clearer Bill Tab (never released).

- Namespace `Ordo.BillThings` for the tab. The policies stay in `Ordo.BillPolicies`: saves name `Ordo.BillPolicies.CraftingPolicies`, so renaming it would lose every save's policies.
- The bills tab and the default bills need Nice Bill Tab (`Andromeda.NiceBillTab`). Crafting policies don't. Also optional:
  - Nice Bill Tab - Expansion (`HICON.NiceBillTabExpansion`): its side-by-side layout.
  - Better Workbench Management (`falconne.BWM`): its "Count when away" becomes a policy setting, and linked bills share a policy.
  - Everybody Gets One (`Memegoddess.EverybodyGetsOne`, with TD Find Lib): its person counter becomes a policy setting, and its per-person repeat modes are shared like any other.
  - 1trickPwnyta's Defaults (`defaults.1trickPwnyta`): each bench's default bills, shown and updated from its Bills tab.
  - MultiFloors: workers and stockpiles on a base's other levels count, and so do items in a recipe's stock count. Ingredients must be on the bench's own level; a card says how many are on the others.

## The bills tab

Every part has a switch in the mod settings, all on by default.

### Bill queue

- Each card says what the bill is doing, or why nothing is happening (`BillState`).
- Satisfied bills are one line. Selecting one opens its full card. They keep their place in the queue, which is its priority.
- "Do until X" bills have a progress bar: amber under the target, green at it, blue over it with a notch at the target. One-line cards only colour the count. It reads the "3/10" text, so other mods' modes get one too.
- A bar under the icon shows how far along the item being made is: bright while someone works on it, grey while it lies unfinished. The state says who is on it or who will finish it, and the icon's tooltip has the work left. Only the colonist who started an item can finish it, so the card says when they can't. With No Job Authors anyone the bill allows can, and the card says that instead.
- Buttons show only on the card under the mouse and on the selected one.

### Bill groups

The bar above the queue chooses how it's grouped:

- **My groups:** named groups. Make one from a bill's right-click menu, or from several selected bills. Drag a bill onto a group's header or between its bills to add it, and out of the group to take it out.
- **By product type** and **By crafting policy:** neighbouring bills of one kind, two or more. The queue's order is its work order, so bills that are apart aren't grouped; "Sort the queue" in the bar's menu brings them together.

Click a header to collapse it, drag it to move the whole group, right-click it for the rest: rename, suspend or resume, copy, paste, one crafting policy for all, ungroup, delete. A pasted group leaves out what the bench can't make. Collapsed groups still say how many bills are blocked, and open while searching.

### Recipe list

- A tick on recipes the bench has a bill for, with a number for several. Clicking it goes to the bill, and to the next one when clicked again.
- "12 in stock": the product on the map, not forbidden, worn or carried.
- **Makeable** lists only recipes there are ingredients and an able, assigned worker for.
- Recipes that differ only in batch size share a row, with a button per size.
- Recipes with the same picture as another at the bench get a word from their name over it.
- **Groups** switches to Nice Bill Tab's category view, with apparel by its outer layer, weapons by melee damage or range, and body parts by where they go. Other recipes keep the game's categories.
- **Add all** on a group adds a bill for each recipe in it that the bench has none for, as a bill group. It asks first for more than 5.

### Default bills

With 1trickPwnyta's Defaults, **Default bills** in the bar above the queue says how many bills a new bench of this kind starts with. It turns amber when this bench's bills aren't the same, and its tooltip lists each default with what differs. It shows on a bench without bills too.

- Clicking it opens a window that stays open while bills are changed in the tab. Each default is beside this bench's bill for it: **Update** takes the bill's settings, **Add bill here** adds the bill, **Edit...** opens Defaults' own editor, the tick is Defaults' "use", and the bin removes it. Bills that aren't defaults are listed below, with **Make default**.
- **Update from this bench** updates and adds all of them, and leaves defaults without a bill here. **Match this bench** makes the list exactly this bench's bills, in their order, and asks before removing any. **Reorder...** opens Defaults' own list.
- A bill's right-click menu has *Update its default bill* or *Make it a default bill*, for all the selected bills at once.
- Benches with the same recipes share a list, as in Defaults.

## Crafting policies

A policy is a named set of bill settings, like an apparel or drug policy. Every bill under it shares those settings, except the ones the policy keeps per bill. The target count is per bill by default.

- **Bill window:** a **Policy** button at the bottom left of every production bill's window, beside Close. Its menu: None, each policy, *New policy from this bill...* (the new policy takes the bill's settings, then opens a rename box), and *Manage crafting policies...*. The button turns orange with "(!)" when one of the policy's settings can't go on this bill; the tooltip says which and why.
- **Bills tab:** each bill under a policy shows its name in small blue text: in vanilla rows after the bill's name, in Nice Bill Tab cards between the count and the +/- buttons. It's orange with "(!)" for a bill that can't take a setting. Clicking it opens the same menu as the button.
- **Manage window:** vanilla's `Dialog_ManagePolicies` (new, copy, rename, delete), with three pages for the selected policy:
  - **Settings:** every setting with an editor for the policy's value (the bill window's own widgets) and a **Shared** checkbox. An edit goes to every bill under the policy at once. *Save to library* and *Add from library...* are at the top.
  - **Bills:** the bills under the policy. A bill that can't take a setting is flagged "(!)" with the reasons. *Re-apply* (per bill, or *Re-apply to all*) gives a bill the policy's shared settings again; it's shown per bill only when it would change something. *Add bills...* opens a picker of every production bill on every map, by workbench: tick bills, or a whole bench, to put them under the policy or take them off. It has a search box and can hide bills under other policies.
  - **New bills:** which new bills start under this policy: any bill, by what the bill makes (apparel, weapons, meals, drugs, medicine, furniture and buildings, everything else), or by workbench. A workbench scope beats a product kind, which beats "Any new bill". Each scope belongs to one policy; ticking one takes it from another, which the page names. Vanilla's "make default" icon opens this page.
- **Copy and paste:** a pasted bill keeps the policy of the bill it was copied from, or none. It never gets a new-bill scope's policy. Better Workbench Management's paste does the same; its "paste settings" into a bill already there leaves that bill's policy alone.
- **Linked bills** (Better Workbench Management's "paste and link"): a linked bill takes the policy of the bill it was copied from, or none if that has none. Changing the policy of one changes it for all of them, until the link is broken. Bills linked before 2026-12-31 take the first policy any of their set has.
- **Library:** *Save to library* keeps the policy in the mod's settings, shared by every save, without stockpiles or named colonists. *Add from library...* makes a new policy from an entry; it takes the entry's new-bill scopes only where no policy here has them. In the mod's settings, each entry can be deleted or marked *Add to new games*.
- **Everybody Gets One:** "Who counts as a person" is a setting, shared by default. Editing a bill's counter in EGO's editor changes it for every bill under the policy. Each bill gets its own copy, counting people on its own map. The manage window's button opens EGO's editor on the policy's counter.

## How the tab works (`src/Bills/Tab`)

- `BillCards` replaces `TabBillsDrawer.DrawBillPreview` with a prefix. Nice Bill Tab still lays cards out, drags them and handles clicks, using the height the prefix returns. The prefix shrinks `recipePreviewRect` as the original does, because other mods' postfixes read it.
- `Drawer` holds every private member of the two mods, looked up once. If one the cards need is gone, Nice Bill Tab draws its own cards.
- `RecipeRows` adds to the rows with a prefix, which takes clicks before the row does, and a postfix, which draws. `RecipeList` changes the list passed to `DrawRecipeList`. All run after the Expansion's prefixes.
- `Stock` lists the map's usable items every 2 seconds while the tab is open. `Missing` follows `WorkGiver_DoBill`'s ingredient matching, but doesn't check paths or reservations. With MultiFloors only the bench's own level counts, since a worker looks nowhere else, and MultiFloors brings ingredients over only for a bench set to listen to another level.
- `BillState` results last 1 second, and at most 2 are renewed in a frame.
- `SharedAuthors` (`shared/NoJobAuthors`) asks No Job Authors whether a recipe's unfinished items are anyone's. That mod makes `UnfinishedThing.Creator` null and the creator's name "Everyone". By default nobody takes up an item no bill holds; two of its settings change that.
- `BillGroups` (a `GameComponent`) keeps the groups. The bench's own list stays the one order of the bills. A bill put between two of a group joins it; nothing else reorders or joins on its own, and a group split by something else shows as several sections.
- `QueueGroups` draws the headers as part of a section's first card, which gets taller, and makes a collapsed group's cards 0 high. Nice Bill Tab does the dragging; `HandleBillDrop` is replaced, and `FindDrop` decides where a drop goes.
- `RecipeTypes` gives each recipe its path of categories. Kinds the game has no category for are `ThingCategoryDef`s kept out of the `DefDatabase`. `RecipeGroups` builds Nice Bill Tab's tree from them.
- Settings load in the `TabPatches` static constructor, not the `Mod` constructor: the library names repeat and store modes by def, and lost them when it was read before the defs. The first load brings the library over from `Mod_BillPolicies_BillPoliciesMod.xml`, which stays as it is.

## How the default bills work (`src/Bills/Defaults`)

- `DefaultBills` is the adapter for Defaults: it reads and changes its `WorkbenchBillStore` lists, and only copies bills with its own `BillTemplate.FromBill` and `ToBill`. Changes from the window are written to Defaults' settings when the window closes, those from the menu at once.
- Defaults and bills aren't linked in any way, so `Compare` pairs them by recipe: identical ones first, then those of the same name, then in order.
- Differences are found by making a template of the bill and comparing. Settings the bill's repeat mode doesn't use, and ingredients the recipe can't use, don't count. A repeat count lower than the default's doesn't either, since it goes down with work; an update keeps the default's.
- What a default can't hold: a named colonist, a stockpile ("Specific stockpile" becomes "Best stockpile"), Everybody Gets One's counter, a crafting policy. That's Defaults' format.
- Defaults' own save button in the bill window always adds another default. It does nothing for a bench whose list was never opened, though it says it saved.

## How the policies work (`src/Bills/Policies`)

| File | What it does |
|---|---|
| `BillSettings.cs` | `PolicyField` (the shareable settings, saved by name) and `BillSettings`. `BillSettings` reads the fields from a bill, compares and copies them, checks whether each can apply to a bill (`CanApply`, with a reason), applies them, describes them, strips game-only references for the library, and saves. `SlotGroups` lists, labels and saves stockpile/shelf references the way `Bill_Production` does. `Bwm` is the NoInlining adapter for BWM's `ExtendedBillDataStorage.CountAway`. |
| `BwmLinks.cs` | NoInlining adapter for BWM's sets of linked bills. `CraftingPolicies.Assign` gives a policy to the whole set. `SyncLinks`, before each sync, handles a bill just linked: BWM adds it as a new bill, copies the settings onto it and only then links it, so until then it can be under a new-bill policy, which mustn't take those settings. |
| `Ego.cs` | NoInlining adapter for Everybody Gets One. It exports a bill's counter as TD Find Lib XML of a map-less copy, applies XML to a bill (`CloneForUseSingle` on the bill's map, as EGO's own paste does), describes counters, and opens EGO's editor. |
| `CraftingPolicy.cs` | A `Policy` subclass: `settings`, `perBill` (fields not shared; default repeat count, target count, unpause at), `newBills` (scopes) and `bills` (saved by reference). `NewBillScope` holds the scopes: `any`, `kind:<ProductKind>`, `bench:<defName>`. |
| `CraftingPolicies.cs` | The `GameComponent`: every policy and the bill → policy lookup. Assign, delete, share switching, `SetValue` (manage-window edits), `Reapply`, `Mismatches`, new-bill scopes, the sync, EGO counter watching, and adding library policies to new games. |
| `PolicyPatches.cs` | Postfixes. `Dialog_BillConfig.DoWindowContents` draws the button. `Bill_Production.Clone` + `BillStack.AddBill` carry policies across copy/paste and give new bills their scope's policy. `Bill_Production.Notify_IterationCompleted` marks a finished iteration's count drop as the game's, not the player's. BWM's `ExtendedBillDataStorage.MirrorBills` gives a bill it pasted the copied bill's policy: BWM makes a new bill instead of cloning. |
| `PolicyTag.cs` | The policy name on bill rows. It postfixes `Bill.DoInterface` for vanilla rows and `TabBillsDrawer.DrawBillPreview`. `BillCards` gives it the space through `NiceBillTabTag.tagArea`. Positions come from those methods' layouts. Nice Bill Tab's postfix gets `recipePreviewRect` after its body has shrunk it, which the screenshot confirmed. |
| `Dialog_ManageCraftingPolicies.cs`, `PolicyEditors.cs`, `Dialog_AddBills.cs` | The manage window and its pages, the per-field value editors, and the bulk bill picker. |
| `Library.cs` | The library: `LibraryEntry`, its list in the settings window, and `BillPoliciesSettings`, which reads the old mod's settings file. |

**Sync.** Each frame (`GameComponentUpdate`), each policy compares its bills with how each was last seen. A shared field that changed on a bill goes into the policy and out to the policy's other bills; then every bill is remembered again. Because changes are found by comparing a bill with its own last state, not with the policy, nothing depends on which window or mod made the edit: the vanilla window, the bill tab's +/- buttons, BWM's paste. It also means a value that can't apply to some bill never bounces back. `CanApply` lists those cases:
- "Do until X", or EGO's per-person modes, for a recipe that can't count its products
- EGO's surplus mode for a recipe without exactly one ingredient
- a stockpile or "count in" group on another map
- "specific stockpile" with no stockpile

Those bills keep their own value, and `Mismatches` reports them for the "(!)" marks. The cost is one read and compare of about 15 fields per policy bill per frame.

**EGO's counter** isn't read each frame, since comparing it means writing it out as XML. When any EGO counter editor closes, `CheckCounters` exports every policy bill's counter and compares it with the last one seen; one that changed goes into the policy and out to its other bills. The policy's own counter, opened from the manage window, is written back first. Counters are kept as XML so the save never names EGO's types.

**Changes the game makes** don't spread. Finishing an iteration lowers the repeat count, and the postfix re-remembers the bill so the drop isn't shared. A dead pawn's restriction cleared by `ValidateSettings`, or a deleted stockpile switching a bill to drop on floor, do spread. That's harmless, since the other bills hit the same thing.

**Not shared, ever**: ingredient filters (they only make sense per recipe), suspended, paused, name, style, BWM's additional-items filter and workbench restriction.

**Saving.** The component saves the policies (deep) and `nextId`. Each policy drops deleted or unattached bills before saving and saves the rest by reference, with its scopes. A stockpile that no longer exists, or a discarded pawn, is cleared before saving. Bill → policy lookups are rebuilt at `PostLoadInit`; the last-seen snapshots are rebuilt lazily on the first sync. A save from the first version's single default (`defaultId`) gives that policy the `any` scope.

## Known limits

- An item behind a wall or reserved by someone counts as available, so a bill can say it's ready when nobody can reach the ingredients.
- The Expansion's hide button on a merged row hides only the smallest batch size.
- Nice Bill Tab's policy tag position is worked out from its layout constants; a change to its card layout would move it.

## Testing

`pwsh -NoProfile -File tools/test_matrix.ps1 -Mod ColonyRules -Suite <suite>` runs all but the `needsWindow` scenarios.

- Profiles, each windowed and headless: `billthings` (Nice Bill Tab alone), `billthings-nojobauthors` (No Job Authors too), `billthings-multifloors` (MultiFloors too) and `billthings-billmods` (BWM, the Expansion, TD Find Lib and Everybody Gets One, and Defaults too).
- `save_old_library` needs a `Mod_BillPolicies_BillPoliciesMod.xml` in the profile's `Config`. Delete `Mod_BillThings_BillThingsMod.xml` there to test the import again.
- Suites: `setup`, `state`, `recipes`, `groups`, `sync`, `bills`, `save`, `ego`, `defaults`, `ui`.
- `ordo/stage_billtab` opens the tab on a bench with a bill in each state (`view` for the recipe list, `grouping` for the queue, `defaults` for the default bills window). `ordo/stage_billpolicies` opens the policy windows.

Results, 2026-12-31, game 1.7.5041, with linked and pasted bills keeping their policy:

- All 54 pass: 50 in `billthings-billmods-headless`, 3 windowed in `billthings-billmods`, 1 in `billthings-multifloors-headless`.

Results, 2026-12-31, game 1.7.5041, with ingredients on the bench's own level only:

- All 52 pass: 48 in `billthings-billmods-headless`, 3 windowed in `billthings-billmods`, 1 in `billthings-multifloors-headless`.

Results, 2026-12-31, game 1.7.5041, with default bills:

- All 51 pass (2026-12-31): 48 in `billthings-billmods-headless`, 2 windowed in `billthings`, 1 windowed in `billthings-billmods`. Defaults holds back bills whose recipe is not researched, so a scenario that needs a bill ready uses a researched one.
- Looked at: the default bills window and the button in the side-by-side layout. Not looked at: the button on a bench without bills in Nice Bill Tab's own layout, the button's tooltip, the right-click options in the real menu.

Results, 2026-12-29, game 1.7.5041, with No Job Authors support:

- `billthings-billmods` headless: 40/40. `billthings-nojobauthors` headless: 9/9 of the `state` suite. The two scenarios that need a window weren't run again. No Job Authors' own settings weren't tried.

Results, 2026-12-28, game 1.7.5041:

- `billthings-billmods` windowed: 42/42, no leaks. Headless: 40/40; `ui_tab_draws` and `groups_drag` need a window.
- `billthings` windowed, before the progress of unfinished items: 37/37, 3 skipped (Everybody Gets One not loaded).
- `groups_drag` plays mouse events through Nice Bill Tab's queue. No one has dragged with a real mouse yet.
- Looked at: named groups open and collapsed, groups by product type, both right-click menus, the recipe groups with and without the Expansion, the settings page. Not looked at: the large recipe view, a drag in progress, the library with entries in it.

## History

- 2026-12-22: first version: policies, per-field shared/per-bill, sync, default policy, copy/paste, manage window, BWM Count when away.
- 2026-12-22:
  - policy name on bill rows, vanilla and Nice Bill Tab
  - new-bill scopes (any, product kind, workbench) in place of the single default
  - "(!)" marks for bills that can't take a setting, with reasons and re-apply
  - manage window pages with value editors
  - the Add bills picker
  - the library across saves
  - Everybody Gets One's person counter as a shared setting
- 2026-12-24: with MultiFloors, the stockpile list takes in every level of a home, not just levels with a colonist on them at the time (`src/Bills/MultiFloorsLevels.cs`). Not yet tested in game.
- 2026-12-28: became part of Bill Things, with the clearer bills tab, bill groups and recipe groups. Fixed library entries losing their repeat and store modes when the game restarted.
- 2026-12-28: progress and starter of unfinished items on the cards.
- 2026-12-29: with No Job Authors, bills with an unfinished item no longer say "Only Everyone can finish it".
- 2026-12-31: default bills of 1trickPwnyta's Defaults on the bench: compared, updated and added from its bills.
- 2026-12-31: bills linked with Better Workbench Management share their crafting policy, and bills pasted with it keep theirs.

## Open questions

- Should "suspended" be an optional shared setting, to suspend a whole policy at once?
- A stockpile per map for "Store in" and "Count in", so multi-map and MultiFloors colonies can share them.
