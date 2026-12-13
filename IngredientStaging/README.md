# Ingredient Staging

Haulers deliver one batch of a bill's ingredients into the workbench ahead of time, so the crafter starts working instead of fetching. The design, decisions and plan are in the [design doc](https://claude.ai/artifact/WYSjcczR83csQwQiaMPTrs).

- **Package ID:** `Ordo.IngredientStaging`
- **Needs:** Harmony

## Status

**Skipped (2026-12-13):** on hold and unloaded from the solution in Rider. The rest of this README is where it stood.

All 9 milestones of the plan are done: the container on every bench, crafters using what's in it, drawing it, the per-bill "Pre-stage ingredients" flag that picks which bill a bench stages for, haulers delivering to it, the bench dropping what its bill can't use, staged items still counting as the colony's, compatibility with the user's mod list, tested in that whole list, and polish (the bills tab icon, a greyed disabled checkbox and per-ingredient progress in the inspect line).

## How it works

- **`CompIngredientStaging`** is a `ThingComp` and `IThingHolder` holding a `ThingOwner<Thing>`, and the bill its contents are for (`StagedFor`). `Patches.AddCompToBenches` adds it at startup to every `Building_WorkTable` def except autonomous benches and benches that are containers themselves. It drops its contents beside the bench when the bench despawns (destroyed, deconstructed, minified), and offers an "Eject staged" gizmo.
- **`StagingTracker`** (a `MapComponent`) lists each map's staging benches and ticks the contents of any that hold something, since most benches never tick and the contents would never rot. Rot reads the temperature at `PositionHeld`, which is the bench's cell.
- **Crafting is vanilla.** `JobDriver_DoBill` already skips fetching an ingredient that's inside the bench's `TryGetInnerInteractableThingOwner()`, which finds IThingHolder comps, and its fail conditions accept ingredients held there; Biotech's gestator works this way.
- **Two patches:**
  - A transpiler on `WorkGiver_DoBill.TryFindBestIngredientsHelper` adds the staged items to the set vanilla chooses from, right after it clears the set, as vanilla does for an autonomous bench. Only the bill in `StagedFor` sees them: the bill comes from the closure of the search's thing validator, since `TryFindBestBillIngredients`, which holds it, is small enough to be inlined. The staged items' `Position` is set to the bench's root cell, because vanilla sorts candidates by distance using `Position`, which an unspawned item keeps from wherever it last stood.
  - A postfix on `Toils_Recipe.CalculateIngredients` takes the chosen items out of the bench. For a recipe with an unfinished thing, vanilla despawns the ingredients and keeps them in the unfinished thing; a held item isn't spawned, so without this it would stay in the bench too.
- In 1.7 a spawned thing's `holdingOwner` is the map's container, which refuses transfers, so `Stage` splits and despawns anything on the map instead.

### The "Pre-stage ingredients" flag

- **Where it lives.** `BillStaging` keeps the flag beside each bill in a `ConditionalWeakTable`, and a postfix on `Bill.ExposeData` saves it inside the bill's own XML as `ordo_preStageIngredients`, written only when set. A save loaded without the mod just ignores the node, and the flag can never be left pointing at a deleted bill. A postfix on `Bill.Clone` copies it, which covers vanilla's bill copy and paste and "copy all bills".
- **Which bills can have it.** A production bill (not autonomous, not medical) at a bench with the staging comp, for a recipe whose ingredients are counted in whole items: the volume value getter, and `count / ValuePerUnitOf(def)` a whole number for every thing each ingredient allows (25 silver for 2.5 volume is fine). Nutrition-measured recipes such as cooking can't, as decided. The answer is cached by recipe.
- **Which bill a bench stages for.** `CompIngredientStaging.RefreshStagedBill` picks the first bill in the stack that's flagged, can be staged, isn't suspended and `ShouldDoNow()`. It's sticky while the bench holds anything: a bill that has met its "Do until" count, or was moved down the stack, keeps its staged ingredients instead of having them thrown out and fetched again. When the bill no longer wants staging (unflagged, suspended, deleted, no longer stageable), the bench moves on to the next and keeps what that bill can use (see "Dropping what the bill can't use"). The tracker refreshes each bench once a second (`IsHashIntervalTick(60)`, so benches are staggered), and flagging or unflagging refreshes at once. A deleted staged bill is dropped from the save, since its reference couldn't be resolved on loading.
- **The checkbox.** In the bill's details, at the right of the title row. The dialog's three columns have no free row (the middle column's sections take about 528 of its 540 pixels), and Better Workbench Management draws copy, paste and break-link icons under the title at the left, an output filter and workbench restriction at the foot of the left column, and previous and next bill arrows at the top right, so the checkbox sits between the bill's name and those arrows. For a bill that can't be staged it's disabled, with the reason in its tooltip, and its label is drawn grey: vanilla fades only the box of a disabled checkbox.
- **The bills tab** (`StagedBillIcon`). A flagged bill shows vanilla's haul icon: full colour on the bill the bench stages for now, faded on one waiting its turn. Its tooltip gives the bench's inspect line, or why the bill isn't being staged (another bill comes first, or it's suspended, done or unavailable). In vanilla's rows, a postfix on `Bill.DoInterface` draws it left of the suspend button, clear of Better Workbench Management's drag handle at the left. Nice Bill Tab, when its own toggle is on, draws rows itself in `TabBillsDrawer.DrawBillPreview`. A postfix there, applied by name only when Nice Bill Tab is active, draws a smaller badge on the bottom right corner of the row's recipe icon. That method contracts its rect parameter and sets its height before drawing, and the postfix reads the parameter as the method left it.
- **The inspect line** gives each ingredient's progress toward the batch: `Staged for Make revolver: 30/30 steel, 1/2 component`. `StagedSurplus.Progress` divides the staged things among the ingredients exactly as the dropping rules do. For an ingredient that can't mix kinds, the kind shown is the one that fills it, or else the one furthest along. With nothing staged yet, it shows the first kind the bill allows at 0.

### Dropping what the bill can't use

After picking its bill, each refresh drops beside the bench whatever that bill can't use (`CompIngredientStaging.DropSurplus`, worked out by `StagedSurplus`). Normal hauling takes it back to storage. Since the refresh runs once a second and on every flag change, this covers a change of bill, the flag turned off, a deleted bill and a changed filter, all within a second.

- **Usable** means what vanilla's choice would accept for one of the recipe's ingredients: the ingredient's filter, the bill's filter unless the ingredient is fixed, and `IsFixedOrAllowedIngredient`. The bill's filter includes hit points and the fresh and rotten special filters, so a stack that falls below the bill's hit point range or rots past a freshness filter is dropped. With no bill, everything is dropped.
- **One batch at most.** For each ingredient, in the recipe's order, the bench keeps up to its count and drops the rest: 60 cloth staged when a 40-cloth shirt bill takes over keeps 40 and drops 20.
- **A part batch is kept.** Vanilla's choice only takes a kind of item that fills the ingredient by itself. If the bench used it directly, a bench halfway through its deliveries would throw out its 30 cloth. Instead, while no kind fills an ingredient, every kind is kept; once one kind fills it, the other kinds are dropped (30 cloth beside 60 leather drops the cloth). The deliveries settle it: they bring whatever kind vanilla's choice picks until that kind is complete. Keeping only the larger part would fight the deliveries, dropping the 25 leather just brought because 30 cloth was more.
- **Not while a crafter is working from it.** If any staged thing is reserved (a crafter's `DoBill` job reserves its ingredients when it starts), nothing is dropped until the job has used them. Otherwise unflagging a bill as its crafter walks over would pull the ingredients from under the job.
- The "Eject staged" gizmo still drops everything and forgets the bill.

### Resource counts

Staged items still count as the colony's (`ResourceCounts`). Vanilla's readout counts only what's in storage, so without this staging 30 steel would take it off the readout, and a "Do until 200 steel" smelting bill would start again.

- **The readout.** A postfix on `ResourceCounter.UpdateResourceCounts`, which counts storage from scratch, adds every staged stack that vanilla's rules would count: a resource, fresh, not fogged.
- **"Do until X" bills.** `RecipeWorkerCounter.CountProducts` counts one of three ways:
  - **It reads the readout.** This is the common case: a resource product, with no hit point, quality, stuff, equipped or tainted limits. The postfix above covers it.
  - **It counts a stockpile the bill names.** Staged items aren't in that stockpile, so they aren't counted.
  - **It counts things one by one.** These are the spawned things, carried things and storage containers on the map. A postfix on `CountProducts` adds the staged stacks that pass the bill's limits, counted with vanilla's own `CountValidThings`, as vanilla counts what storage containers hold. It repeats vanilla's condition to tell this path from the readout path, so nothing is counted twice.
  - Counters that override `CountProducts` without calling it, such as stone blocks and butchering, don't get the second postfix; their products are resources that the readout covers. Better Workbench Management's own count is for milestone 8.
- **At once.** The readout normally updates every 204 ticks. Staging a stack, a crafter taking one, and dropping or ejecting stacks all update it immediately, so the readout never shows a dip. They all go through `CompIngredientStaging.ContentsChanged`, which prints the bench again and recounts, once per change: a crafter taking three staged stacks recounts once. `StagingTracker.AddStagedTo` is the one walk over every staged stack, for the readout and I Clearly Have Enough.

### Deliveries

- **The work.** `WorkGiver_StageIngredients` is a Hauling work giver at priority 18, just above general hauling (15) and beside filling fermenting barrels (19). Its things are the tracker's benches that want a delivery (`StagingDelivery.WantsDelivery`): the bench stages for a bill that still wants staging and `ShouldDoNow()`, and the bench is usable for bills after fueling (not broken down) and powered if it needs power. It also skips forbidden and burning benches.
- **What to bring** is vanilla's own choice, made fresh each time and never kept as a running count. `StagingDelivery` calls `WorkGiver_DoBill.TryFindBestBillIngredients` for the staged bill as the hauler. The search patch puts the staged items in first, so the choice uses them and picks from the map only what's still missing. The first spawned thing it picks, with the count it would take, is the next delivery, capped at what the hauler can carry. That brings the bill's filter, search radius, hit points and quality limits, and its mixing rules along for free. Without mixing, one kind of fabric has to cover the whole 60, so 30 cloth staged isn't topped up with 30 leather. Passing a list for missing ingredients makes vanilla keep what it found for the ingredients it could find, so a revolver bench gets its steel while there are no components.
- **One delivery per bench at a time.** The job reserves the bench's own cell on its own reservation layer, `Ordo_StagingDelivery`. It can't reserve the bench itself: vanilla's `CanReserve` refuses a building whose interaction cell someone else holds, whatever the layer, and a crafter at work holds it. A second hauler can't take the bench while a delivery is under way, so two haulers never both bring the same missing steel, and the next delivery is worked out after the last has arrived, from what the bench then holds. A bench that needs several stacks gets them one trip at a time; several benches are served at once.
- **The exact-count guard.** On arrival, `StagingDelivery.CountToStage` makes the choice again with the carried stack placed at the bench beside the staged items (the comp holds it as `Incoming` while the choice runs, and the search patch adds it beside the staged things, since it's in the hauler's hands and the map search wouldn't find it), and stages only what that choice uses of it. Whatever isn't wanted any more drops beside the bench when the job ends, as vanilla drops anything carried at a job's end, and normal hauling takes it back. That covers a crafter using the staged items meanwhile, the bill changing, and a bench filled some other way.
- **Cost.** A choice that can't find everything walks every region of the map, as a crafter's failed search does. So a look that finds nothing to deliver holds that bench back for 500 to 600 ticks, as vanilla holds back a bill whose search failed. The hold lifts early if the bench's contents or staged bill change, and a player's forced order ignores it. The scan's list of benches uses only the cheap checks (a staged bill, not held back), and the full one (which asks the bill's `ShouldDoNow`, and so may count products) runs for the benches the scan reaches. A scan checks a bench and then makes the job for it in the same tick, so each bench keeps its last answer for that hauler and tick while its bill and contents are unchanged.
- **The job** (`JobDriver_StageIngredient`) goes to the stack, picks up the count, carries it to touch the bench and stages it. It fails if the bench despawns, is forbidden or burns, or stops wanting a delivery.

### Drawing staged stacks

`StagedDrawer` prints the staged stacks into the bench's map mesh from the comp's `PostPrintOnto`, at the `Item` altitude, so they lie on the bench as a stored item lies on a shelf. The layout follows the storage mods in the user's list:

- **One stack per cell while there are cells to spare**, spread evenly along the bench's long side: 1 stack on a 3-cell bench in the middle, 2 on the outer cells. With more stacks than cells they share cells, smaller and spread across the cell, as Adaptive Storage Framework shrinks a crate's stacks when they share a cell (its `multipleItemsDrawSizeFactor`).
- **Smaller than a loose item:** the largest side is 0.72 of a cell alone and 0.5 shared. Neat Storage's crates draw stacks at 0.85, but they sit inside the crate under a front lip texture; on a bench, the bench's own art is around them.
- **In the front half of each cell, above stored items.** They're printed at `ItemImportant`, one layer over the `Item` layer stored and loose items lie at, and 0.18 cells toward the front.
- **A row along the front edge when items lie on the bench.** Neat Storage - Workbench Shelf goes over a bench and draws its stacks full size, nudged 0.25 cells back, but they still cover most of each cell: at first the shelf's medicine hid a staged cloth stack entirely. When any item lies on a bench cell (a shelf's stacks, or ingredients a crafter put down), every staged stack takes the shared size and sits 0.27 cells forward, so they read as a row in front of the shelf. Whether the bench is crowded is part of what the tracker compares, so it's printed again when a shelf is stocked or emptied.
- Randomly rotated item graphics get vanilla's tilt for the same thing, and stack-count graphics (a steel pile's size) follow the stack, since the material comes from `Graphic.MatSingleFor`.

A bench is printed again when its contents change: at once from `Stage`, `Eject` and the `CalculateIngredients` postfix, so a change while paused shows, and otherwise within 15 ticks, from the tracker comparing each bench's contents with what it last printed (a crafter using stacks up, an item rotting away). Stuff on Tables and the other storage mods in the list (Neat Storage, its fridge, gravship storage and bookcase, Storage Memory, the ASF settings mods) don't put anything on workbenches.

### Other mods

Compatibility is aimed at the user's own mod list. To find what could clash, every active mod's assemblies were searched for the vanilla members this mod patches or depends on. Ferny's mods match every name, apparently through a shared library that holds member names as strings, and were left to the full-list test.

| Mod | What it touches | Result |
|---|---|---|
| Better Workbench Management (`falconne.bwm`) | Bill copy, paste and links; its own "Do until X" count; icons in the bill dialog | Its paste makes a new bill and copies settings with `ExtendedBillDataStorage.MirrorBills`, and linked bills stay alike through the same method, not `Bill.Clone`. A postfix there makes the other bill's flag match, cleared as well as set. Its count adds the other products its output filter allows, counted its own way; a postfix on that helper adds staged ones on the non-readout path. Both patches are applied by name only when it's active (`BetterWorkbenchManagement.cs`). Its clone postfix is on `Bill_Production.Clone`, which calls `Bill.Clone`, so vanilla copy keeps working beside it |
| I Clearly Have Enough (`mlie.iclearlyhaveenough`) | Its own count of every spawned resource, for the build panel's readout | Staged items aren't spawned, so a postfix on its `UpdateResourceCounts` adds them (`IClearlyHaveEnough.cs`), only when it's active |
| Common Sense (`avilmask.commonsense`, its 1.6 build) | A transpiler in the ingredient search; a postfix reordering the chosen ingredients by path; with "haul all ingredients" on, its own `JobDriver_DoBill` toils | Its transpiler goes in after a `stloc.3`, apart from where ours goes; reordering the choice doesn't change what's delivered. Its own toils still call vanilla's `JumpIfTargetInsideBillGiver`, so staged ingredients are used in place. In the full-list run both transpilers were on the search and its prefix replaced the crafter's toils, and every crafting scenario passed |
| The user's Tweaks (`BillCountCache`) | Caches a bill's "Do until X" count for a quarter of a second when it's asked for outside a tick (the bill tab and dialog) | Counts asked for during a tick, which decide work, are fresh. On a cache answer its last postfix puts the cached count back, and that count already included staged items. Only the scenario needed changing: it counts with a new bill each time |
| [FSF] Complex Jobs | Moves stonecutting and other bills out of Crafting into work types of their own | Nothing for this mod; the scenarios take each bench's work type from the work giver serving it |
| 1trickPwnyta's Defaults | Bills for unavailable recipes don't `ShouldDoNow` | A bench doesn't stage for such a bill, which a player couldn't add anyway; the revolver scenario finishes its research while it runs and puts the progress back |
| Alpha Memes, VRE Android, VFE Pirates, VEF, Smart Medicine | Mention the ingredient search or the bill choice | They don't patch the ingredient search (only Common Sense and this mod do, per `ordo/patches`); the full-list run passed |
| Everybody Gets One, Pick Up And Haul, the MultiFloors fork | Transpilers and postfixes on `CountProducts` | They run beside this mod's postfix; the counts scenario measures what staging adds, which is the same whatever they count |
| Pick Up And Haul, the Neat Storage and ASF storage mods, Perishable Spoil Time Filter, Default Ingredient Radius, Disallowed Zone | Hauling, storage, bill filters, radius | Need nothing from this mod: deliveries use their own job and read the bill's radius and filters as vanilla's choice does |

## Testing

Profiles `ingredientstaging` and `ingredientstaging-headless`: Harmony, Core, RimBridgeServer and the mod. `ingredientstaging-storage` adds Adaptive Storage Framework and Neat Storage - Workbench Shelf, for how staged stacks look under a shelf. `ingredientstaging-nicebilltab` adds Nice Bill Tab (Workshop), for the staged-bill badge on its rows; it starts in about a minute, so check UI for one mod there rather than in the whole list.

`ingredientstaging-modlist` and `ingredientstaging-modlist-headless` are the user's whole active mod list (627 mods, RimBridgeServer among them) with the mod added at the end. Their Config folder is a copy of the user's, so every mod has the user's settings, with the test profiles' `Prefs.xml` for dev mode. They load the same blank test save; the load logs errors from mods that expect things the save lacks, which don't matter. They need the Steam client running. The first start took about 21 minutes, most of it building the data folder's texture cache (about 4 GB); later starts take about 5. `games_connect` gives up after 10 minutes, so on the first start connect again. Copy the user's `ModsConfig.xml` and mod settings again when the user's list changes.

`ordo/stage_ingredientstaging` leaves benches holding staged stacks for looking at how they're drawn: 1, 2 and 5 stacks on 3-cell benches, a rotated bench and weapons in a smelter, with a stocked workbench shelf over two benches when the shelf mod is loaded. The tailoring benches and the stonecutter hold theirs for flagged bills; the 5-stack tailoring bench also has a second flagged bill waiting its turn and a plain one, for the bills tab's badges. `openBill: tribalwear` or `meal` also opens a flagged bill's details or a cooking bill's, for the checkbox. Looking needs a windowed profile; headless games never print map meshes.

`ordo/staging_state` lists every staging bench: the bill it stages for, each bill's flag and whether it could be flagged (with the reason), and the stacks it holds.

Scenarios are in `tools/BridgeTools/Scenarios/IngredientStagingScenarios.cs`, with suites `setup`, `container`, `craft`, `flag`, `deliver`, `eject`, `counts`, `polish` and `compat`; the `compat` ones are skipped unless their mod is active. They use stone blocks (one chunk, no unfinished thing) and tribalwear (60 fabric, through an unfinished thing), neither of which needs research. A revolver (30 steel and 2 components) covers a recipe with two ingredients; its bench is a powered machining table. Its research is marked done while the scenario runs and put back after, because mods such as 1trickPwnyta's Defaults stop bills for unavailable recipes. Crafters get the work type of the work giver serving each bench, since mods move stonecutting and others out of Crafting.

### Results

2026-11-30, `ingredientstaging-headless`: 22 pass, and the 2 `compat` scenarios are skipped (their mods aren't loaded). The log has no errors. Its only warnings are from the scenarios' `Worker` helper discarding generated colonists who can't do the work type.

2026-11-30, `ingredientstaging-modlist-headless` (the user's 627 mods): 23 of 23 pass. `ordo/errors_by_mod` puts nothing on this mod. The first run failed 3 scenarios, each a test assumption the user's mods break, not the mod itself: Complex Jobs' stonecutting work type, Defaults stopping the unresearched revolver bill, and Tweaks' bill count cache answering a second count in the same frame. The scenarios were changed for each.

| Scenario | What it checks |
|---|---|
| `setup_comp_and_patches` | The comp is on the stonecutter's table and the tailoring bench and not on autonomous benches; the tracker, the search and crafting patches and both counting postfixes are in place |
| `container_drops_when_destroyed` | 20 of a 30 stack go in and 10 stay; the held items' position is the bench's; deconstructing drops the 20; the bench leaves the tracker |
| `container_drops_when_minified` | Minifying drops the contents |
| `container_eject` | The inspect line; the gizmo appears only when the bench holds something, drops everything and forgets the bill |
| `craft_fully_staged` | With no chunk on the map, a crafter cuts blocks from the staged chunk |
| `craft_half_staged_unfinished_thing` | 30 cloth staged and 30 on the floor: the crafter fetches the 30, the unfinished tribalwear holds all 60, the staged 30 leave the bench, and the tribalwear is finished |
| `craft_other_bill_ignores_staged` | A crafter on a different bill at the same bench, with no cloth on the map, leaves the cloth staged for a bill restricted to someone else alone |
| `flag_which_recipes` | A simple meal can't be flagged, with the "measured, not counted" reason; granite blocks and tribalwear can; a bill on no bench can't |
| `flag_saved_and_copied` | Copying a bill keeps the flag; the flag is written into the bill's XML only when set; it can be cleared |
| `flag_staged_bill_selection` | Bills A (plain), B (flagged, suspended), C (flagged): stages for C; B unsuspended comes first; holding cloth for B it keeps B after B is done; B unflagged ejects the cloth and moves to C; C deleted leaves none |
| `deliver_one_hauler_fills` | A hauler stages 60 of a 75 stack for a tribalwear bill; 900 ticks later the bench still holds 60, 15 stay on the map, and the hauler isn't delivering |
| `deliver_two_haulers_dont_overfill` | Two haulers and two 40 stacks: never more than one delivery to the bench at once (exactly one seen), and the bench ends with 60, with 20 left on the map |
| `deliver_only_when_wanted` | Nothing in 900 ticks for an unflagged bill, nor for a flagged suspended one; unsuspended, it gets its 60 |
| `deliver_each_ingredient_powered` | A revolver bill at a machining table: nothing while unpowered; powered, 30 of 50 steel come with no components on the map; 2 of 5 components placed later come too, and no more of either |
| `deliver_guard_drops_unwanted` | The bench is filled another way while the hauler carries 60 cloth over: it takes none on arrival, and the 60 are dropped on the map |
| `deliver_and_craft` | A hauler and a tailor, 130 cloth, a bill for 2 tribalwear: both are made, the bench never holds more than 60, it ends empty, and the 10 left over stay on the map |
| `eject_bill_change_keeps_usable` | 60 cloth staged for tribalwear; tribalwear unflagged with a flagged shirt bill after it: the bench stages for the shirt, keeps the 40 a shirt takes and drops 20 |
| `eject_filter_change` | Leather staged, then disallowed in the bill's filter: dropped. Worn cloth (a quarter of its hit points) staged, then the bill set to 50–100% hit points: dropped |
| `eject_one_kind_completes` | 30 cloth and 30 leather both stay; 30 more leather fill the batch and the cloth is dropped; 20 leather beyond the batch are dropped |
| `eject_not_while_crafting` | Unflagging the bill once the tailor has taken the job keeps the 60 reserved cloth in the bench, and the tribalwear is made from it |
| `counts_readout_and_bills` | 2 of 5 loose components staged for a revolver: the readout goes up by 2 at once; a components bill reading the readout, and one with a hit point limit (which counts things), each count 2 more with the 2 staged than once they're destroyed, the floor's 3 unchanged; ejected loose, they leave the readout at once |
| `polish_inspect_progress` | The inspect line for a flagged tribalwear bill: 0/60 with nothing staged, "40/60 cloth" with 40 cloth, and "50/60 plainleather" once 50 leather join them, the kind furthest along |
| `compat_bwm_paste_and_links` | With Better Workbench Management: its `MirrorBills` (paste) flags the new bill; a bill linked to a flagged one is flagged and its bench stages for it; unflagging the source unflags the linked bill |
| `compat_iche_build_readout` | With I Clearly Have Enough: its count of components stays the same when 2 of 5 loose ones are staged |

Drawing, checked by eye with `ordo/stage_ingredientstaging` on 2026-11-29: on `ingredientstaging`, 1, 2 and 5 stacks on 3-cell benches, a bench rotated east and two pistols in a smelter all draw where intended; on `ingredientstaging-storage`, staged stacks show as a row in front of a stocked workbench shelf. A bench's own art (the tailoring bench's spools) can still show behind staged stacks.

Save and load, 2026-11-29 on `ingredientstaging-headless`: the stage tool's benches (three with flagged bills holding stacks, three holding stacks for no bill) saved and loaded back with every flag, staged bill and stack (same ids and counts), and no warnings. The bill details, by eye on `ingredientstaging`: the checkbox sits at the right of the title row, ticked for a flagged tribalwear bill, and disabled for a simple meal.

Polish, by eye on 2026-11-30 with `ordo/stage_ingredientstaging`:
- **On `ingredientstaging`:** a simple meal's details show the disabled checkbox with its label grey; the 5-stack tailoring bench's bills tab shows the haul icon left of the suspend button, full on the bill staged for, faded on the waiting flagged bill, and none on the plain one; the inspect line reads "Staged for Make tribalwear: 40/60 cloth".
- **On `ingredientstaging-nicebilltab`:** the same bills show the badge on the bottom right corner of each row's recipe icon. At 16 pixels and 35% opacity the waiting one was hard to see on Nice Bill Tab's dark square, so it's now 20 pixels and 50%.
- **Not rerun in the whole list:** milestone 9 changed UI and the inspect line only, which the core suite and these checks cover. A windowed start of the whole list took over 13 minutes and kept taking focus from the user's own game, and was stopped.

Not yet tested: rot inside a bench, the reprint when a crafter uses stacks up in a windowed game, the checkbox beside Better Workbench Management's arrows and icons, and saving and loading with a delivery under way (the reservation on its own layer is saved with the job).

Known limits of deliveries:
- **Haul-source containers aren't delivered from.** Things the choice picks from an `IHaulSource` aren't delivered, and nothing else is picked in their place. The storage mods in the user's list (Neat Storage and the other Adaptive Storage Framework storage, the workbench shelf) keep their items spawned on their cells, so those are delivered as usual.
- **A hold-back delays every hauler.** It's per bench, not per hauler, so a bench one hauler can't reach waits out the hold for the others too.
- **A batch can be staged that no crafter will use yet.** With "Do X times" on its last repeat, a batch is staged while the crafter works it and then sits there. The sticky staged bill can still use it, so it isn't dropped: it's used if the bill's count is raised, and dropped or moved to the next bill once the bill is unflagged or deleted.
- **A closer stack can win.** Vanilla's choice sorts what it has by `PositionHeld`, so a stack lying at the interaction cell can beat the carried one in the guard's choice. The carried stack is then dropped instead of staged.

## Open questions

See the design doc's "Open questions and risks".
