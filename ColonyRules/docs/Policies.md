# Policies

A part of [Colony Rules](../README.md), and the mod Policy Things (`Ordo.PolicyThings`) until 2027-01-01. Four features:

- **Loading policies** (`src/Policies/Loading`, namespace `Ordo.PolicyThings`): what haulers keep a shuttle loaded with.
- **Apparel policy exceptions** (`src/Policies/Apparel`, namespace `Ordo.PolicyThings`): items in an apparel policy with their own quality, hit points and toggles.
- **Drug groups** (`src/Policies/Drugs`, namespace `Ordo.DrugPolicyUi`): the drug policy window by group. This was a mod of its own, Grouped Drug Policies (`Ordo.DrugPolicyUi`), until 2026-12-28.
- **Default policies** (`src/Policies/Defaults`, namespace `Ordo.PolicyThings`): with 1trickPwnyta's Defaults, the policies new games start with, set from the four policy windows.

**The drug part keeps its old namespace and translation keys.** Saves name `Ordo.DrugPolicyUi.GameComponent_DrugGroups`, `DrugGroups.xml` and the settings file name classes in it, and renaming them would lose groups. At the first start `PolicyThingsMod.ImportDrugGroups` reads the old mod's `Mod_DrugPolicyUi_DrugPolicyUiMod.xml`, which stays as it is. The two mods are marked incompatible.

Dependencies: Harmony. Loading policies need something to load: Odyssey's passenger shuttle, or modded craft built like it. MultiFloors is optional.

## Loading policies

Started 2026-12-28, to replace picking every weapon and piece of apparel below excellent by hand in the load window before each sales trip. The nearest mods: Transporter Loadouts (a fixed list of counts that isn't topped up once loading starts) and Auto Cargo (a filter and mass limit per shuttle).

### What the player gets

- A **Loading policy** button on a shuttle: pick one, pause it, or manage them. It applies to every selected shuttle.
- A policy is an item filter (quality, condition, special filters), plus **Only take items in storage** (on), **Leave free for people** (100 kg) and **New shuttles start with this policy**.
- A starter policy in every save, "Sell gear below excellent": apparel and weapons from awful to good, less what no trader takes (biocoded, tainted). No shuttle uses it until it's picked.
- It loads at home only, on any level of it. The policy stays with the shuttle through a flight.
- **Unload or Cancel load pauses it** until the next launch, or Resume in the menu.

### How it works

| Part | Where |
|---|---|
| The policy | `LoadingPolicy.cs` |
| The save's policies, the starter, the one for new shuttles | `LoadingPolicies.cs` (a game component) |
| A shuttle's policy, its button, and keeping the load list | `CompLoadingPolicy.cs`, added by `mod/Patches/Transporters.xml` |
| What to load now | `LoadingPlan.cs` |
| The window | `Dialog_ManageLoadingPolicies.cs` |
| Pausing on unload, quiet messages, and haulers giving up what's no longer allowed | `LoadingPatches.cs` |

- **It only writes the transporter's `leftToLoad`.** The game's own haulers do the rest, and the MultiFloors fork's from other levels. Every 250 ticks, and right after an edit, the comp takes its entries off and makes them again, so an item that was used, forbidden or ruled out just drops off.
- **Haulers already on their way** are checked too: the game's job doesn't look at the list again once it has started, so an item upgraded after the hauler set out (Vanilla Psycasts Expanded's quality psycast) was still loaded. `MakeNewToils_Postfix` fails the job when the policy no longer allows its item (`CompLoadingPolicy.Refuses`), and remakes the list so nobody is sent for it again. What the player asked for in the load window is still brought.
- **The player's own entries** (from the load window) are left alone and count towards the mass. The comp remembers the entry objects it made (`made`), and their things (`ours`) to know them after a save. Things alone don't do: `Pawn_CarryTracker` adds the part of a stack a hauler splits off to the entry, and a used-up stack's id, and so its hash, is reset. Either way the entry looked like the player's, stayed on the list and was counted twice. `loading_counts_add_up` hauls the same steel with 24 random haulers to catch that.
- **Mass:** cargo stays under the capacity less the free mass; with people aboard, everything stays under the capacity. What haulers are already carrying is counted first, then items by market value per kg, so the best go when not all fit.
- **Only spawned items**, so it never empties outfit stands or bookcases, which the game's load window does list.
- **Messages:** "finished loading" and "can't load more" stay quiet while only the policy's entries are left, since the list is always being added to. They still come for the player's own.
- **Which transporters:** those loaded on their own (`max1PerGroup`) that can be added to while loading. Transport pods are loaded in groups and used up by a launch, so a policy on one has nothing to stay on.
- **Other levels** only with the MultiFloors fork (`TransportersAcrossLevels`), as nobody would bring the items otherwise.

### Testing

Profiles: `policythings` and `policythings-headless`; `policythings-multifloors-headless` for `loading_other_levels`. Suite `loading` in `tools/BridgeTools/Scenarios/ColonyRulesPoliciesLoadingScenarios.cs`; `loading_old_drug_groups` is in `setup`.

`ordo/stage_loadingpolicy` places a shuttle with the starter policy beside knives of every quality (`window: true` opens the policy window). Wait for a save to finish loading before calling it.

**Results, 2026-12-29, with haulers rechecked:** all 33 of the mod's scenarios pass, `loading_upgraded_on_the_way` among them. `carry_group_count` failed once because its random colonist started out carrying drugs; since then every test colonist is the same one (`TestColonist`).

**Results, 2026-12-28:** 26 of 26 pass (25 on `policythings-headless`, with the 13 drug scenarios among them, and `loading_other_levels` on `policythings-multifloors-headless`). In the windowed profile the button and the window were checked by screenshot, and a save made halfway through loading carried on after it was loaded. Not yet checked: a real flight there and back (`loading_unload_pauses` only despawns and respawns the shuttle as a launch does), the window with Allowed Things' panel, and the player's whole mod list.

### Open questions

- Keeping some of an item at home (such as 100 medicine) before the rest is loaded.
- Transport pods, by giving the policy to the launcher.

## Apparel policy exceptions

Added 2026-12-29, so a policy that is otherwise excellent only can still allow good quality for some items.

### What the player gets

- **+ Exception** over the filter in the apparel policy window. An exception is a filter of its own: the ticked items follow its quality, hit points and toggles instead of the policy's. It starts with nothing ticked and the policy's conditions.
- An exception can be looser or stricter than the policy, and its items are allowed whether or not the policy ticks them. If two have the same item, the first counts.
- Exceptions are saved in the policy and copied with it.

### How it works

| Part | Where |
|---|---|
| Exceptions by policy, the decision, saving and copying | `ApparelExceptions.cs` |
| Patches | `ApparelPatches.cs` |
| The row of buttons in the window | `ExceptionTabs.cs` |

- **Only `JobGiver_OptimizeApparel.TryGiveJob` is changed**: a transpiler replaces its two `ThingFilter.Allows(Thing)` calls (what to take off, what to put on). `ThingFilter.Allows` itself is a hot path and isn't patched. No other game code checks a thing against an apparel policy. If the patch fails, the window doesn't offer exceptions.
- **The policy's own filter is never changed**, so without the mod it applies to every item again.
- **The window** still calls the game's filter panel, given the picked exception's filter and a panel state of its own, so Allowed Things' panel works as is.
- They're saved inside the policy as `ordoExceptions`, and only when there are any.

### Limits

- Auto Arm lists weapons in apparel policies (unless Tweaks splits weapon policies). It reads the policy's own filter, so weapons ticked in an exception do nothing.
- Better Policies' saved policy files hold only the filter, without exceptions.
- TD Find Lib's "outfit allows" query looks at the policy's own filter.

### Testing

Suite `apparel` in `tools/BridgeTools/Scenarios/ColonyRulesPoliciesApparelScenarios.cs`. Profiles `policythings-mods` and its `-headless` twin add the mods that change the window: Allowed Things, Auto Arm, Better Policies and Defaults. `ordo/stage_apparelexceptions` opens the window (`pick` for the exception, `exceptions` for how many).

**Results, 2026-12-29:** all 32 of the mod's scenarios pass (31 on `policythings-mods-headless`, `loading_other_levels` on `policythings-multifloors-headless`). In the windowed profile, the window was checked by screenshot with Allowed Things' panel: an exception picked, the row wrapping with five, and + Exception and delete clicked. Not yet checked: the original filter panel, and the player's whole mod list.

## Default policies

Added 2026-12-31. Needs 1trickPwnyta's Defaults (`defaults.1trickPwnyta`), and has a setting (on).

A line at the bottom of the apparel, food, drug and reading policy windows says whether the policy is as in new games:

- **Add to defaults** or **Set default** (its tooltip lists what changes), and **Reset** to go back to the default.
- **Use for...** ticks who starts with it: new colonists, children, slaves, guests. Picking someone for a policy that isn't a default adds it.

How it works:

- A policy goes with the default of the same name, as in Defaults. A renamed policy is a new one.
- `DefaultPolicyRow` is a first-priority prefix on each window's `DoContentsRect` that takes the bottom 30 px, before the exceptions' and drug groups' prefixes. Not in Defaults' own windows, which derive from the game's.
- `PolicyDifferences` compares filters, exceptions and drug entries. Drugs in a group are compared by the group's settings.
- Defaults are updated in place with `CopyFrom`, as Defaults' assignments point at the policy objects.
- **`SavePatches` is applied from the mod's constructor.** Defaults reads its policies in a startup class that runs before ours, then writes them back at once, so exceptions and group settings in a default were lost at every start.

Suite `defaults` in `ColonyRulesPoliciesDefaultsScenarios.cs`, on `policythings-mods`. All 40 of the mod's scenarios passed on 2026-12-31, and the four windows were seen on screen. An exception put in a default policy in Defaults' settings file was still there after two starts of the game; the same for drug groups wasn't tried.

## Drug groups

It groups similar drugs in the drug policy window, so a schedule like "one confection every 3 days" is set once for the whole group and **counts any member**.

Started 2026-12-21 as our own take on HICON's [Drug Policy Groups](https://steamcommunity.com/sharedfiles/filedetails/?id=3841646604) (`HICON.DrugPolicyGroups`, decompiled in `C:\Users\Ben\RimWorldDecompiled\mods\hicon.drugpolicygroups`). What this one adds: ready-made groups from XML, matched by name or chemical; editing groups in the policy window itself; switching members off per policy; a tolerance limit of its own; and a readout of when each group is next due. Both mods store group settings by copying them into the members' entries, so either is safe to remove.

### What the player gets

- **A group row** in each policy with the game's columns (carry count, addiction, recreation, scheduled, frequency, mood and recreation thresholds) plus **Only if tolerance below**. They apply to every member.
- **One cooldown:** members are timed on the group's records added together. A beer today blocks a joint today when the group is every 2 days, and a beer plus a joint make two doses of a twice-a-day group.
- **Pick order:** pawns take the group's first member that's due and in reach, but one they already carry beats one that's a walk away. Members are dragged into order by the handle on their row, which is shared by every policy.
- **Members on and off per policy:** a member switched off is never scheduled, used for recreation or carried in that policy.
- **Group carry count:** keep N of the group's drugs, of any kind, in inventory, first members first.
- **Tolerance limit:** a member isn't taken, on schedule or for recreation, while the pawn's tolerance to it is at or above the limit. Another member is taken if one is due.
- **Assign tab readout:** hovering a pawn's drug policy lists each scheduled group: due now, tomorrow or in N days (or N of M today), the last member taken and when, and any member skipped for tolerance.
- **Editing:** "New group" in the toolbar, a + on every ungrouped drug (into a group or a new one), an × on every member to take it out, and rename and delete buttons on a group row while hovered. A search box and Expand/Collapse all.

### Groups

Ready-made groups are `Ordo.DrugPolicyUi.DrugGroupDef`s in `mod/Defs/DrugGroups.xml`. Members are defNames resolved silently, so no `MayRequire` is needed. A group with no loaded member doesn't show. A def can also take every drug with given chemicals (`chemicals`), after its listed ones, minus `exclude`. A drug belongs to one group at most: the one with the lowest `order` claims it.

| Group | Order | Members | Mods |
|---|---|---|---|
| Confections | 10 | simple, fine, lavish, gourmet | VCE Bakery |
| Desserts | 20 | simple, fine, lavish, gourmet | Vanilla Cooking Expanded |
| Coffee | 30 | hot, iced, latte, mocha, espresso romano, mint, dalgona, pumpkin spice, Irish, yuenyeung, cannibal | VBE, VBE Coffees and Teas |
| Tea | 40 | tea, breakfast, green, earl grey, lemon, mint, masala chai, noon chai, kombucha, Alpha Crafts' two kombuchas | VBE, Coffees and Teas, Alpha Crafts |
| Soft drinks | 50 | soda, lemonade, cider (VBE's has no alcohol), energy drink | VBE, Coffees and Teas |
| Cocktails | 55 | simple, fine, lavish, gourmet | VBE |
| Alcohol | 60 | beer, then every drug with the `Alcohol` chemical except Alpha Memes' two corpse rums | any |
| Tobacco | 70 | cigarettes, cigars, pipe tobacco, then every drug with `VBE_Tobacco` | VBE, Alpha Crafts |
| Light drugs | 80 | smokeleaf joint, psilocap, psychotropic fungus, red tear, psychite tea | Core, Odyssey, Alpha Biomes, VAE Beasts |

Chosen from a survey of every drug in the author's mod list (2026-12-21). Coffee is listed rather than taken by chemical because `VBE_Caffeine` also covers the energy drink. The VBE teas have no chemical. Psychite tea stays out of Tea as a drug of its own. Cocktails (2026-12-21, from a scan of the live game's 123 policy drugs) are tiered like confections and give far more recreation than other alcohol (0.35 to 0.95 against beer's 0.17), so they get their own group, ordered before Alcohol so its chemical doesn't take them. Alpha Memes' corpse rums are for cannibal ideoligions and stay ungrouped. Light drugs (2026-12-21) are the drugs taken for a high, where one should rule out the others that day; each but psychite tea builds its own tolerance, so rotating keeps them low. It isn't the game's Social category, which covers 86 of the live game's 123 drugs, coffee and confections among them. Ambrosia stays out, being rare and kept rather than scheduled.

**The player's changes** are saved in the mod's settings (`DrugGroupsSettings`), shared by every save, as changes on top of the defs: a `SavedGroup` per changed or player-made group, with its members in order, the def members taken out (`removed`), a new label and `deleted`. A def member that isn't in `members` or `removed` joins after the listed ones, so an alcohol added to the game later still joins Alcohol. Player-made groups have ids `Custom_<n>`. "Reset all groups to defaults" in the settings forgets every change.

### Dependencies

- **Hard:** Harmony.
- **DLCs:** none.
- **Integrations:** none by code. The ready-made groups name drugs from VBE, VBE Coffees and Teas, VCE, VCE Bakery and Alpha Crafts, all optional.

### How it works

| Part | Where |
|---|---|
| Group defs and the default members | `src/Policies/Drugs/DrugGroupDef.cs`, `mod/Defs/DrugGroups.xml` |
| The groups as they stand (defs plus saved changes), by drug index, and every edit, saved at once | `src/Policies/Drugs/DrugGroups.cs` |
| Saved changes | `src/Policies/Drugs/DrugGroupsSettings.cs` |
| Per-policy group settings (`GroupSettings`), kept in a `ConditionalWeakTable` by policy, saved inside the policy as `ordoDrugGroups`, copied with it, and **synced into the members' own entries** | `src/Policies/Drugs/PolicyGroups.cs` |
| Shared cooldown, pick order, tolerance limit | `src/Policies/Drugs/Scheduling.cs` |
| Group carry | `src/Policies/Drugs/Scheduling.cs` (`GroupCarry`) |
| The window | `src/Policies/Drugs/PolicyWindow.cs` |
| The Assign tab readout | `src/Policies/Drugs/CooldownReadout.cs` |
| Game component, patches | `src/Policies/Drugs/DrugPatches.cs` |

- **Syncing into entries** is what keeps everything else working. Each member's `DrugPolicyEntry` gets the group's schedule, thresholds, addiction and recreation flags (recreation only for pleasure drugs; neither for a member switched off), so the game, Common Sense's mood check and any other mod read sensible per-drug settings, and a save without the mod keeps them. The group's carry count goes on its first enabled member's entry alone, for the same reason. Sync runs after every edit, for new policies (`MakeNewDrugPolicy`, `NewDrugPolicyFromDef`), on copy, after any group change (every policy), and once a game is up (`GameComponent_DrugGroups.FinalizeInit`).
- **A policy that hasn't seen a group** starts its settings from the member's entry that's scheduled, else the first in use (scheduled, recreation or carried), else the first. Members the policy wasn't using start switched off, so the vanilla Social drugs policy, which allows beer for recreation, doesn't start pawns drinking every other alcohol.
- **Scheduling** (postfixes on `Pawn_DrugPolicyTracker`): `AllowedToTakeScheduledNow` adds the tolerance limit and checks the day count on the group's records (`GroupIntake`: today's doses summed, the latest dose). `ShouldTryToTakeScheduledNow` redoes the game's time-of-day logic on the same records. Pawns keep no new save data: the group's records are the members' own `drugTakeRecords`.
- **Pick order** (postfix on `JobGiver_TakeDrugsForDrugPolicy.TryGiveJob`): the game takes the first due drug in the policy's own list. The postfix swaps in a carried member that's due, if the game's pick isn't carried, or else the group's first member before the pick that's due and found. It calls the game's `FindDrugFor`, so patches on that (OdysseyPatch's shuttle food) still apply. **It doesn't reorder the policy's entries**, unlike HICON's, so Drug Policy Fix's alphabetical sort doesn't undo it.
- **Recreation** (postfix on `JoyGiver_Ingest.CanIngestForJoy`): the tolerance limit only. `JoyGiver_SocialRelax` picks drugs without that method, so the limit doesn't stop a drug offered at a social relax.
- **Carry:** the game's own carrying is off for grouped drugs (`AllowedToTakeToInventory` false; `IngestAndTakeToInventoryJob` takes no extras). `JobGiver_MoveDrugsToInventory`'s `GetPriority` and `TryGiveJob` postfixes top up the first group that's short, from its first enabled member found, when the game has nothing of its own to carry. Unlike the game, a group carries whether or not it's scheduled.
- **The window** replaces `Dialog_ManageDrugPolicies.DoContentsRect` with a prefix, and draws ungrouped drugs itself in the same columns, so it doesn't call the game's `DoEntryRow`. **Yayo's Combat** replaces `DoEntryRow` when its ammo option is on, to list ammo, medicine and food too; those rows would show here as plain rows without its narrower columns. The author's game has ammo off.
- **Reordering** uses `ReorderableWidget`, a group per group's member rows, registered in every repaint whether on screen or not. A mouse-down reaches it only over the drag handle, so checkboxes and buttons in the row still work.

### Testing

**Profiles:**
- `policythings`: Harmony, Core, Biotech, Odyssey, RimBridgeServer and the mod. Core has few drugs (beer, smokeleaf, psychite tea and the hard drugs), so scenarios make their own groups. Biotech only because the copied save has it.
- `policythings-headless`: the same with no window.

**Suites** (`tools/BridgeTools/Scenarios/ColonyRulesPoliciesDrugScenarios.cs`): `setup`, `groups`, `policy`, `schedule`, `carry`, `ui`. Each puts the saved settings back and deletes its own policy.

**Results, 2026-12-21, after adding Cocktails, Light drugs and the corpse-rum exclusion:** 13 of 13 pass on `drugpolicyui-headless`, no errors or warnings logged; `setup_defs_and_patches` now also checks the nine groups, Cocktails ordered before Alcohol, the corpse rums excluded, and Light drugs holding Core's smokeleaf first and psychite tea.

**Results, 2026-12-21:** 13 of 13 pass on `drugpolicyui-headless` and `drugpolicyui`, no warnings or errors logged. The first run failed three: two test mistakes, and a real bug where a carried member lost to the group's first member on the floor when the game had picked that one. In the windowed profile the window was opened from the Assign tab and checked by screenshot: the Alcohol group row with the tolerance column, the ungrouped list with + buttons, expanding a group, member rows (drag handle, on/off, "Uses the group's settings", remove), adding a drug to a group from the + menu, and "New group with…" opening the rename dialog. That caught two more, both fixed and now in `groups_ready_made_changes`: a drug added to an unchanged ready-made group went first instead of last (its first saved change started from an empty member list), and the + menu listed ready-made groups with nothing loaded. Not yet checked: dragging with the real mouse, the readout tooltip by hand (the test map has no colonists), and the ready-made groups with their mods loaded.

### Open questions

- A profile with VBE, Coffees and Teas, VCE and the Bakery, to check the ready-made groups resolve and the window with real groups.
- Whether a newly added member should start switched off in policies where it wasn't in use, as members do when a policy first sees a group. Today it takes the group's settings.
- Group order can't be changed in game; it follows the defs, then player-made groups in the order they were made.
