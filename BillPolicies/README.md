# Crafting Policies (BillPolicies)

Reusable crafting policies for production bills, in the style of apparel and drug policies. A policy is a named set of bill settings. Every bill under it shares those settings, except the ones the policy keeps per bill. The target count is per bill by default, so one policy can say "do until X, normal to legendary, count equipped, crafting 6 to 20" for a power saw kept at 3 and a helmet kept at 10.

- Package ID `Ordo.BillPolicies`, namespace `Ordo.BillPolicies`
- Needs Harmony. Optional, each found at runtime:
  - Better Workbench Management (`falconne.BWM`): its "Count when away" becomes a policy setting.
  - Everybody Gets One (`Memegoddess.EverybodyGetsOne`, with TD Find Lib): its person counter becomes a policy setting, and its per-person repeat modes are shared like any other.
  - Nice Bill Tab (`Andromeda.NiceBillTab`): its bill cards show the policy too.

## Using it

- **Bill window:** a **Policy** button at the bottom left of every production bill's window, beside Close. Its menu: None, each policy, *New policy from this bill...* (the new policy takes the bill's settings, then opens a rename box), and *Manage crafting policies...*. The button turns orange with "(!)" when one of the policy's settings can't go on this bill; the tooltip says which and why.
- **Bills tab:** each bill under a policy shows its name in small blue text: in vanilla rows after the bill's name, in Nice Bill Tab cards between the count and the +/- buttons. It's orange with "(!)" for a bill that can't take a setting. Clicking it opens the same menu as the button.
- **Manage window:** vanilla's `Dialog_ManagePolicies` (new, copy, rename, delete), with three pages for the selected policy:
  - **Settings:** every setting with an editor for the policy's value (the bill window's own widgets) and a **Shared** checkbox. An edit goes to every bill under the policy at once. *Save to library* and *Add from library...* are at the top.
  - **Bills:** the bills under the policy. A bill that can't take a setting is flagged "(!)" with the reasons. *Re-apply* (per bill, or *Re-apply to all*) gives a bill the policy's shared settings again; it's shown per bill only when it would change something. *Add bills...* opens a picker of every production bill on every map, by workbench: tick bills, or a whole bench, to put them under the policy or take them off. It has a search box and can hide bills under other policies.
  - **New bills:** which new bills start under this policy: any bill, by what the bill makes (apparel, weapons, meals, drugs, medicine, furniture and buildings, everything else), or by workbench. A workbench scope beats a product kind, which beats "Any new bill". Each scope belongs to one policy; ticking one takes it from another, which the page names. Vanilla's "make default" icon opens this page.
- **Copy and paste:** a pasted bill keeps the policy of the bill it was copied from, or none. It never gets a new-bill scope's policy.
- **Library:** *Save to library* keeps the policy in the mod's settings, shared by every save, without stockpiles or named colonists. *Add from library...* makes a new policy from an entry; it takes the entry's new-bill scopes only where no policy here has them. In the mod's settings, each entry can be deleted or marked *Add to new games*.
- **Everybody Gets One:** "Who counts as a person" is a setting, shared by default. Editing a bill's counter in EGO's editor changes it for every bill under the policy. Each bill gets its own copy, counting people on its own map. The manage window's button opens EGO's editor on the policy's counter.

## Design

| File | What it does |
|---|---|
| `BillSettings.cs` | `PolicyField` (the shareable settings, saved by name) and `BillSettings`. `BillSettings` reads the fields from a bill, compares and copies them, checks whether each can apply to a bill (`CanApply`, with a reason), applies them, describes them, strips game-only references for the library, and saves. `SlotGroups` lists, labels and saves stockpile/shelf references the way `Bill_Production` does. `Bwm` is the NoInlining adapter for BWM's `ExtendedBillDataStorage.CountAway`. |
| `Ego.cs` | NoInlining adapter for Everybody Gets One. It exports a bill's counter as TD Find Lib XML of a map-less copy, applies XML to a bill (`CloneForUseSingle` on the bill's map, as EGO's own paste does), describes counters, and opens EGO's editor. |
| `CraftingPolicy.cs` | A `Policy` subclass: `settings`, `perBill` (fields not shared; default repeat count, target count, unpause at), `newBills` (scopes) and `bills` (saved by reference). `NewBillScope` holds the scopes: `any`, `kind:<ProductKind>`, `bench:<defName>`. |
| `CraftingPolicies.cs` | The `GameComponent`: every policy and the bill → policy lookup. Assign, delete, share switching, `SetValue` (manage-window edits), `Reapply`, `Mismatches`, new-bill scopes, the sync, EGO counter watching, and adding library policies to new games. |
| `Patches.cs` | Postfixes. `Dialog_BillConfig.DoWindowContents` draws the button. `Bill_Production.Clone` + `BillStack.AddBill` carry policies across copy/paste and give new bills their scope's policy. `Bill_Production.Notify_IterationCompleted` marks a finished iteration's count drop as the game's, not the player's. |
| `PolicyTag.cs` | The policy name on bill rows. It postfixes `Bill.DoInterface` for vanilla rows and, when Nice Bill Tab is active, `NiceBillTab.TabBillsDrawer.DrawBillPreview`, found by name. Positions come from those methods' layouts. Nice Bill Tab's postfix gets `recipePreviewRect` after its body has shrunk it, which the screenshot confirmed. |
| `Dialog_ManageCraftingPolicies.cs`, `PolicyEditors.cs`, `Dialog_AddBills.cs` | The manage window and its pages, the per-field value editors, and the bulk bill picker. |
| `BillPoliciesMod.cs` | The library (`LibraryEntry`, `BillPoliciesSettings`) and its settings window. |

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

## Testing

Profiles (`~/.gabs/config.json`):

| Profile | Loads |
|---|---|
| `billpolicies`, `billpolicies-headless` | Harmony, Core, Odyssey (the copied save has it), RimBridgeServer, BillPolicies |
| `billpolicies-bwm`, `billpolicies-bwm-headless` | the same plus Better Workbench Management |
| `billpolicies-nicebilltab` | the same plus BWM and Nice Bill Tab |
| `billpolicies-billmods`, `billpolicies-billmods-headless` | BWM, Nice Bill Tab, TD Find Lib and Everybody Gets One: the player's bill mods together |

Suites in `tools/BridgeTools/Scenarios/BillPoliciesScenarios.cs` and `BillPoliciesManageScenarios.cs`:
- `setup`: patches, Nice Bill Tab's too when it's loaded
- `sync`: shared vs per bill, switching to shared, values that can't apply, finished iterations, edits in the manage window
- `bills`: copy/paste, new-bill scopes, the picker's list, mismatches and re-apply, deleted bills and policies
- `save`: policy round trip, the library
- `ego`: shared counter and editor round trip, per-person modes (skipped without EGO)
- `ui`: every window and page draws without errors

`ordo/stage_billpolicies` (`window`: `bill`, `manage`, `manage-bills`, `manage-new`, `picker`, `tab` or `none`) sets up a parka, a duster, a knife and a smelting bill (flagged, as it can't take "Do until X") under a "Gear" policy given to new apparel bills, plus an empty "Bulk" policy. Then it opens a window to look at.

### Results

- 2026-12-22, `billpolicies-headless`: 9/9 pass, no leaks.
- 2026-12-22, `billpolicies-bwm`: 9/9 pass, no leaks. Checked by screenshot: the Policy button sits at the bottom left of the bill window, clear of BWM's Count additional items / Count when away / Restrict workbench, and the manage window fits a 720p screen.
- 2026-12-22, second round (row tag, scopes, mismatches, manage page, picker, library, EGO):
  - `billpolicies-billmods-headless`: 16/16 pass, no leaks.
  - `billpolicies-headless`: 14 pass, 2 skipped (EGO not loaded), no errors from the mod.
  - Checked by screenshot in `billpolicies-billmods`:
    - Settings page with editors and the EGO counter row
    - Bills page with the smelting bill flagged
    - New bills page
    - the picker
    - Nice Bill Tab cards showing "Gear" between the count and the +/- buttons
  - Not yet seen on screen: the vanilla row tag (Nice Bill Tab replaces those rows when loaded), the library's settings window, and the bill window button in orange.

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
- 2026-12-24: with MultiFloors, the stockpile list takes in every level of a home, not just levels with a colonist on them at the time (`src/MultiFloorsLevels.cs`). Not yet tested in game.

## Open questions

- Should "suspended" be an optional shared setting, to suspend a whole policy at once?
- A stockpile per map for "Store in" and "Count in", so multi-map and MultiFloors colonies can share them.
- Nice Bill Tab's tag position is worked out from its layout constants; a change to its card layout would move it.
