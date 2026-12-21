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

**The post** (`Ordo_GrazingPost`) is a copy of the caravan hitching spot: free, instant, standable, `FloorEmplacement`. It uses the hitching spot's texture tinted green, until it has its own. Its comp, `CompGrazingPost`, subclasses `CompHitchingSpot`. The vanilla rope code reaches it through `GetComp<CompHitchingSpot>()`, which matches subclasses, so vanilla does three things for free:
- keeps the post's list of tied animals (`ropedPawns`)
- draws the hitch pin
- unties the animals when the post despawns (`Pawn_RopeTracker.RopingTick`)

The comp adds:
- `grazing` (on by default)
- `capacity` (6 by default, from 1 to 30)
- an animal filter, limited to rope-managed animals and allowing all of them by default

All three are saved. Its gizmos replace the hitching spot's "Form caravan" with Graze (a toggle), Capacity (a slider) and Recall all (every post on the map). The Animals tab draws the filter the way the pen marker's tab does.

**Which animals a post keeps.** `CompGrazingPost.Keeps(animal)` is true when all three hold:
- the post is grazing
- the animal passes the filter
- the animal is among the first `Capacity` tied animals that pass it

Lowering the capacity, changing the filter or recalling therefore releases animals with no extra code. `GrazingUtility.IsGrazing(animal)` asks this of the post the animal is tied to.

**Two patches:**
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

**Food report** (`GrazingReport`, worked out at most once per 250 ticks and cached on the comp). It uses the cells within 8 of the post (`Pawn_RopeTracker.RopeLength`, the distance `FoodUtility` lets a roped animal eat at) that are walkable and reachable from the post. It's in the pen food tab's terms:
- **standing food:** grown plants that pasture animals eat, valued as `Plant.IngestedCalculateAmounts` values them (growth times the Nutrition stat), plus loose feed such as hay
- **regrowth per day:** `MapPastureNutritionCalculator.GetAverageNutritionPerDayToday` for each cell's terrain, skipping cells with a building other than the post, as `PenFoodCalculator` does
- **eaten per day:** `SimplifiedPastureNutritionSimulator.NutritionConsumedPerDay` for each animal the post keeps or is having led to it
- **days:** standing food divided by (eaten minus regrowth). It's infinite when regrowth keeps up or there's no herd.

The inspect pane shows the animal count, the food in reach and its regrowth, and either "lasts about N days" or "regrows as fast as they eat". It also gives the reason when the post recalled by itself. With nothing to eat in reach, it says so in red, and that no animals will be brought.

**Food checks.** A post must have food in reach before it gets animals:
- **Placing:** `PlaceWorker_GrazingReach.AllowsPlacing` refuses a cell with no standing food in reach ("Nothing for animals to eat within reach"). It uses `GrazingReport.ForFood`, the report without a herd.
- **Leading:** `GrazingUtility.HasFoodFor` is one of `BestPostFor`'s conditions. The post's food must feed the herd plus the new animal for at least the grazed-out threshold, or regrow faster than they eat. With grazed-out recall off, any standing food is enough. Without this, a post would fill up and then recall everyone at its next check. The food side comes from the cached report; the herd side (`GrazingReport.HerdEatenPerDay`) is worked out fresh, so animals sent in the same work scan are counted.

**Reach ring.** The 8-cell reach is drawn while the post is selected (`PostDrawExtraSelectionOverlays`) and while it's being placed (`PlaceWorker_GrazingReach`).

**Automatic recalls** (`GrazingMapComponent`, every 250 ticks, offset by map). Each post records why it recalled itself (`RecallReason`, saved). The player setting Graze, or Recall all, clears that reason, so a recall the player made is never undone automatically.
- **Threat** (setting "Recall during threats", on by default): while `GenHostility.AnyHostileActiveThreatToPlayer` holds, every grazing post recalls with reason Threat. Once it no longer holds, those posts graze again. Each change gets one message.
- **Grazed out** (setting "Recall when grazed out", on by default, threshold 0.5 days, adjustable from 0.25 to 3): a grazing post with a herd, whose regrowth doesn't keep up and whose food lasts less than the threshold, recalls with reason GrazedOut and a message. It stays recalled until the player switches it back on.

**Alert** (`Alert_AnimalsGrazingOffGravship`, Odyssey only). On a map with a `Building_GravEngine`, it lists animals tied to posts whose cell has no substructure foundation (`TerrainGrid.FoundationAt(...).IsSubstructure`, the test `GravshipUtility` uses). Vanilla's own left-behind warning only shows once launch is pressed.

## Testing

**Profiles:**
- `animalgrazing`: Harmony, Core, RimBridgeServer and the mod.
- `animalgrazing-headless`: the same with no window.
- `animalgrazing-odyssey` and its `-headless` twin: the same plus Odyssey, for the `alert` suite.

**Scenarios** (`tools/BridgeTools/Scenarios/AnimalGrazingScenarios.cs`). The `ai` scenarios build a fenced pen with a gate on the left of the site, posts on the right, and a handler who does only Handling. The others tie cows to posts directly with `RopeToSpot`, and call `GrazingMapComponent.Check` rather than wait for its interval. Scenarios that change a setting put it back in a `finally`.

| Suite | Scenario | What it checks |
|---|---|---|
| `setup` | `setup_defs_and_patches` | The def, comp and work giver; both patches; the post's three gizmos (no Form caravan); a new post grazes and takes cows |
| `ai` | `ai_graze_up_to_capacity_then_spill` | Three cows and two posts of capacity 1: one cow goes to each post, the third stays in the pen, and after 2000 more ticks the two still graze |
| | `ai_post_filter_keeps_others_penned` | A post that won't take pigs leads the cow out and leaves the pig in the pen |
| | `ai_recall_returns_to_pen` | Switching the post to recall: the cow is led back into the pen and the post no longer lists it |
| | `ai_removing_post_unties` | Destroying the post unties its cow |
| `food` | `food_report_counts_reach_and_herd` | With the plants cleared: standing food is exactly the four grown grasses and the hay in reach, not the hay out of reach. No herd means no end date. A tied cow makes a herd of one eating its daily need. The inspect string shows the food |
| `food`, `recall` | `food_grazed_out_recalls` | On concrete with nothing to eat: with the setting off the post keeps grazing; on, it recalls as grazed out, the cow is no longer kept, the inspect string says why, and the post stays recalled |
| `food` | `food_placement_needs_food` | Placing a post is refused on bare concrete with no plants in reach, and allowed once there's grass in reach |
| | `food_post_takes_only_what_it_can_feed` | On concrete, with hay for one cow for three-quarters of a day: the post takes the first cow but not a second; with grazed-out recall off, it takes the second too |
| `ai`, `food` | `ai_no_food_no_animals` | A handler leaves the cow in the pen when the only post has nothing to eat in reach; the post isn't recalled, and its inspect string says there's nothing to eat |
| `recall` | `recall_threat_and_resume` | A manhunter recalls the grazing post with reason Threat; once it's gone the post grazes again, while a post the player recalled stays recalled. With the setting off a threat doesn't recall |
| `state` | `state_settings_survive_save` | A post's recall and reason, capacity and filter save and load |
| `alert` | `alert_off_gravship` (Odyssey) | No alert without a grav engine. With one, the cow tied off the substructure is named and the cow tied on it isn't |

**Results**, 2026-12-21, `animalgrazing-odyssey-headless`: 13 of 13 pass. The only warning in the log comes from the test kit's `Stage.Worker` discarding a generated colonist who can't do Handling. On 2026-12-20 `animalgrazing-headless` passed everything but the Odyssey-only `alert_off_gravship`, which it skips. In phase 1, one cow led out, tied, recalled and led back took 1,380 ticks.

**Not tested yet:**
- saving and reloading with animals tied to a post (the save scenario covers the post's own state only)
- the user's gravship and whole mod list (Giddy-up, Companion Mounts and MultiFloors patch the same roping methods)
- a landed gravship map
- how the food readout's numbers look on a real biome

## History

- 2026-12-20: designed, and phase 1 built: the post, Graze/Recall, capacity, filter, the work giver and the pen override.
- 2026-12-20: phase 2: the food report and readout, the reach ring, recall during threats and when grazed out (with settings), and the off-gravship alert.
- 2026-12-21: food checks: a post can't be placed with nothing to eat in reach, and handlers only lead an animal to a post whose food will feed it. Test posts now get grass planted around them, so the `ai` scenarios don't depend on the test map's plants.

## Plan

1. **Done.** Post, comp, Graze/Recall, work giver, pen override.
2. **Done.** Food readout, reach ring, threat and grazed-out recalls, off-gravship alert.
3. **Optional:** reach set per post. 8 cells is hard-coded in `FoodUtility`, `JobGiver_WanderRoped`, `CellFinderLoose` and `Pawn_PathFollower`, so it needs transpilers.

## Open questions

- The post needs its own texture.
- Should a recalled post with nobody tied to it remove itself?
- The days estimate treats all standing food as equally reachable and the season's regrowth as steady; it may need tuning once seen in a real game.
