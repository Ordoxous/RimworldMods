# Mech Upgrade Policies (MechUpgradesUi)

`Ordo.MechUpgradesUi`. Upgrade policies for [Mechanoid Upgrades](https://steamcommunity.com/sharedfiles/filedetails/?id=3365118555) (MU), set up like apparel policies. A mech with a policy goes to an auto mech upgrader by itself. There it fills its upgrade points with what the policy allows and has unwanted upgrades removed.

This README is for working on the mod. The player-facing description is in `mod/About/About.xml`. For building, deploying, testing and reloading, load the repo's `rimworld-mod-dev` skill.

## Dependencies

- **Biotech.**
- **MU** (`GoGaTio.MechanoidUpgrades`, Steam Workshop 3365118555, installed at `D:\SteamLibrary\steamapps\workshop\content\294100\3365118555`).
  - MU has no 1.7 folder: its `loadFolders.xml` loads `1.6` for 1.7. The csproj falls back to MU's `1.6\Assemblies\MechanoidUpgrades.dll` the same way, through `RimworldFallbackVersion`.
  - MU's own types are in the `MU` namespace.
  - MU is a Workshop mod, so the Steam client must be running for the game to load it.
- **Optional: Work Tab.** It swaps one Mechs tab column for its own. Not worth testing.
- **Optional: MultiFloors** (`telardo.MultiFloors`, Workshop 3384660931, 1.6 only, loaded on 1.7 from its 1.6 folder). Each level of a base is its own map, linked by stairs. With it, `UsableBy` also lists the auto upgraders on the other levels, after the mech's own level's, unless MultiFloors' "stay on this level" is set for the mech. One on another level must pass MultiFloors' `IsForbiddenAcrossLevel` and `CanReachAcrossLevel` instead of the same-map checks, and be unreserved (`IsReservedByAnyoneOf`, since `CanReserve` refuses a claimant on another map). The job giver keeps the first upgrader with the most operations, so the mech's own level wins a tie. A trip to another level is MultiFloors' `MF_ChangeLevelThroughStair`, aimed at the upgrader, with the enter job queued in the mech's `NextJobThinkResult`, as MultiFloors' own `HarmonyPatch_MechChargeAcrossLevel` does for chargers. The status and alerts follow `UsableBy`, so they name an upgrader upstairs; a reach check for the status clears the stair path it keeps. The upgrader's inspect pane counts mechs on every level, and one on the stairs to it as on its way. Its types are only touched in `src/MultiFloorsLevels.cs`, in NoInlining methods run only when it's active. Not covered: elevators, untested.

The mod doesn't use Harmony. All its changes to MU and the game are XML patches and subclasses.

## How it works

| File | What it does |
|---|---|
| `mod/Patches/MechUpgradesUi_Patches.xml` | Replaces MU's `CompProperties_UpgradableMechanoid` with this mod's subclass on every overseeable mech. Makes `MU_MechUpgrader` a `Building_AutoMechUpgrader`, labelled "Auto mech upgrader". Adds three columns to the Mechs tab. Inserts `JobGiver_OptimizeUpgrades` into the `Mechanoid` think tree, after the recharging node, for player-controlled mechs |
| `UpgradePolicy.cs` | A vanilla `Policy` holding a `ThingFilter` over upgrade items, the player's `Ranking` (highest first; unranked upgrades come after, by defName, through `InRankOrder`), and `ReplaceLowerRanked` (off by default). `Move(shown, from, to)` is what dragging in the dialog calls: it writes the whole ranking out first, so upgrades not shown keep their places, and a ranked upgrade that's later unticked keeps its place too. Saved as `ranking` and `replaceLowerRanked`; an older save loads unranked, which picks exactly as before. `CopyFrom` and "Load upgrade set" carry the ranking |
| `WorldComponent_UpgradeDatabase.cs` | The list of policies. The first is the default. Also each mech type's default policy (`TypeDefault`, `SetTypeDefault`, saved as `typeDefaults`, by ThingDef); setting one makes that type's unassigned mechs check now. Deleting is refused while a living colony mech uses the policy, and clears it from dead ones and as a type default |
| `CompUpgradableMechWithPolicy.cs` | Holds the mech's policy. `EffectiveUpgradePolicy` is that policy, else `DefaultUpgradePolicy`: its type's default (whatever the setting), else the default policy when the "use default for unassigned" setting is on, otherwise null, which means hands off. `PlayerMechs(map)` lists the player's controlled mechs. Adds the mech's gizmos: a policy picker (`Command_UpgradePolicy`, one menu for every selected mech) and "Check upgrades", which makes the next check due now |
| `UpgradePlanner.cs` | `Plan(mechDef, maxPoints, installed, policy, stock)`, the one place that decides a trip: what's kept, added, removed and replaced, and what stock was skipped and why. The upgrader, the job giver, the dialog's preview and the Mechs tab status all use it, so they agree. Upgrades the policy doesn't allow come off. Stock is picked greedily in the policy's rank order, within the free points, and passing MU's `CanAdd` against everything the mech will end up with. With `ReplaceLowerRanked` on, installed upgrades join the same ranking, so a higher-ranked one in stock can push a lower-ranked one out; one is only pushed out once something ranked above it has been added, so a mech that's merely over its points loses nothing, and carrying out the plan and planning again changes nothing. `PickAdditions` is the greedy part on its own. `Sample` makes one stand-in `MechUpgrade` per def for planning with upgrades that don't exist yet |
| `JobGiver_OptimizeUpgrades.cs` | Every few hours (the interval setting, ±20%), sends the mech to whichever auto upgrader can do the most operations for it, from `Building_AutoMechUpgrader.UsableBy` plus being free (`CanAcceptPawn`) and reservable. It reuses `mindState.nextApparelOptimizeTick`, and sets it before deciding, so a trip that fails partway can't be retried in a tight loop |
| `Building_AutoMechUpgrader.cs` | `WantedOperations(pawn, installed, policy)` is `UpgradePlanner.Plan` against the upgrades in the upgrader's linked, active storages, as MU operations. Removals go after the additions because MU runs operations from the end of the list; otherwise removing an upgrade would also take a shared ability from the upgrade replacing it. `TryAcceptPawn` applies the operations without MU's dialog, except for a player-ordered insert with the "show dialog on manual insert" setting on. A trip of the mech's own with nothing left to do doesn't go in. `UsableBy(mech, reasons)` is the auto upgraders a mech could go to by itself (powered and reachable; another mech inside doesn't count against one. Forbidding doesn't count either: vanilla's `CaresAboutForbidden` is false for controlled mechs), with why the rest can't be used. The job giver and `UpgradeStatus` both start from it, so the status can't promise a trip the mech won't make. The inspect text adds the linked storages and their stock (in red when there's none), the mechs on their way, and the mechs whose next trip is to this upgrader |
| `Dialog_ManageUpgradePolicies.cs` | The policy editor, a vanilla `Dialog_ManagePolicies`, 1000 px wide. It opens on the mech's policy, or on the default one. Above the filter: "Show upgrades for" (narrows the list to one mech type and picks the preview's mech type) and "Load or share...", a menu: "Load upgrade set..." replaces the policy's filter with one of MU's saved upgrade sets (`UpgradePolicy.LoadFrom`), and the others copy this policy or all of them to the clipboard, or paste policies from it (`PolicySharing`). The filter hides MU's tier filters and the hit points and quality settings, because a policy is checked by def and they'd do nothing. On the right, the preview: which mechs use the policy (`UsedBy`, which also counts the unassigned mechs following it as a default and names the types it's the default for), the "Replace lower-ranked upgrades" checkbox, and with a mech type chosen, "Default for every <type> without a policy" (`ToggleTypeDefault`, which asks first when it would remove upgrades from that type's unassigned mechs); when opened from a mech, that mech's lines under the selected policy, in rank order (recomputed each frame, so a tick shows at once); then every allowed upgrade a new mech of the chosen type can have, in rank order, the ones it gets plain and the rest greyed with why. That list is the ranking: rows are dragged to rerank, through vanilla's `ReorderableWidget` (the group is made on repaint and its id kept for the other events, as `ColonistBar` does). With "all mechs" chosen, it's the whole ranking without the marks. The new-mech point limit comes from the mech the dialog was opened for, or any colony mech of that type; with none, it's ignored. Opened from the column header, the mech type starts on the commonest type following the policy (`DefaultMechDef`), and the type dropdown lists the colony's types first, with counts |
| `UpgradeStatus.cs` | What a policy (the mech's own, or any other) would do to a mech: removals, additions from the best stocked auto upgrader it can use (`Upgrader`), and wanted upgrades nothing usable has in stock. `Blocker` says why changes are wanted and no upgrader is usable; `HasChanges` is false then. `Invalidate` clears the cache, and assigning a policy calls it. `Lines` gives every allowed upgrade the mech's type can have, in rank order, and every installed one, a state: installed, adding, wanted (not in stock), skipped (with the reason), removing, or replacing (allowed, but making room for a higher-ranked one). `Describe` turns that into the tooltips. Cached for a second per mech and policy, since the Mechs tab asks every frame |
| `UpgradePolicyMenu.cs` | The policy choices (no policy, each policy, "Edit...") shared by the Mechs tab column and the gizmo. Each policy option's tooltip describes what that policy would do to the mech, so policies can be compared before picking one |
| `PolicySharing.cs` | Policies as one line of text, to take into another save or share: `MechUpgradePolicies1:` then each policy as `label|replace|allowed,...|ranked,...`, separated by `;`. Upgrades go by defName; on paste, names that aren't loaded are left out and counted in the message. Pasted policies are always added as new ones, a taken label getting a number, so no existing policy or mech changes. The separators are stripped from labels on copy |
| `PolicyLibrary.cs` | Policies kept outside any save, in the mod settings (`Library`, a list of strings), one per entry in `PolicySharing.ExportOne`'s format with a fifth field for the mech types the policy is the default for (written only when there are some, so older versions still read the rest). Kept as text, so an entry naming upgrades from a mod that isn't loaded keeps them. Entries go by label: saving replaces the entry of the same label. The dialog's "Load or share..." menu saves one or all policies to it and adds copies from it (`AddToGame`, without type defaults, since those could change mechs). `Seed` fills a game that has no policies, once (`libraryOffered` in the database), from `WorldComponent_UpgradeDatabase.FinalizeInit`, with the "start new games with the library" setting (on): a new game also gets the type defaults, a save the mod was just added to doesn't. The settings window lists the entries, with reordering (the first is a new game's default policy) and removal |
| `PawnColumnWorker_*.cs` | The Mechs tab columns: the policy picker (with "Manage Upgrade Policies" in its header, and a tooltip listing each upgrade's state under the mech's policy); used and total upgrade points, with a marker (white: the next trip changes something; red: blocked; yellow: wanted upgrades not in stock) and a tooltip listing the upgrades and the pending changes (click to open the mech's upgrades tab); and the mech's current job report |
| `Alert_MechUpgrades.cs` | Two alerts, found by the game through reflection (no XML): "Upgrades not in stock" lists each wanted upgrade nothing usable has, and the mechs that want it (blocked mechs are left to the other alert); "Upgrade policy can't be applied" lists blocked mechs and why. Each has a setting |
| `MechUpgradesUiMod.cs` | Settings: use the default policy for unassigned mechs (default off; turning it on asks first, naming the mechs that would lose upgrades, from `UseDefaultConfirmation`), show the dialog on manual insert (on), the check interval in hours (3, from 1 to 24), and the two alerts (on) |

A player-ordered insert is recognised by `pawn.CurJob.playerForced`. MU's gizmo and float menu option both go through `Building_Enterable.SelectPawn`, which takes an ordered job. The think tree's trips don't.

Style: as set in the repo's `.editorconfig` (4 spaces).

## Testing

**Profiles** (in `~/.gabs/config.json`):

- `mechupgradesui`, `mechupgradesui-headless` and `mechupgradesui-showcase` load Harmony, Core, Biotech, RimBridgeServer, MU and this mod.
- The windowed and headless profiles share the data folder `~/.gabs/rimworld/mechupgradesui`. The showcase profile has its own.
- `mechupgradesui-multifloors` and its `-headless` twin add Prepatcher and MultiFloors (Workshop), for the `levels` scenarios. Data folder `~/.gabs/rimworld/mechupgradesui-multifloors`, a copy of `mechupgradesui`' with its save.
- The `mechupgradesui` save was made fresh for this mod list. The SillyAnimalThings save it was copied from stopped silently at the main menu, with no error logged.

Run the suite with `ordo/run_scenarios` (add `mod: Ordo.MechUpgradesUi` if anything else is loaded). The scenarios are in `tools/BridgeTools/Scenarios/MechUpgradesUiScenarios.cs`.

| Suite | Scenarios | What they check |
|---|---|---|
| `setup` | `patches_applied` | The mech comp swap, the upgrader's class and label, the three Mechs tab columns, and the think tree node |
| `policy` | `policy_database`, `policy_keep_and_want`, `ai_type_default` (also `ai`, `settings`), `policy_library` (also `settings`) | `policy_library`: saved with its type default and replaced by label; an unloaded upgrade counted and kept; removal; added to a game as a new policy without its type default; the menu's entries; a new game starts with the library in order and its type defaults, only once; a save the mod was added to gets the policies without type defaults; none with the setting off. It restores the player's library and setting afterwards. `ai_type_default`: making a policy a type's default asks first when the lifter would lose an upgrade, and not once it wouldn't; the lifter follows it with the setting off and before the default policy with it on, its own policy comes first, another type is unaffected; the label and "Used by"; deleting clears it; a database saved and loaded keeps it; and the lifter takes a trip under it. The others: create, default, `SetDefaultPolicy`, deleting refused for a living mech and clearing a dead one's; the plan drops a disallowed upgrade and adds an allowed one in the same trip |
| `operations` | `operations_point_budget`, `operations_exclusions`, `operations_removals_run_first`, `operations_linked_storage_only` | `WantedOperations` called directly |
| `ai` | `ai_no_policy_no_trip`, `ai_unpowered_no_trip`, `ai_default_for_unassigned`, `ai_interval`, `ai_end_to_end`, `ai_stock_gone_on_arrival` | Trips through the think tree, plus `JobGiver_OptimizeUpgrades` called directly where the think tree can't show the decision |
| `levels` | `ai_upgrader_on_other_level`, `ai_own_level_first` (also `ai`) | With MultiFloors and a level above (`UpperLevel`): with the only stocked upgrader upstairs, the status names it with no blocker, and the mech takes the stair job aimed at it, then heads in on the level, and the upgrader's inspect pane lists it as on its way. With the same stock on both levels, `UsableBy` lists the ground's first and the trip goes there |
| `player` | `player_insert_dialog`, `player_insert_no_dialog` | A player-ordered insert (`upgrader.OrderForceTarget(mech)`, as MU's gizmo and float menu do) with the dialog setting on and off |
| `ui` | `ui_policy_dialog`, `ui_preview_matches_operations`, `ui_preview_skips`, `ui_load_upgrade_set`, `ui_share_policies`, `ui_mech_gizmos`, `ui_upgrades_status`, `ui_upgrader_inspect`, `ui_upgrader_no_storage`, `ui_status_unusable_upgrader`, `ui_alert_not_in_stock`, `ui_dialog_defaults`, `ui_use_default_confirmation` | The logic behind the UI, not its drawing: the dialog's starting policy, mech type, "Used by" and hidden filters (the dialog is only constructed), the preview against the upgrader's real picks and its skip reasons, loading an upgrade set, policies copied and pasted as text (round trip, unknown upgrades, taken labels, bad text, and the clipboard options when the game's clipboard works), the gizmos and "Check upgrades" (disabled with a reason when there's nothing to do), the Mechs tab status and tooltip, an unpowered upgrader not counted (with the blocker, the gizmo and the blocked alert), the not-in-stock alert and its setting, the upgrader's inspect text, and the warning before using the default policy |
| `ranking` | `ranking_conflicts`, `ranking_points`, `ranking_unranked_last`, `ranking_move`, `ranking_saved_and_copied`, `ranking_replace`, `ranking_replace_not_for_points` | The ranking decides conflicts (in the operations and the preview) and the point budget; unranked upgrades go last by defName; `Move` as dragging calls it, with an unshown ranked upgrade keeping its place; the ranking and the replace setting survive a save and load (through `Scribe` to a temporary file) and `CopyFrom`; replacing happens only with the setting on and the better upgrade in stock, removes last, shows as "replacing" in the status, and doesn't swap back once done; and a mech over its points with nothing better in stock loses nothing |
| `settings` | The scenarios that change a setting | Settings are static and saved to the profile's config, so each of these restores the setting in a `finally` |

How the scenarios are built:

- **The site:** a powered auto upgrader facing south at the origin, and a storage 4 cells east (or 14, outside its 11.9-cell link range). With them, a drafted mechanitor and a lifter they oversee, with the lifter's generated upgrades removed. The lifter has 4 upgrade points.
  - The `Stage` helpers used are `Build(..., powered: true)`, `Mechanitor` and `ControlledMech`.
  - Power is forced on, because a building on no power net keeps whatever power state it's given.
- **Upgrades are picked at runtime:** from MU's defs that come as items and that `CanAdd` accepts for the lifter, in defName order.
  - `TwoCompatible` gives two that fit together. On the current MU these are `MU_CargoCell_Double` (wanted) and `MU_ChemfuelMiniBurner` (unwanted).
  - The exclusion scenario finds two that share a tag: `MU_CargoCell_Double` and `MU_CargoCell_Small`.
  - This way the scenarios don't depend on MU's content staying the same.
- **Policies** made by a scenario are removed afterwards, and the policy list is restored, because the world keeps them.
- **Only one scenario relies on MU doing the work:** `ai_end_to_end`, as agreed with the user. It covers the mech going in with no dialog, the item leaving storage, waiting out the fabrication time (2500 ticks per upgrade point), the swap, and the removed upgrade going back into storage.
- **Storage can only be tested as unlinked:** MU's storages have no power comp, so a linked storage is always active. Only "unlinked" can be tested, not "inactive".

**To look at the UI**, start the windowed `mechupgradesui` profile and call `ordo/stage_mechupgradesui`. It leaves a site standing: an auto upgrader with a stocked storage, a mechanitor, a lifter on a "Lifter loadout" policy that wants a change, and a lifter with no policy. It adds a policy to the world, so don't save afterwards. The showcase stages its own sites; see below.

**Results:**

- 2026-12-13, after policy sharing: 35/35 on `mechupgradesui-headless` (the two `levels` scenarios skip), no errors. The game's clipboard round-trips headless, so `ui_share_policies` also ran the menu's copy and paste options. The "Load or share..." menu wasn't opened by eye.

- 2026-11-14, after BlueprintMaterials' changes to the shared `Stage` (selection cleared in cleanup, blueprints and frames removed): 34/34 on `mechupgradesui-headless`, in about 7 s.
- 2026-11-14, after ranking: 34/34 on `mechupgradesui-headless`, in about 4 s. The dialog's ranked list, drag handles and checkbox were checked by eye on the windowed profile. A real drag wasn't: RimBridge can only drag on the map. `ranking_move` covers what a drop does.
- 2026-11-14, after the second UI pass: 27/27 on `mechupgradesui-headless`, in about 3 s. On the windowed profile, the policy dialog opened from a lifter was checked by eye: "Used by", the mech type preset, and the lifter's own section with its adding, skipped and removing lines. The alerts and the red and yellow markers were only checked by scenario.
- 22/22 on `mechupgradesui-headless`, in about 7 s, after the first UI pass.
- Before the UI work: 15/15 headless, three runs in a row of about 3.5 s each, and 15/15 on the windowed `mechupgradesui`, in 67 s.
- SillyAnimalThings still passed 49/49 with the shared `Stage` and runner changes this suite needed.
- The UI was checked by eye on the staged site: the Mechs tab marker, the dialog with its preview, and the gizmos. The tooltips weren't hovered; the `ui` scenarios check their text.

Every behaviour scenario was seen to fail with a fault planted by hot reload, in three batches, and each batch failed exactly the scenarios it targeted:

| Fault | Failed |
|---|---|
| No point budget check | `operations_point_budget` |
| `CanAdd` checked against the kept upgrades only, not the ones being added | `operations_exclusions` |
| Removals inserted first | `operations_removals_run_first` |
| Every storage on the map offered, linked or not | `operations_linked_storage_only` |
| `UpgradesToKeep` keeps everything (before it moved into `UpgradePlanner.Plan`) | `policy_keep_and_want`, `operations_removals_run_first`, `ai_end_to_end` |
| The planner ignores the ranking, and replaces even when nothing outranks (one build, 2026-11-14) | `ranking_conflicts`, `ranking_points`, `ranking_replace`, `ranking_replace_not_for_points` (the other three ranking scenarios test `UpgradePolicy`, which wasn't faulted) |
| `TryDelete` ignores living mechs | `policy_database` |
| Default policy always used / never used | `ai_no_policy_no_trip` / `ai_default_for_unassigned` |
| `nextApparelOptimizeTick` never set | `ai_interval` |
| Job giver skips `CanAcceptPawn` (power) | `ai_unpowered_no_trip` |
| Dialog never / always shown | `player_insert_dialog` / `player_insert_no_dialog`, `ai_end_to_end` |

- `patches_applied` only checks wiring, so it wasn't faulted.
- `ai_unpowered_no_trip` at first passed with its fault planted. Vanilla's enter job drops a trip to an unpowered building at once, so no trip is ever seen. It now also asks the job giver directly.

## History

- **2026-12-24, the policy library.** Policies can be saved outside any save, in the mod settings, and added to any game. New games (and a save the mod is added to) start with them, so the library is the player's default set. 37/37 on `mechupgradesui-headless` (the two `levels` scenarios skip), no errors. The settings window's list and the new menu entries weren't looked at by eye, and `policy_library` wasn't seen to fail against a broken build.

- **2026-12-24, a default policy for each mech type.** In the policy dialog, with a mech type chosen, a policy can be made the default for that type. That type's mechs without a policy follow it, ahead of the default policy and whether or not "use the default policy" is on. The menus label them "Default (<policy>)". Copying to the clipboard doesn't carry type defaults; the policy library (above) does. 36/36 on `mechupgradesui-headless` (the two `levels` scenarios skip), no errors. The checkbox wasn't looked at by eye, and `ai_type_default` wasn't seen to fail against a broken build.

- **2026-12-13, sharing policies.** "Load upgrade set..." became "Load or share...", a menu that also copies this policy or every policy to the clipboard as one line of text and pastes policies from it as new ones (`PolicySharing`), to carry them into another save or give them to someone.

- **2026-12-29, fixed in the MultiFloors fork: mechs climbed to an upgrader on another level and didn't go in.** Since 2026-12-26 the fork only let a pawn enter a machine that had been told to wait for them, which holds for a player's order but not for a mech's own trip. `ai_upgrader_on_other_level` caught it.
- **2026-11-22, MultiFloors.** Auto upgraders on other levels are used, through the stairs (Dependencies, above). 36/36 on `mechupgradesui-multifloors-headless`, and 34/34 on `mechupgradesui-headless`, where the two `levels` scenarios skip. Neither was seen to fail against a broken build.

- **2026-11-14, ranking upgrades.**
  - Each policy has a ranking, dragged in the dialog's preview. It decides what fills a mech's points and which of two conflicting upgrades it gets, instead of defName order. Unranked upgrades still go by defName, so existing policies pick as before.
  - "Replace lower-ranked upgrades", per policy and off by default: a mech has an allowed upgrade removed to make room for a higher-ranked one in stock. The status shows it as "replaced on its next trip".
  - `UpgradesToKeep` and `WantedUpgrades` were folded into `UpgradePlanner.Plan`, which every caller now uses.

- **2026-11-14, a second UI pass.**
  - Fixed: the status counted every auto upgrader on the map, so the Mechs tab and tooltips could promise a trip to an unpowered or unreachable one. It now uses the job giver's own test, and says what's blocking.
  - Two alerts (upgrades not in stock, policy can't be applied), each with a setting.
  - "Check upgrades" is disabled with the reason when a check would do nothing. The Mechs tab marker also shows blocked (red) and not in stock (yellow).
  - The policy dialog shows who uses the policy, the opened-for mech's own changes, and starts on a sensible mech type, with the colony's types first in the dropdown.
  - The upgrader's inspect pane flags a missing storage, and lists mechs on their way or with changes waiting.
  - Turning on "use the default policy" asks first. The About description was rewritten for the current features.

- **2026-11-13, policy tooltips and a showcase.**
  - Hovering over a policy lists each upgrade and its state for that mech: installed, added on the next trip, wanted but not in stock, skipped (with the reason), or removed on the next trip. This works on the Mechs tab's policy cell, on each policy in the policy menus (so you can compare before picking), and on the policy gizmo.
  - The upgrades column's tooltip uses the same list.
  - `ui_upgrades_status` checks the states, including under a policy the mech doesn't have.
  - Three showcase clips were recorded, after generalising the showcase tools to clips that aren't about an ability.

- **2026-11-13, UI improvements.**
  - The policy dialog:
    - MU's tier filters and the hit points slider are hidden. They were shown, and did nothing.
    - The mech type selector moved from beside the title to above the filter, as "Show upgrades for".
    - Opened from the column header, the dialog starts on the default policy instead of "No policy selected".
    - It has a preview column and "Load upgrade set...".
  - Elsewhere:
    - Mechs get a policy gizmo and a "Check upgrades" gizmo.
    - The Mechs tab's upgrades column has a pending-change marker and a tooltip.
    - The auto upgrader shows its storages and stock.
  - The point-and-`CanAdd` loop moved from `WantedOperations` into `UpgradePlanner`, so the preview and status can't drift from what the upgrader does.
  - Not done, because it changes how the mod picks upgrades: letting players rank upgrades instead of using defName order.

- **2026-11-13, fixed: an autonomous trip with nothing left to do waited behind MU's dialog.** If the stock was gone by the time the mech arrived (another mech took it, or someone hauled it away), `TryAcceptPawn` fell back to MU's `base.TryAcceptPawn`. That put the mech in and opened the configure dialog, so it sat in the upgrader until someone answered. Now a trip that isn't player-ordered and has nothing to do doesn't go in. A player-ordered insert with nothing to do still opens MU's dialog. Covered by `ai_stock_gone_on_arrival`, which failed before the fix.

## Showcase

Four clips in `tools/BridgeTools/Showcase/MechUpgradesUiShowcase.cs`, all with the UI on screen:

| Clip | Frame | What it shows |
|---|---|---|
| `policy_dialog` | Middle | The dialog opened from a lifter. Upgrades are ticked one by one: the double cargo cell, then the small cargo cell (skipped in the preview as conflicting), then the mini-burner. A powered upgrader with both in stock stands behind the dialog, so the lifter's own section shows them being added. The dialog pauses the game, so the clip waits with `ShowcaseStage.Hold` (real time) |
| `mechs_tab` | Window | The Mechs tab with two lifters. The second is given the policy, and its pending-change marker appears |
| `policy_tooltips` | Window | RimBridge's virtual cursor (`ShowcaseStage.Hover`) over the first lifter's policy cell, then its upgrades cell: the tooltips list the double cargo cell added, the small cargo cell skipped as conflicting, and the mini-burner removed. Then the second lifter's policy menu opens at the cursor, and each option's tooltip is shown in turn: no policy, "Lifter loadout", and "Burner kit", which wants a mini-burner nobody has in stock |
| `upgrade_trip` | Window | A lifter with a mini-burner and a policy allowing only the double cargo cell, which is in stock. It walks to the upgrader, and comes out with the cargo cell, while MU's upgrades tab shows the change. Each operation's fabrication time is cut to 60 ticks, and the caption says so |

To record: start `mechupgradesui-showcase` and call `ordo/record_showcase` with `mod: Ordo.MechUpgradesUi` and an `outputDirectory` such as `tools/BridgeTools/videos/mechupgradesui`. Then run `make_showcase.ps1 -OutputDirectory <that folder> -ModName 'Mech Upgrade Policies'`. Recording takes about a minute.

- The showcase profile's save is a copy of the `mechupgradesui` one. Its original, copied from SillyAnimalThings, is kept as `autostart.rws.old-sillyanimalthings`.
- Tooltips are filmed with RimBridge's virtual cursor; see `policy_tooltips`.
- Last recorded on 2026-11-14. Frames from each clip were checked, including each tooltip in `policy_tooltips`. RimBridge draws a large white arrow as its cursor marker, which shows in that clip.

## Next steps

- **Showcase the ranking:** a clip dragging an upgrade up the ranked list. RimBridge's virtual cursor can't hold a mouse button through the showcase's API, so it needs a press-move-release added to `ShowcaseStage`, or the clip can call `UpgradePolicy.Move` on screen instead.
- **Stock shared between mechs:** each mech's status counts an upgrader's stock as if it were the only one using it, so two mechs can both show "added on its next trip" for one item.

## Notes

- `ApplyOperations` takes the item out of storage with `innerContainer.Remove`, so it doesn't destroy it. The upgrade object moves to the mech, which is what MU's own dialog does too.
- An upgrade whose def has no `linkedThingDef` is never kept, because the filter can't allow it. MU's `DoOperation` then just drops it. I haven't checked whether MU has any such defs that a player mech can get.
- Draw an upgrade's icon from `def.linkedThingDef.uiIcon`, not `MechUpgradeDef.uiIcon`. MU's field is typed against a Unity assembly the build can't resolve (CS0012).
- MU's upgrader ejects its occupant if the mech stops being overseen (`OverseerSubject.State` isn't `Overseen`), so a test mech needs its mechanitor for the whole stay.
