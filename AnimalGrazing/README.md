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

## Testing

**Profiles:**
- `animalgrazing`: Harmony, Core, RimBridgeServer and the mod.
- `animalgrazing-headless`: the same with no window.

**Scenarios** (`tools/BridgeTools/Scenarios/AnimalGrazingScenarios.cs`). Each builds a fenced pen with a gate on the left of the site, posts on the right, and a handler who does only Handling.

| Suite | Scenario | What it checks |
|---|---|---|
| `setup` | `setup_defs_and_patches` | The def, comp and work giver; both patches; the post's three gizmos (no Form caravan); a new post grazes and takes cows |
| `ai` | `ai_graze_up_to_capacity_then_spill` | Three cows and two posts of capacity 1: one cow goes to each post, the third stays in the pen, and after 2000 more ticks the two still graze |
| | `ai_post_filter_keeps_others_penned` | A post that won't take pigs leads the cow out and leaves the pig in the pen |
| | `ai_recall_returns_to_pen` | Switching the post to recall: the cow is led back into the pen and the post no longer lists it |
| | `ai_removing_post_unties` | Destroying the post unties its cow |

**Results**, 2026-12-20, `animalgrazing-headless`: 5 of 5 pass, with no warnings or errors in the log. One cow led out, tied, recalled and led back took 1,380 ticks.

**Not tested yet:**
- saving and reloading with animals tied to a post
- the user's gravship and whole mod list (Giddy-up, Companion Mounts and MultiFloors patch the same roping methods)
- a landed gravship map

## History

- 2026-12-20: designed, and phase 1 built: the post, Graze/Recall, capacity, filter, the work giver and the pen override.

## Plan

1. **Done.** Post, comp, Graze/Recall, work giver, pen override.
2. **Grazing information and safety:**
   - a readout on the post, "Grazing: N days for M animals" (edible plant nutrition in reach divided by the herd's daily need)
   - the 8-cell reach drawn as a ring while selected
   - recall on threat (raid or manhunters), as a setting
   - recall when grazed out, as a setting
   - an alert, "N animals grazing outside the gravship"
3. **Optional:** reach set per post. 8 cells is hard-coded in `FoodUtility`, `JobGiver_WanderRoped`, `CellFinderLoose` and `Pawn_PathFollower`, so it needs transpilers.

## Open questions

- The post needs its own texture.
- Should a recalled post with nobody tied to it remove itself?
