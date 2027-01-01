# AnimalGrazing

A grazing post you plant on open ground. Handlers lead penned livestock out to it, tie them up, and the animals eat the grass within reach. Switch the post to recall and handlers lead them back to their pen. It was made for a gravship full of animals landing somewhere safe for a while, but works on any map.

## Dependencies

- Harmony
- No DLC

## How it works

**Most of it is vanilla.** The caravan hitching spot is the game's only hitching post, and an animal tied to it already grazes:
- `FoodUtility` lets a roped animal eat any food, plants included, within 8 cells of where it's tied.
- `JobGiver_WanderRoped` keeps it wandering within 6 cells of that spot.
- Starving tied animals raise `Alert_HitchedAnimalHungryNoFood`.
- Launching a gravship already warns "Animals will be left behind".

The mod adds a post the player controls, and stops the game's pen roping from taking grazing animals straight back.

**The post** (`Ordo_GrazingPost`) is a single fence post, built like a fence: one unit of wood, metal or stone (`stuffCategories` Metallic, Woody, Stony; `costStuffCount` 1), 70 work, 40 hit points, and the fence's blueprint graphic and menu icons (the metal icon for metal). It stays standable. Its graphic is the vanilla fence (`Things/Building/Linked/Fence`, `Graphic_Appearances`, `linkType` Asymmetric) with no `linkFlags`, so it links to nothing and draws the atlas's lone-post piece, in the material's look and colour as a fence of that material would be. The folder has only `Fence_Atlas_Smooth` and `Fence_Atlas_Metal`, so wood and stone draw Smooth and metals draw Metal. Until 2026-12-21 it was a free, instant spot with no material; a post saved from then loads without one. Its comp, `CompGrazingPost`, subclasses `CompHitchingSpot`. The vanilla rope code reaches it through `GetComp<CompHitchingSpot>()`, which matches subclasses, so vanilla does three things for free:
- keeps the post's list of tied animals (`ropedPawns`)
- draws the hitch pin
- unties the animals when the post despawns (`Pawn_RopeTracker.RopingTick`)

The comp adds:
- `grazing` (on by default)
- `capacity` (6 by default, from 1 to 30)
- `reach` (from the settings' default for new posts, 8 unless changed; from 3 to 15)
- an animal filter, limited to rope-managed animals and allowing all of them by default

All of them are saved. Its gizmos replace the hitching spot's "Form caravan" with Graze (a toggle), Capacity and Reach (sliders) and Recall all (every post on the map). With several posts selected, Capacity and Reach show as one button whatever each post's value (`groupKeyIgnoreContent`, with `alsoClickIfOtherInGroupClicked` off), and the slider sets every selected post. Before, posts with different values showed a button each, and the slider set only the one clicked. The Animals tab draws the filter the way the pen marker's tab does.

**Which animals a post keeps.** `CompGrazingPost.Keeps(animal)` is true when all three hold:
- the post is grazing
- the animal passes the filter and isn't sick or wounded (`Takes`)
- the animal is among the first `Capacity` tied animals that pass it

Lowering the capacity, changing the filter or recalling therefore releases animals with no extra code. `GrazingUtility.IsGrazing(animal)` asks this of the post the animal is tied to.

**Pen and rope patches:**
- A postfix on `Pawn_RopeTracker.RopeToSpot`. Vanilla registers a tied animal with a hitching spot only when the spot's def is `CaravanPackingSpot`; the postfix does the same for grazing posts. That makes `IsRopedToHitchingPost` true, which also keeps vanilla's hitching-post fallback and its unrope-unnecessarily-roped job away.
- A prefix on `AnimalPenUtility.GetPenAnimalShouldBeTakenTo` returns null for animals that are grazing. Every pen roping goes through it: the "rope animals" and "rope roaming animals" work givers, "rebalance penned animals", and a pen roper picking up extra animals on the way. Once an animal is no longer kept (after a recall, filter change or capacity cut), the prefix lets the call through, and vanilla leads it back to a pen.

**Leading animals out.** `WorkGiver_TakeToGrazingPost` (Handling, priority 135, just above vanilla's "rope animals" at 130) mirrors vanilla's checks for which animals can be roped. It then picks the nearest post that:
- is grazing
- accepts the animal
- has room, counting animals already on their way (`GrazingUtility.CountBeingLedTo`, from rope jobs aimed at the post)
- isn't forbidden
- can be reached by both the roper and the led animal, fences included

It skips animals in a lord (caravan, ritual), animals marked for release, and animals in a mental state other than roaming. The job driver subclasses `JobDriver_RopeRoamerToHitchingPost`, so the roping, leading and tying up are vanilla. Only `ShouldOpportunisticallyRopeAnimal` is overridden, to pick up other animals bound for the same post.

**Not in the hitching-post list.** Posts aren't added to `ListerBuildings.allBuildingsHitchingPosts`, so vanilla never uses them as a general spot for unpenned livestock or for forming caravans.

**Scope.** Only rope-managed livestock (`Roamer` animals such as cows, muffalo, horses, alpacas and chickens) use posts. Pets aren't rope-managed; they follow their allowed area as before. The work giver doesn't need `Map.IsPlayerHome`, but vanilla's pen roping does, so a recall on a map that isn't a home leaves the animals tied.

**Food report** (`GrazingReport`, worked out at most once per 250 ticks and cached on the comp). It uses the cells within the post's reach that are walkable and reachable from the post. Food a cell holds is split evenly between the grazing posts whose reach covers it, so neighbouring posts don't both count it; recalled posts don't take a share. While placing, the new post shares with every grazing post. It's in the pen food tab's terms:
- **standing food:** grown plants that pasture animals eat, valued as `Plant.IngestedCalculateAmounts` values them (growth times the Nutrition stat), plus loose feed such as hay
- **regrowth per day:** `MapPastureNutritionCalculator.GetAverageNutritionPerDayToday` for each cell's terrain, skipping cells with a building other than the post, as `PenFoodCalculator` does
- **eaten per day:** `SimplifiedPastureNutritionSimulator.NutritionConsumedPerDay` for each animal the post keeps or is having led to it
- **days:** standing food divided by (eaten minus regrowth). It's infinite when regrowth keeps up or there's no herd.

The inspect pane shows the animal count, the food in reach and its regrowth, and either "lasts about N days" or "regrows as fast as they eat". It also gives the reason when the post recalled by itself. With nothing to eat in reach, it says so in red, and that no animals will be brought.

**Food checks.** A post must have food in reach before it gets animals:
- **Placing:** `PlaceWorker_GrazingReach.AllowsPlacing` refuses a cell with no standing food within the default reach ("Nothing for animals to eat within reach"). It uses `GrazingReport.ForFood`, the report without a herd.
- **Temperature:** `BestPostFor` also skips a post where the animal would be within 6°C of the edge of its safe temperature range (`GrazingHazards.SafeFor`), while temperature recall is on.
- **Leading:** `GrazingUtility.HasFoodFor` is one of `BestPostFor`'s conditions. The post's food must feed the herd plus the new animal for at least the grazed-out threshold, or regrow faster than they eat. With grazed-out recall off, any standing food is enough. Without this, a post would fill up and then recall everyone at its next check. The food side comes from the cached report; the herd side (`GrazingReport.HerdEatenPerDay`) is worked out fresh, so animals sent in the same work scan are counted.

**Reach** (`RopeReach`). The game lets any animal tied to a spot go 8 cells from it (`Pawn_RopeTracker.RopeLength`), hard-coded in three places that matter here. For an animal tied to a grazing post, each uses the post's reach instead; every other tied animal keeps 8:
- **Eating:** `FoodUtility.BestFoodSourceOnMap`'s food validator, a lambda that only sees the eater through a captured local. A prefix and finalizer on `BestFoodSourceOnMap` keep the eater in a `[ThreadStatic]`. A transpiler on each compiler-generated method in `FoodUtility`'s nested types that loads `8f` straight before calling `IntVec3.InHorDistOf(IntVec3, float)` swaps the `8f` for `RopeReach.ForFoodGetter()`.
- **Fleeing:** `CellFinderLoose.CanFleeToLocation(Pawn, IntVec3)`. A transpiler swaps the same `8f` for `RopeReach.For(pawn)`.
- **Wandering:** `JobGiver_WanderRoped` wanders within its `wanderRadius` of 6, two inside the rope. Think-tree nodes are shared, so a prefix sets the radius to the reach minus 2 for the call, and a finalizer puts 6 back.

The fourth hard-coded 8, in `Pawn_PathFollower`, is how far a pawn leading animals lets them trail, so it's left alone. If either transpiler doesn't find its `8f`, it logs a warning and leaves the method as it was.

**Reach ring.** The post's reach is drawn while it's selected (`PostDrawExtraSelectionOverlays`); the default reach is drawn while one is being placed (`PlaceWorker_GrazingReach`).

**Automatic recalls** (`GrazingMapComponent`, every 250 ticks, offset by map). Each post records why it recalled itself (`RecallReason`, saved). The player setting Graze, or Recall all, clears that reason, so a recall the player made is never undone automatically.
**Dangers** recall a post and send it back out once they're gone. Each check works out the danger at each post, in this order:
- **Threat** (setting "Recall grazing animals during threats": Near the posts, the default; Anywhere on the map; or Never). Threats are what `GenHostility.AnyHostileActiveThreatToPlayer` counts: each target in `attackTargetsCache.TargetsHostileToFaction` that passes `IsActiveThreatToPlayer`. Wild predators hunting one of the player's animals also count (a wild pawn whose job is `PredatorHunt` on a player animal); they aren't hostile to the colony, so the game's check misses them. With Near the posts, a post recalls only while a threat is within the threat distance of it (default 40, from 10 to 100); posts further away keep grazing. With Anywhere, any threat recalls every post. Settings saved before 2026-12-21 had a single switch; on load it becomes Near the posts, or Never if it was off.
- **Weather** (setting "Recall in harmful weather", on by default): an unroofed post recalls while Toxic Fallout, Noxious Haze (Biotech) or Blood Rain (Anomaly) is active on the map (`GrazingHazards.HarmfulConditionAt`).
- **Temperature** (setting "Recall in temperatures the animals can't stand", on by default): a grazing post recalls when the temperature at its cell comes within 2°C of the edge of the range every animal in its herd can safely stand (`SafeTemperatureRange`, where hypothermia and heatstroke start). A post recalled for any danger remembers its herd's range (`RecallSafeRange`, saved).

A post recalled for a danger records the reason and the last tick it was there (`LastHazardTick`, saved). It grazes again once the danger has been gone for an hour (`ResumeDelayTicks`), unless "Graze again once the danger is over" is off. "Gone" has a margin, so a danger at the edge doesn't switch the post back and forth: a threat must be 10 cells beyond the threat distance (`ThreatMargin`), and the temperature 6°C inside the remembered range. Until then each check restarts the wait. A danger arriving at a post recalled for another updates the reason. Once a threat or the weather has passed, a temperature the herd can't stand still keeps the post recalled, and becomes the reason (`TooColdOrHotToResume`). Posts the player recalled, or that recalled as grazed out or for a launch, are left alone. Recalls get one message per kind of danger, and resumes one message.

- **Grazed out** (setting "Recall when grazed out", on by default, threshold 0.5 days, adjustable from 0.25 to 3): a grazing post with a herd, whose regrowth doesn't keep up and whose food lasts less than the threshold, recalls with reason GrazedOut and a message. It remembers what its herd ate per day (`GrazedOutEatenPerDay`, saved). With "Graze again once the grass grows back" on (the default), it grazes again once its food could feed that herd for twice the threshold, and at least a day. Otherwise it stays recalled until the player switches it back on.
- **Launch** (Odyssey; setting "Recall before a gravship launch", on by default). A postfix on `Precept_GravshipLaunch.GetRitualBeginWindow`, which opens the launch ritual's dialog, recalls every grazing post that isn't on substructure (`GrazingUtility.IsOnGravship`), with reason Launch and a message. That keeps handlers from leading more animals out. The posts stay recalled if the launch is cancelled. The dialog pauses the game, so handlers can only lead animals back if it's closed again. While the launch dialog is open, a postfix on `Dialog_BeginRitual.DrawExtraInfo` (drawn every frame; only for `Dialog_BeginGravshipLaunch`) adds a line about the grazing animals off the ship (`GrazingUtility.AnimalsNotAboard`: tied to a post off the substructure or being led by someone, and not standing on it). With "Board colony animals" ticked, it says they will walk aboard by themselves; unticked, it says in red that they'll be left behind. In green, all are back aboard. Maps without grazing posts get no line.

**Boarding a gravship.** With "Board colony animals" ticked, `RitualBehaviorWorker_GravshipLaunch.TryExecuteOn` puts every colony animal in the engine's `pawnsToBoard`, and `JobGiver_BoardOrLeaveGravship` (constant think tree, every 30 ticks) walks each aboard. The launch waits for them. Vanilla leaves them tied, so ropes stretched across the map, and after a cancelled launch the animals couldn't reach their posts from behind the ship's doors.
- A postfix on `TryExecuteOn` (`GrazingUtility.UntieBoarding`) unties them from their posts, and stops handlers outside the launch crew who are leading or fetching them.
- While an animal is in `pawnsToBoard` (`GrazingUtility.IsBoardingGravship`), handlers don't lead it to a pen, a hitching spot or a post. This covers every boarding animal, not only those that grazed: the prefix on `GetPenAnimalShouldBeTakenTo`, one on `GetHitchingPostAnimalShouldBeTakenTo`, and `BusyElsewhere`.

**Dropped ropes.** When a tied animal can't reach its post, `Pawn_RopeTracker.RopingTick` drops the rope but leaves the animal on the post's list, where it counted as grazing and no handler fetched it. `CompGrazingPost.ForgetUntied`, in the 250-tick check, takes it off.

**Mounts** (`MountCompat`; Giddy-Up and Mount Ownership, both optional, no build references). Both keep handlers off mounts by patching the pen work giver and the game's own rope jobs, which `WorkGiver_TakeToGrazingPost` and `Ordo_RopeToGrazingPost` don't go through. Until 2027-01-01 our handlers pulled riders off mid-ride and took mounts waiting for their rider.
- `MountCompat.LeftForRider(handler, animal)` is true for an animal whose job, or a queued one, is Giddy-Up's `Mounted` or `WaitForRider`, and for one Mount Ownership counts as parked where its rider works while that rider is awake (`MountUsageGameComponent.TryGetParkedWorkAnchor`, by reflection). The rider themselves may lead it to a post. The work giver, the pick-up of extra animals and the running job (`FailOn`, for someone mounting while the handler walks over) all ask it.
- **Stretched ropes.** Mount Ownership's postfix on `JobGiver_Wander.TryGiveJob` sends a parked mount that is, or would wander, over 18 cells from its parking cell back there, without looking at the rope. A rider leading their own mount to a post is enough: roping ends the ride, which parks the mount on the spot, and once tied it walked back there still tied. The finalizer on `JobGiver_WanderRoped.TryGiveJob` (`RopeReach.KeepInReach`) replaces any wander beyond the post's reach with one inside it, whichever mod asked. It finds the post by the rope's cell: tying ends the animal's job, and the game picks the next one inside `CreateRope`, before the `RopeToSpot` postfix has registered the animal with the post.

**Sick and wounded animals** (setting "Recall sick and wounded animals", on by default). Only the sick animal is recalled, not the post: `CompGrazingPost.Takes` turns it down (`GrazingHazards.RecalledSick`), so vanilla leads it back to a pen, its place is free for another, and no handler leads it out until it has recovered. Sick is the game's own `HediffSet.AnyHediffMakesSickThought`: visible diseases, infections, parasites and toxic buildup. Tending alone doesn't end it, so the animal doesn't go back and forth between tends. Old-age conditions don't count. Wounded is an injury or freshly lost part that needs tending (`Hediff.TendableNow`), so a tended wound, a healed one and a scar don't count. The inspect pane says how many tied animals are sick or wounded and waiting for a handler. With no usable pen they stay tied, as after any recall.

**Alert** (`Alert_AnimalsGrazingOffGravship`, Odyssey only). On a map with a `Building_GravEngine`, it lists animals tied to posts whose cell has no substructure foundation (`GrazingUtility.IsOnGravship`: `TerrainGrid.FoundationAt(...).IsSubstructure`, the test `GravshipUtility` uses). Vanilla's own left-behind warning only shows once launch is pressed.

## Testing

**Profiles:**
- `animalgrazing`: Harmony, Core, RimBridgeServer and the mod.
- `animalgrazing-headless`: the same with no window.
- `animalgrazing-odyssey` and its `-headless` twin: the same plus Odyssey, for the launch and alert scenarios. It runs every scenario.

**Scenarios** (`tools/BridgeTools/Scenarios/AnimalGrazingScenarios.cs`). The `ai` scenarios build a fenced pen with a gate on the left of the site, posts on the right, and a handler who does only Handling. The others tie cows to posts directly with `RopeToSpot`, and call `GrazingMapComponent.Check` rather than wait for its interval. Scenarios that change a setting put it back in a `finally`.

| Suite | Scenario | What it checks |
|---|---|---|
| `setup` | `setup_defs_and_patches` | The def, comp and work giver; every patch, the two transpilers included (the launch postfix with Odyssey); the post's four gizmos (no Form caravan); a new post has the default reach, grazes and takes cows; the post draws as a linked fence graphic with the texture a wooden fence draws, a steel post draws the metal texture, the post costs one unit of material, and its menu icon loads |
| `ai` | `ai_graze_up_to_capacity_then_spill` | Three cows and two posts of capacity 1: one cow goes to each post, the third stays in the pen, and after 2000 more ticks the two still graze |
| | `ai_post_filter_keeps_others_penned` | A post that won't take pigs leads the cow out and leaves the pig in the pen |
| | `ai_recall_returns_to_pen` | Switching the post to recall: the cow is led back into the pen and the post no longer lists it |
| | `ai_removing_post_unties` | Destroying the post unties its cow |
| `food` | `food_report_counts_reach_and_herd` | With the plants cleared: standing food is exactly the four grown grasses and the hay in reach, not the hay out of reach. No herd means no end date. A tied cow makes a herd of one eating its daily need. The inspect string shows the food |
| `food`, `recall` | `food_grazed_out_recalls` | On concrete with nothing to eat: with the setting off the post keeps grazing; on, it recalls as grazed out, the cow is no longer kept, the inspect string says why, and the post stays recalled |
| `food` | `food_placement_needs_food` | Placing a post is refused on bare concrete with no plants in reach, and allowed once there's grass in reach |
| | `food_post_takes_only_what_it_can_feed` | On concrete, with hay for one cow for three-quarters of a day: the post takes the first cow but not a second; with grazed-out recall off, it takes the second too |
| `ai`, `food` | `ai_no_food_no_animals` | A handler leaves the cow in the pen when the only post has nothing to eat in reach; the post isn't recalled, and its inspect string says there's nothing to eat |
| `recall` | `recall_threat_and_resume` | Anywhere on the map: a manhunter recalls the grazing post with reason Threat; once it's gone the post waits, then grazes again after an hour, while a post the player recalled stays recalled. Never: a threat doesn't recall |
| | `recall_threat_near_posts_only` | Near the posts, distance 10: the post 6 cells from a manhunter recalls, the one 37 cells away doesn't; with resuming off, the recalled post stays recalled after the threat |
| `recall`, `alert` | `recall_launch_posts_off_ship` (Odyssey) | Calling the launch postfix: with the setting off nothing is recalled; on, the post off the substructure is recalled with reason Launch and says why, and the one on it keeps grazing |
| `reach`, `food` | `reach_limits_food` | On bare concrete with one stack of hay: a tied cow's food search finds hay 6 cells off at reach 8, not at 4; hay 10 cells off at reach 12, not at 8. The report covers more cells with more reach, and reach is capped at 15 |
| `reach` | `reach_limits_wander_and_flee` | Reach 12 lets the cow flee 10 cells, which 8 doesn't; 60 wander jobs at reach 12 go beyond the game's 6 cells but never beyond 10; the shared wander giver's radius is back at 6 after |
| `recall` | `recall_threat_hysteresis` | Distance 10: a manhunter 8 cells off recalls the post; at 14 cells (inside the margin) it stays recalled and the wait restarts; at 26 cells it still waits within the hour and grazes again after it |
| | `recall_hunting_predator` | A wild cougar isn't a hostile threat and doesn't recall the post until it hunts the tied cow; then the post recalls with reason Threat |
| | `recall_temperature` | In a closed, roofed room: 20°C below the cow's safe minimum recalls the post for temperature and the inspect string says it's too cold; handlers won't bring another cow; 3°C inside the range keeps it recalled; at 15°C it waits an hour, then grazes again |
| | `recall_temperature_outlasts_threat` | A threat comes and goes while the cold keeps the post recalled: an hour later it stays recalled, for temperature. The same when the cold sets in during the threat. With temperature recall off it grazes again |
| | `recall_harmful_weather` | Toxic fallout recalls an open post with reason Weather, named in the inspect string; once it ends and an hour passes the post grazes again; with the setting off fallout doesn't recall |
| `ai`, `recall` | `ai_sick_animal_returns_to_pen` | Of two grazing cows one gets the flu: the post keeps only the other, and the inspect string counts the sick one; with the setting off it keeps both. A handler leads the sick cow to the pen, where it stays for 2000 ticks while the other grazes; once cured it is led out again |
| `recall` | `recall_wounded_until_tended` | A post doesn't keep a cow with an untended cut or a freshly lost ear, and keeps it once each is tended, and with a scar; with the setting off it keeps a wounded cow |
| `food`, `recall` | `food_regrowth_resumes` | A grazed-out post remembers what its herd ate; with food for that herd for a day and a half, it stays recalled with the setting off and grazes again with it on |
| `food` | `food_overlapping_posts_share` | Hay in reach of two grazing posts counts half for each; a post being placed beside both counts a third; with one recalled, the other counts it all |
| `ui` | `ui_multi_select_sets_all` | Two selected posts with different capacity and reach: each button groups into one that doesn't click the other, opens one slider, and the slider sets both posts |
| `ui`, `alert` | `ui_launch_dialog_line` (Odyssey) | The extra-info postfix is in place; the launch line names a cow tied off the ship, as left behind or as walking aboard by itself depending on the checkbox; a cow standing on the ship counts as aboard; it says all are back aboard once the cow is untied |
| `state` | `state_settings_survive_save` | A post's recall and reason, capacity, reach and filter save and load |
| `ai`, `alert` | `ai_launch_boards_then_cancel` (Odyssey) | Starts a launch through the game's own `TryExecuteOn` with two cows tied outside a walled ship: both are untied, no pen or hitching spot takes them, and they walk aboard with no handler leading them. After the game's cleanup for a cancelled launch nothing is tied, and once the post grazes again a handler leads both out. There's no pilot or fuel, so the ritual itself doesn't run |
| `state` | `state_dropped_rope_forgotten` | A cow whose rope the game dropped is still on the post's list until the next check, which takes it off; a tied cow stays |
| `alert` | `alert_off_gravship` (Odyssey) | No alert without a grav engine. With one, the cow tied off the substructure is named and the cow tied on it isn't |

**Mount scenarios** (`mounts` suite, `animalgrazing-mounts` profile: Giddy-Up, Mount Ownership and Saddlebound): a tied horse is untied when mounted; a ridden, a waiting and a parked horse are left alone by handlers; a rider leads their own mount to the post; and a parked horse tied 21 cells from its parking cell stays in reach. Without the fixes, the ridden and waiting ones fail, and the parked one walks 21 cells off on its rope.

**Results**, 2026-12-28: `animalgrazing-odyssey-headless`, 30 of 30 pass, `ai_launch_boards_then_cancel` and `state_dropped_rope_forgotten` included.

**Earlier results**, 2026-12-21:
- `animalgrazing-odyssey-headless`: 25 of 25 pass.
- `animalgrazing-headless`: 22 pass, and the 3 Odyssey scenarios are skipped. The runner flagged the weather changing during `ai_no_food_no_animals`'s 3,000-tick wait, which is the game's weather, not the mod. Its settings check also caught the scenarios' settings snapshot missing the three newest settings, now fixed.
- No warnings or errors in either log. In an earlier run, the only warning was the test kit's `Stage.Worker` discarding a generated colonist who can't do Handling. In phase 1, one cow led out, tied, recalled and led back took 1,380 ticks.

**Not tested yet:**
- saving and reloading with animals tied to a post (the save scenario covers the post's own state only)
- the user's gravship and whole mod list (MultiFloors among them; Giddy-Up and Mount Ownership have scenarios of their own)
- a landed gravship map
- how the food readout's numbers look on a real biome
- how the post looks: the texture is checked, but headless runs can't take a screenshot

## History

- 2026-12-20: designed, and phase 1 built: the post, Graze/Recall, capacity, filter, the work giver and the pen override.
- 2026-12-20: phase 2: the food report and readout, the reach ring, recall during threats and when grazed out (with settings), and the off-gravship alert.
- 2026-12-21: food checks: a post can't be placed with nothing to eat in reach, and handlers only lead an animal to a post whose food will feed it. Test posts now get grass planted around them, so the `ai` scenarios don't depend on the test map's plants.
- 2026-12-21: recall before a gravship launch; threat recall near the posts or anywhere, with a distance and an option not to resume; reach set per post, with a default in the settings; the post drawn as a lone wooden fence post. Four more scenarios.
- 2026-12-21: food shared between overlapping posts; hunting predators count as threats; a margin and an hour's wait before grazing again after a danger; Capacity and Reach set every selected post; recall in temperatures the herd can't stand and in harmful weather; graze again once the grass grows back; a line in the launch dialog listing animals not aboard; the post built from wood, metal or stone like a fence. Eight more scenarios.
- 2026-12-26: a threat or bad weather passing no longer sends the herd back into a temperature it can't stand. The later danger replaced the reason, and the temperature was only checked for a post recalled for it.
- 2026-12-28: a sick animal is led back to its pen by itself and stays there until it has recovered, and so is a wounded one until its wounds are tended or healed, with a setting. Two more scenarios.
- 2026-12-28: animals boarding a gravship are untied from their posts and left alone by handlers; the launch dialog follows "Board colony animals"; an animal whose rope the game dropped no longer stays on its post's list. Two more scenarios.
- 2026-12-29: `ai_launch_boards_then_cancel` crashed whenever its random handler could pilot (Intellectual), as the launch then went on without role assignments. The handler now can't, on purpose. No change to the mod.
- 2027-01-01: animals tied to a post no longer walk off on a stretched rope when Mount Ownership sends them back to where they were parked, and handlers leave mounts that are ridden, waiting or parked to their riders. Six more scenarios, with their own profile.

## Plan

1. **Done.** Post, comp, Graze/Recall, work giver, pen override.
2. **Done.** Food readout, reach ring, threat and grazed-out recalls, off-gravship alert.
3. **Done.** Reach set per post.

## Open questions

- Should a recalled post with nobody tied to it remove itself?
- The days estimate treats all standing food as equally reachable and the season's regrowth as steady; it may need tuning once seen in a real game.
