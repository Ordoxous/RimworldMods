# DrugPolicyUi

Shows "Grouped Drug Policies" in game, package ID `Ordo.DrugPolicyUi`. It groups similar drugs in the drug policy window, so a schedule like "one confection every 3 days" is set once for the whole group and **counts any member**.

Started 2026-12-21 as our own take on HICON's [Drug Policy Groups](https://steamcommunity.com/sharedfiles/filedetails/?id=3841646604) (`HICON.DrugPolicyGroups`, decompiled in `C:\Users\Ben\RimWorldDecompiled\mods\hicon.drugpolicygroups`). What this one adds: ready-made groups from XML, matched by name or chemical; editing groups in the policy window itself; switching members off per policy; a tolerance limit of its own; and a readout of when each group is next due. Both mods store group settings by copying them into the members' entries, so either is safe to remove.

## What the player gets

- **A group row** in each policy with the game's columns (carry count, addiction, recreation, scheduled, frequency, mood and recreation thresholds) plus **Only if tolerance below**. They apply to every member.
- **One cooldown:** members are timed on the group's records added together. A beer today blocks a joint today when the group is every 2 days, and a beer plus a joint make two doses of a twice-a-day group.
- **Pick order:** pawns take the group's first member that's due and in reach, but one they already carry beats one that's a walk away. Members are dragged into order by the handle on their row, which is shared by every policy.
- **Members on and off per policy:** a member switched off is never scheduled, used for recreation or carried in that policy.
- **Group carry count:** keep N of the group's drugs, of any kind, in inventory, first members first.
- **Tolerance limit:** a member isn't taken, on schedule or for recreation, while the pawn's tolerance to it is at or above the limit. Another member is taken if one is due.
- **Assign tab readout:** hovering a pawn's drug policy lists each scheduled group: due now, tomorrow or in N days (or N of M today), the last member taken and when, and any member skipped for tolerance.
- **Editing:** "New group" in the toolbar, a + on every ungrouped drug (into a group or a new one), an × on every member to take it out, and rename and delete buttons on a group row while hovered. A search box and Expand/Collapse all.

## Groups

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

## Dependencies

- **Hard:** Harmony.
- **DLCs:** none.
- **Integrations:** none by code. The ready-made groups name drugs from VBE, VBE Coffees and Teas, VCE, VCE Bakery and Alpha Crafts, all optional.

## How it works

| Part | Where |
|---|---|
| Group defs and the default members | `src/DrugGroupDef.cs`, `mod/Defs/DrugGroups.xml` |
| The groups as they stand (defs plus saved changes), by drug index, and every edit, saved at once | `src/DrugGroups.cs` |
| Saved changes | `src/DrugGroupsSettings.cs` |
| Per-policy group settings (`GroupSettings`), kept in a `ConditionalWeakTable` by policy, saved inside the policy as `ordoDrugGroups`, copied with it, and **synced into the members' own entries** | `src/PolicyGroups.cs` |
| Shared cooldown, pick order, tolerance limit | `src/Scheduling.cs` |
| Group carry | `src/Scheduling.cs` (`GroupCarry`) |
| The window | `src/PolicyWindow.cs` |
| The Assign tab readout | `src/CooldownReadout.cs` |
| Mod class, settings window, game component, patches | `src/DrugPolicyUiMod.cs` |

- **Syncing into entries** is what keeps everything else working. Each member's `DrugPolicyEntry` gets the group's schedule, thresholds, addiction and recreation flags (recreation only for pleasure drugs; neither for a member switched off), so the game, Common Sense's mood check and any other mod read sensible per-drug settings, and a save without the mod keeps them. The group's carry count goes on its first enabled member's entry alone, for the same reason. Sync runs after every edit, for new policies (`MakeNewDrugPolicy`, `NewDrugPolicyFromDef`), on copy, after any group change (every policy), and once a game is up (`GameComponent_DrugGroups.FinalizeInit`).
- **A policy that hasn't seen a group** starts its settings from the member's entry that's scheduled, else the first in use (scheduled, recreation or carried), else the first. Members the policy wasn't using start switched off, so the vanilla Social drugs policy, which allows beer for recreation, doesn't start pawns drinking every other alcohol.
- **Scheduling** (postfixes on `Pawn_DrugPolicyTracker`): `AllowedToTakeScheduledNow` adds the tolerance limit and checks the day count on the group's records (`GroupIntake`: today's doses summed, the latest dose). `ShouldTryToTakeScheduledNow` redoes the game's time-of-day logic on the same records. Pawns keep no new save data: the group's records are the members' own `drugTakeRecords`.
- **Pick order** (postfix on `JobGiver_TakeDrugsForDrugPolicy.TryGiveJob`): the game takes the first due drug in the policy's own list. The postfix swaps in a carried member that's due, if the game's pick isn't carried, or else the group's first member before the pick that's due and found. It calls the game's `FindDrugFor`, so patches on that (OdysseyPatch's shuttle food) still apply. **It doesn't reorder the policy's entries**, unlike HICON's, so Drug Policy Fix's alphabetical sort doesn't undo it.
- **Recreation** (postfix on `JoyGiver_Ingest.CanIngestForJoy`): the tolerance limit only. `JoyGiver_SocialRelax` picks drugs without that method, so the limit doesn't stop a drug offered at a social relax.
- **Carry:** the game's own carrying is off for grouped drugs (`AllowedToTakeToInventory` false; `IngestAndTakeToInventoryJob` takes no extras). `JobGiver_MoveDrugsToInventory`'s `GetPriority` and `TryGiveJob` postfixes top up the first group that's short, from its first enabled member found, when the game has nothing of its own to carry. Unlike the game, a group carries whether or not it's scheduled.
- **The window** replaces `Dialog_ManageDrugPolicies.DoContentsRect` with a prefix, and draws ungrouped drugs itself in the same columns, so it doesn't call the game's `DoEntryRow`. **Yayo's Combat** replaces `DoEntryRow` when its ammo option is on, to list ammo, medicine and food too; those rows would show here as plain rows without its narrower columns. The author's game has ammo off.
- **Reordering** uses `ReorderableWidget`, a group per group's member rows, registered in every repaint whether on screen or not. A mouse-down reaches it only over the drag handle, so checkboxes and buttons in the row still work.

## Testing

**Profiles:**
- `drugpolicyui`: Harmony, Core, Biotech, RimBridgeServer and the mod. Core has few drugs (beer, smokeleaf, psychite tea and the hard drugs), so scenarios make their own groups. Biotech only because the copied save has it.
- `drugpolicyui-headless`: the same with no window.

**Suites** (`tools/BridgeTools/Scenarios/DrugPolicyUiScenarios.cs`): `setup`, `groups`, `policy`, `schedule`, `carry`, `ui`. Each puts the saved settings back and deletes its own policy.

**Results, 2026-12-21, after adding Cocktails, Light drugs and the corpse-rum exclusion:** 13 of 13 pass on `drugpolicyui-headless`, no errors or warnings logged; `setup_defs_and_patches` now also checks the nine groups, Cocktails ordered before Alcohol, the corpse rums excluded, and Light drugs holding Core's smokeleaf first and psychite tea.

**Results, 2026-12-21:** 13 of 13 pass on `drugpolicyui-headless` and `drugpolicyui`, no warnings or errors logged. The first run failed three: two test mistakes, and a real bug where a carried member lost to the group's first member on the floor when the game had picked that one. In the windowed profile the window was opened from the Assign tab and checked by screenshot: the Alcohol group row with the tolerance column, the ungrouped list with + buttons, expanding a group, member rows (drag handle, on/off, "Uses the group's settings", remove), adding a drug to a group from the + menu, and "New group with…" opening the rename dialog. That caught two more, both fixed and now in `groups_ready_made_changes`: a drug added to an unchanged ready-made group went first instead of last (its first saved change started from an empty member list), and the + menu listed ready-made groups with nothing loaded. Not yet checked: dragging with the real mouse, the readout tooltip by hand (the test map has no colonists), and the ready-made groups with their mods loaded.

## Open questions

- A profile with VBE, Coffees and Teas, VCE and the Bakery, to check the ready-made groups resolve and the window with real groups.
- Whether a newly added member should start switched off in policies where it wasn't in use, as members do when a policy first sees a group. Today it takes the group's settings.
- Group order can't be changed in game; it follows the defs, then player-made groups in the order they were made.
