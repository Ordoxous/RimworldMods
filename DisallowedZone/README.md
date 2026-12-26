# DisallowedZone

A zone you paint once and switch on when there's danger, such as a mech cluster, an insect hive or raiders holed up somewhere. While it's on, the zone is taken out of every colonist's and animal's allowed area, Unrestricted ones included. Pawns treat it exactly like cells outside their allowed area. Switch it off and everyone's own areas apply again.

## Dependencies

- Harmony
- No DLC

## How it works

**The idea.** While a map's zone is on, a pawn's *effective* allowed area becomes its own area minus the zone, or the whole map minus the zone for an Unrestricted pawn. The mod does nothing else. Vanilla's allowed-area code then does all the work:

- Work and hauling skip targets in the zone (`ForbidUtility.IsForbidden` → `InAllowedArea`).
- Pawns standing in it walk out (`JobGiver_SeekAllowedArea`).
- Paths avoid it where there's another way: `PathGridJob` adds `Cost_OutsideAllowedArea` (600) per cell outside the area, and `RegionCostCalculator` does the same.
- Food searches and wandering follow it too.
- Drafted pawns, pawns in a mental state, pawns following their master, and mechs that need a mechanitor ignore it, because vanilla's `CaresAboutForbidden` already exempts them.

**One patch carries the rule.** A postfix on `Pawn_PlayerSettings.EffectiveAreaRestrictionInPawnCurrentMap` swaps in an `EffectiveArea`. Every vanilla allowed-area check reads that property. It exits at once while no zone is on anywhere (`DisallowedZone.ActiveZones` is empty). A null result can mean an Unrestricted pawn or a pawn that doesn't respect allowed areas (a lord, a guest), so the postfix checks `RespectsAllowedArea` before treating null as Unrestricted. Vanilla also takes an area with no cells for no restriction at all, so when a pawn's area minus the zone is empty (its area was empty, or lies wholly in the zone), the pawn gets Unrestricted minus the zone instead.

**`EffectiveArea`** is an `Area` subclass kept outside the area manager, so it isn't listed, assignable or saved. There is one per base area per map, plus one for Unrestricted, made the first time a pawn asks for it.
- Its cells are kept up to date cell by cell. The zone's `Set` updates every effective area. Changes to a base area come through postfixes on `Area.MarkDirty` (painting), `Area.Invert` and `Area.Clear` (full recompute). `AreaManager.Remove` drops the effective area of a deleted area.
- The path finder keeps bit grids only for the manager's areas (`AreaSource.DataForArea`), so a prefix returns the effective area's own `NativeBitArray`.
- The path finder's jobs read that array on other threads from one tick to the next. So `EffectiveAreaSource`, registered with the path finder as one of its data sources, copies changes into it only while the path finder gathers its data, after its jobs have finished. It frees the arrays with the path finder, a deleted area's included, since a path already asked for may still name that area. That's one bit per cell for each deleted area, about 8 KB on a 250x250 map.
- The path finder reuses its cost grids until it gathers a change to the map's path data, at most once a tick. The source reports whether it copied anything, so the grids are rebuilt by the next tick even when nothing else on the map changed. Region area-overlap caches are cleared through `Region.Notify_AreaChanged`.
- Its `Label` is the base area's label, or "Unrestricted", so vanilla messages such as "outside allowed area (Home)" still read correctly.

**The zone itself** (`DisallowedZone`, a `MapComponent`) is a `BoolGrid` plus an on/off flag, both saved with the map. It isn't an `Area`, so it never appears in the area lists.
- **Switching it on** ends any current job that targets a cell the pawn may no longer use. Vanilla does the same when you change a pawn's area. Expanding the zone while it's on does this too.
- **Clearing its last cell** switches it off, with a message kept in the history. An empty zone can't be switched on. Painting a cell again switches it back on (`resumeWhenPainted`, saved), so a zone cleared and redrawn isn't left off. Switching it on or off by hand clears that.
- **While it's on**, the zone is drawn in red, unless it's hidden with the play-settings icon. Whether it's shown is saved with the map.
- **While a zone tool is selected**, the zone is drawn whether it's on or not: red when on, grey when off. A `CellBoolDrawer` builds its material once, from the colour it reads first, so there's one drawer per colour.
- **Each map has its own zone**: every MultiFloors level, every vault behind an ancient hatch, and every map a gravship lands on. The Zone tab button and the key binding act on the map shown.

**UI:**
- Zone tab: expand, clear (vanilla's allowed-area icons, tinted red) and a toggle button whose label shows the state. They're added after "Clear allowed area" by `Patches/DesignationCategories.xml`. While the zone is off, the expand and clear labels end in "(zone off)".
- A show/hide icon among the bottom-right play settings, shown only while the zone is on. It uses the allowed-area paint icon, not the toggle's forbid icon, and its tooltip says the zone is on and the overlay is shown or hidden. Until 2026-12-10 it showed, ticked, for any painted zone, which read as "on" for a zone that was off.
- An alert while any zone is on. Clicking it jumps to that map.
- An alert, "Disallowed zone off", while a painted zone is off and hostiles are an active threat on its map (`GenHostility.AnyHostileActiveThreatToPlayer`).
- The key binding "toggle disallowed zone", unbound by default.

## Testing

**Profiles:**
- `disallowedzone`: Harmony, Core, RimBridgeServer and the mod.
- `disallowedzone-headless`: the same with no window.
- `tweaks-disallowedzone` and its `-headless` twin: the `tweaks` profile (Biotech, WVC work modes, Tweaks) plus the mod, for the `mechs` suite.

**Scenarios** (`tools/BridgeTools/Scenarios/DisallowedZoneScenarios.cs`). The zone isn't a thing on the stage, so each scenario clears it and switches it off in a `finally`.

| Suite | Scenarios | What it checks |
|---|---|---|
| `setup` | `setup_patches_and_designators` | The component, the getter postfix, the `DataForArea` prefix, the three Zone tab designators, the key binding and the icon |
| `area` | `area_unrestricted_pawns` | Unrestricted colonist and tamed animal: allowed while off, forbidden while on, drafted ignores it, allowed again when off |
| | `area_restricted_pawns_follow_changes` | A restricted colonist gets area minus zone. Painting the area, growing and shrinking the zone, inverting the area while on all take effect. Deleting the area leaves unrestricted minus zone |
| | `area_toggle_needs_cells` | An empty zone won't switch on; clearing the last cell switches it off |
| | `area_covered_whole_area_stays_restricted` | A pawn whose area lies wholly in the zone, or whose area is emptied, still may not use the zone, and may walk out of it |
| `state` | `state_visibility_icon_only_while_on` | The play-settings icon shows only while the zone is on, isn't the toggle's icon, and its tooltip names the state and whether the overlay is shown |
| | `state_off_zone_drawn_grey` | Off, the overlay colour is grey and the tools' labels end in "(zone off)"; on, red and plain |
| | `state_cleared_zone_resumes_when_painted` | Clearing the last cell switches the zone off; painting switches it back on and the new cell is forbidden. Switched off by hand, painting leaves it off |
| | `state_off_alert_with_hostiles` | A painted zone that's off raises the alert only with a hostile on the map, and not once it's on |
| `ai` | `ai_pawns_leave_zone` | A colonist and an animal inside walk out when it's switched on |
| | `ai_job_in_zone_interrupted` | Switching on ends a job that targets the zone |
| | `ai_hauling_skips_zone` | A hauler takes the steel outside the zone and leaves the steel inside until it's switched off |
| `mechs` | `mechs_respect_zone`, `mechs_leave_zone`, `mechs_hauling_skips_zone` | An overseen lifter gets the effective area, walks out of the zone, and hauls only outside it (Biotech) |
| | `mechs_downed_in_zone_not_fetched`, `mechs_downed_in_zone_near_insects` | No mech-carrying work giver (vanilla's or Tweaks') takes a downed lifter lying in the zone, with or without a hive's insects about: a colonist and a lifter leave it there for 1200 ticks (Biotech and Tweaks) |
| `path` | `path_routes_around_zone` | With a wall of zone across the site, a path crosses it while off and still crosses while on, because there's no way around. A tick after a gap is cleared, the path goes through the gap |
| | `path_grid_changes_between_jobs` | Painting the zone or inverting the area is in effect for pawns at once, but reaches the path finder's grid only when it next gathers its data. Deleting the area leaves the grid's memory in place |

**Results:** 2026-11-20: 8/8 passed in `disallowedzone-headless`, and 8/8 in the windowed `disallowedzone` profile, both with no errors in the log. The windowed run drew the zone overlay, the alert and the play-settings icon while zones were on, so drawing errors would have failed it. Nothing was checked by eye. 2026-11-21, after the visibility change: 8/8 in the windowed profile. No scenario covers hiding the zone. 2026-12-10: 14/14 in `tweaks-disallowedzone-headless`. With the player's whole mod list (`ingredientstaging-modlist-headless`), every check passed, but four scenarios were marked failed by NudityMattersMore's per-tick errors. Later the same day, after the state fixes: 18/18 in `tweaks-disallowedzone-headless`, and the `setup`, `area` and `state` suites (10/10) in the windowed `tweaks-disallowedzone` profile; the whole suite takes longer than a call's 60 seconds there. Checked by eye in screenshots: an off zone drawn grey under the "Expand disallowed zone (zone off)" tool with the "Disallowed zone off" alert (a manhunter on the map) and no play-settings icon; switched on, red, with the icon (ticked) and, a moment later, the "Disallowed zone on" alert.

Planted fault, before 2026-12-26, when each change called `PathFinderMapData.Notify_CellDelta` instead: with those calls removed, `path_routes_around_zone` still passed, both in the same tick and one tick later. On the test map something else makes the path finder rebuild its grids every tick, so the test can't show that reporting a change is needed on a quiet map. Within a single tick, paths can use a grid from before a zone edit; vanilla allowed areas behave the same.

## History

- 2026-11-20: first version.
- 2026-11-21: the play-settings icon shows or hides the zone instead of switching it on and off.
- 2026-12-10: a pawn whose area minus the zone is empty is kept out of the zone. Before, vanilla took the empty area for no restriction. Mech scenarios added after a report, not reproduced, of colonists and lifters fetching downed lifters from the zone during an infestation (see Open questions). Then four fixes so a zone that's off can't pass for one that's on: the play-settings icon only while it's on, with its own icon; an off zone drawn grey and "(zone off)" on the tools; a cleared-out zone switching back on when painted; and an alert for a painted zone that's off while hostiles are about.
- 2026-12-26: the path finder's grids change only between its jobs. Before, painting the zone or an allowed area wrote to memory a running job could be reading, and deleting an allowed area, or a map, freed it. Found by reading the code; no crash was ever traced to it.

## Open questions

- Checked by eye (2026-12-10): the red and grey overlays, the play-settings icon and both alerts. Not yet: the tinted Zone tab icons and the toggle button's label.
- Reassigning a pawn's allowed area while a zone is on doesn't end its current job. Vanilla's setter compares the new area with the effective one, which is now the mod's. It's harmless: the pawn simply finishes that job.
- One zone per map. Several named zones, each with its own switch, would be a modest addition if it's wanted.
- Prisoners, slaves and guests follow vanilla's `RespectsAllowedArea`: only player-faction pawns without a host faction respect allowed areas.
- Not reproduced (2026-12-10): in an older save, during an infestation, lifters worked in the zone, and colonists and lifters kept trying to fetch downed lifters from it. The `mechs` scenarios cover every mech-carrying work giver in the player's mod list and pass, with the whole list too. If it happens again, `ordo/job_history` on the running game names the job and the work giver or think node that gave it.
