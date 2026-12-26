# Saddlebound

Shows "Saddlebound" in game, package ID `Ordo.Saddlebound`. It adds Ideology memes and precepts built around riding with Giddy-Up, so riding becomes a cultural practice: how often pawns ride, fighting from the saddle, and how mounts are treated. Owning a personal mount and horse-specific bonuses are left to other mods (see [Overlap](#overlap-with-other-mods)).

This README replaces the design handoff of 2026-11-14. Version 1 is built. Version 2's plan is under [Planned](#planned).

## Dependencies

- **Hard:** Harmony, Ideology, **Giddy-Up 2 - Continued** (`MemeGoddess.GiddyUp`, Workshop `3674332861`, v2.2.5 when built, supports 1.4–1.7). It's all-in-one: Core, Ride and Roll, Battle Mounts and Caravans ship in one mod and are switched on in its settings.
- **Optional:** Vanilla Ideology Expanded - Memes and Structures (`VanillaExpanded.VMemesE`). When it's loaded, the Riding precepts list its `VME_Nomad` meme among their associated memes (`MayRequire` in the XML). Not yet tested with it loaded.
- **Optional: MultiFloors** (`telardo.MultiFloors`, Workshop 3384660931, 1.6 only, loaded on 1.7 from its 1.6 folder). Each level of a base is its own map, so `HasRideableMount` also looks at the player's animals on the other levels of the pawn's map (`src/MultiFloorsLevels.cs`, whose NoInlining method only runs when it's active).
- **Build:** `GiddyUpCore.dll` is referenced directly from the Workshop folder (`Private=false`). Every call into it is in `src/GiddyUpAdapter.cs`, so an API change breaks one file. Soft dependencies, when they get code, go through reflection as Tweaks does.

## What's in it

| Def | What it does |
|---|---|
| **Horde Riders** meme (`Ordo_HordeRiders`, Misc) | "The saddle is our home; to walk is to be lesser." Requires Riding: Essential and Mounted Glory: Glorious. Factions with it raid, trade and visit mostly mounted. Has its own name rules, myth and symbol packs. |
| **Riding: Disliked** | Mounting gives "had to ride" −2 for a day. Conflicts with Horde Riders. |
| **Riding: Respected** | "Rode recently" +2 while riding and for a day after. |
| **Riding: Essential** | +3 while riding and for a day after. Nothing on day 2. −2 from day 2 and −5 from day 4 without riding, but only while there's an animal the pawn could ride. |
| **Mount Death: Mourned** | When a player animal that's been ridden dies, every colonist gets "our mount died" −4. Its usual rider also gets "my mount died" −4, so −8 in all. |
| **Mounted Glory: Glorious** | Killing an enemy while mounted gives "killed from the saddle" +3 for 3 days, stacking 3 times. |
| **Preferred mounts** (up to 3 species per ideoligion) | Mounting a preferred species gives "rode a preferred mount" +2 for a day. With Riding: Essential, mounting any other species gives "rode a lesser mount" −1. Chosen in the ideoligion editor's own "Preferred mounts" section. Generated ideoligions get 2 with Horde Riders, 1 with Riding: Respected or Essential, and none otherwise. |
| **Horde mounts** (setting, on by default) | Horde Riders factions try to mount 90% of their raiders, traders, travelers and visitors, in place of Giddy-Up's mount chances. |
| **Pleasure ride** (recreation, setting on by default) | A colonist saddles a mount they may ride and rides a loop outdoors near home for about 6000 ticks. "Riding" recreation, a little Animals XP, ×1.2 joy on a preferred species. Never with Riding: Disliked; ×1.5 as often with Respected, ×2 with Essential or Horde Riders. |

Icons are vanilla placeholders: the rancher meme icon, and the animal connection, bonding and raiding issue icons.

## How it works

**Tracking riding** (`RidingTracker`, a saved `GameComponent`): postfixes on Giddy-Up's `MountUtility.Mount` (private, found with `AccessTools`) and `MountUtility.Dismount` record each rider's last riding tick, on mounting and on dismounting. It's keyed by thing ID and stores ticks, not live state.
- **Riding now** means `IsMounted()`, or in a world caravan with the mount Giddy-Up paired them with (`ReservedMount`) in the same caravan. A pawn riding for days without dismounting counts as riding the whole time.
- **A pawn the tracker hasn't seen** starts its count when first asked, so new colonists and old saves don't start at −5.
- **Gone pawns are forgotten on save.** A death removes a pawn's records at once; other pawns the game discards, such as mounted raiders who fled, are dropped when the game saves: any rider or mount not among `PawnsFinder.AllMapsWorldAndTemporary_AliveOrDead` (`RidingTracker.PruneGone`). One missed only loses its ride counts, and its time since riding starts again.
- **Per mount,** it counts rides by each rider. The usual rider is the living player pawn who rode it most, ties going to the last rider.
- **Why not the `ExtendedPawnData.Mount` setter:** it's a one-line `set => _mount = value;`, which the JIT may inline into its callers, so a postfix may never run. Every mount goes through `Mount` (from `GoMount` with `Instant`, which the mount job calls when it ends), apart from the WTH mechanoid raid patch, which sets the field for raider mechs and doesn't matter here.

**Thoughts:**
- **Riding:** situational thoughts with C# workers, `ThoughtWorker_Precept_RodeRecently` and `ThoughtWorker_Precept_RidingEssential`. "Had to ride" comes from the `Ordo_Mounted` history event, fired in the `Mount` postfix with the rider as doer, only for the player's pawns.
- **Mount death and glory:** history events with vanilla comps, all XML. `Ordo_MountDied` has no doer, so every free colonist hears of it (`PreceptComp_KnowsMemoryThought`). `Ordo_OwnMountDied` and `Ordo_KilledFromSaddle` have the rider or killer as doer (`PreceptComp_SelfTookMemoryThought`). A prefix on `Pawn.Kill` decides what to fire before the death (the victim's faction, the killer still mounted), and the postfix fires it once the pawn is dead.
- **Essential's penalties** check `HasRideableMount`: an animal on the pawn's map (with MultiFloors, on any level of it), or in their caravan, that Giddy-Up would let them ride. That means its mod options, faction, tameness and "who may ride" setting, and the rider being old enough. The answer is cached per pawn for an hour of game time.
- **The Riding precepts** have `enabledForNPCFactions` off. NPC pawns aren't tracked off the map, and their mood doesn't matter.

**Preferred mounts** (`src/PreferredMounts.cs`): modelled on vanilla's venerated animals, with one precept per species (`Ordo_PreferredMount`) in an issue that allows several.
- **Its own class:** `Precept_PreferredMount` extends `Precept_ThingDef`, not `Precept_Animal`, because vanilla treats every `Precept_Animal` as a venerated animal (`Ideo.IsVeneratedAnimal`, `PreceptWorker_Animal.CanUse`).
- **Editor:** `IdeoUIUtility.DoPrecepts` draws its sections by exact precept class, so a postfix adds a "Preferred mounts" section by calling vanilla's own `DoPreceptsInt` (private, reached through the publicizer). That gives the cards, the "Add mount..." button and the species menu for free.
- **Choices:** `PreceptWorker_PreferredMount` offers every race in Giddy-Up's `MountableCache`, so only species Giddy-Up lets anyone ride, and not one already chosen.
- **Weights for generation:** body size (clamped 0.5–3), ×10 for a faction def's Giddy-Up `FactionRestrictions` animals, ×4 for the player's starting or current biome, and ×3 for farm and fighting animals (Giddy-Up's own test for domestic mounts). NPC factions are generated before they have settlements, so they get no biome.
- **Generation:** the precept has no selection weight and doesn't count towards the precept limit, so vanilla never picks it. A postfix on `IdeoFoundation.RandomizePrecepts` adds the right number, as vanilla adds venerated animals in a step of their own. The editor's randomize button goes through the same method.
- **Thoughts:** the `Mount` postfix fires `Ordo_RodePreferredMount` or `Ordo_RodeLesserMount` (the latter only with Riding: Essential), and `PreceptComp_SelfTookMemoryThought` turns them into memories. With several preferred-mount precepts each comp fires, so the thoughts have a stack limit of 1 and the second renews the first.

**Horde mounts:** Giddy-Up reads its mount chance in a local function inside `MountUtility.GenerateMounts`: `enemyMountChance` (15, or `enemyMountChancePreInd` 33 below Industrial) for a hostile faction, and `visitorMountChance` (15, or `visitorMountChancePreInd` 33) for any other. Its `mountChance` setting (40) is only read by a settings slider. A prefix sets all four to 90 when the faction's primary ideoligion has Horde Riders, and a finalizer puts them back, even if Giddy-Up throws. A faction's `FactionRestrictions` or a pawn kind's `CustomMounts` override still wins. Fewer than 90% ride in practice, because Giddy-Up only picks animals with `combatPower * 2 < points` (a caravan's guard points for traders), and the first rider with no animal to pick ends the call. Raids need Battle Mounts on, whose raid and ambush patches call `GenerateMounts`; traders, travelers and visitors need Caravans on, whose patch on their three incidents does. With Giddy-Up's "ride pack animals" (on by default), a trade caravan's riders are first seated on its pack animals, before any chance is rolled, so traders often ride without this mod. The setting's field is still `hordeRaids`, so saved settings load.

**Pleasure ride** (`src/PleasureRide.cs`, `mod/Defs/Joy_Riding.xml`): a `JoyGiverDef` (`Ordo_PleasureRideGiver`, `baseChance` 1.5 against the walk's 1), a `JobDef` (`Ordo_PleasureRide`) and a `JoyKindDef` (`Ordo_RidingJoy`).
- **Why it exists next to Mount Ownership's joyride:** that one (`JoyGiver_RideOwnedMount`) returns nothing unless the pawn has a mount assigned in that mod, so without assignments it never fires. This one works with any mount the pawn may ride.
- **The giver** (`JoyGiver_PleasureRide`) refuses a drafted pawn, one who can't ride (`CanEverRide`), one whose ideoligion dislikes riding, when it isn't enjoyable outside (`JoyUtility.EnjoyableOutsideNow`: rain, conditions, temperature outside the pawn's comfortable range), when the pawn will soon need food or rest, or when there's an active threat on the map (`GenHostility.AnyHostileActiveThreatToPlayer`). It returns Giddy-Up's `Mount` job and puts the ride first in the job queue, as Mount Ownership does; a pawn already mounted just rides.
- **Mount pick** (`BestMount`): the colony's spawned animals that Giddy-Up lets this rider use now (`GiddyUpAdapter.CanRideNow`: `IsMountable` with `checkState`, so not busy, roped, forming a caravan or in poor condition, plus the "who may ride" setting), reachable and reservable, with food at 30% or more and rest at 25% or more. A mount Mount Ownership assigned to someone else is skipped. Best first: the mount assigned to this rider, a preferred species, rides by this rider (up to 50), then the nearest.
- **Route:** as `JoyGiver_GoForWalk` finds one, from an outdoor root cell outside Giddy-Up's no-mount area, then `WalkPathFinder`. Waypoints in the no-mount area are dropped, and fewer than three left means no ride.
- **The driver** (`JobDriver_PleasureRide`) goes from waypoint to waypoint like `JobDriver_GoForWalk`, at walking urgency. It reserves the mount and ends as soon as the pawn isn't on it, so a dismounted pawn doesn't carry on as a walk. Every 250 ticks it also ends if it's no longer enjoyable outside, the mount gets hungry or tired, or a threat appears.
- **`CanDoMounted` on the job is required.** Without it, Giddy-Up's `JobDriver_Mounted.RiderShouldDismount` sees a job it doesn't allow mounted and, with the destination within 25 cells, parks the rider mid-ride.
- **The end of a ride** is left to Giddy-Up: the next job is usually close, so it parks at a drop-off spot and dismounts as after any job.
- **Mount Ownership** (`src/MountOwnershipAdapter.cs`, by reflection, no build reference): `BondedMountUtility.GetAssignedRider` for the mount pick. With it loaded, `PleasureRideSetup` points the job's and giver's joy kind at its `CompanionMounts_Joyriding`, so the two riding recreations share one joy kind instead of counting as variety for each other.

## Giddy-Up API

As read from the v2.2.5 source shipped in the Workshop folder (`Source/`), 2026-11-15.

| Need | Hook |
|---|---|
| Is this pawn mounted? | `StorageUtility.IsMounted(this Thing)`, which reads the static `ExtendedDataStorage.isMounted` set |
| Mount and dismount | Private `MountUtility.Mount(this Pawn rider, Pawn animal)`, public `Dismount(rider, animal, pawnData, ...)`. `InvoluntaryDismount` and `GoDismount` end in `Dismount`. |
| Rider data | `pawn.GetExtendedPawnData()`: `Mount`, `Rider`, `ReservedMount` and `ReservedBy` are saved. `selectedForCaravan` is a caravan-screen flag: it isn't saved and is never cleared, so it's no use for "riding in a caravan". |
| Can this rider use that animal? | `IsMountable(animal, out reason, rider, checkState, checkFaction, checkTraining)`, `IsAllowed(rider, animal)`, `IsCapableOfRiding(rider, out reason)` |
| Mountable races | `ModSettings_GiddyUp.MountableCache` is keyed by the race's `ThingDef.shortHash` (`animal.def.shortHash` in `IsMountable`). It's built in `Setup.cs` from body size over 1.2, the `Mountable` and `NotMountable` extensions and the player's inverted rules, so races switched off in the settings aren't in it. `GenerateMounts` checks it with a `PawnKindDef`'s `shortHash`, so the key type isn't consistent there. |
| Faction mounts | `FactionRestrictions` (a `FactionDef` extension with `allowedNonWildAnimals` and `allowedWildAnimals`) is `internal`, so the adapter reads it by reflection |
| Raid mounts | `MountUtility.GenerateMounts(ref List<Pawn>, IncidentParms)`, called from the raid, ambush, caravan-incident and debug-spawn patches. Skips non-humanlike pawns and slaves. |
| Module switches | `ModSettings_GiddyUp.battleMountsEnabled`, `caravansEnabled` |
| Mount job, mounted jobs | `ResourceBank.JobDefOf.Mount`. A rider keeps riding through a job only if its def has the `CanDoMounted` extension (or it's hunting); otherwise Giddy-Up parks near the job's destination. |
| No-mount area | `map.GetGUAreas(out noMount, out dropAnimal)`, then `cell.CanRideAt(noMount)` |

## Overlap with other mods

- **Mount Ownership** (`font.mountownership.core`, Workshop 3741896357, 1.6 and 1.7) has personal-mount precepts (−1 to −5 without a mount, +3 to +6 with one), riding thoughts (+1, or +4 for a named mount) and a riding joy job. The joy job only runs for a pawn with a mount assigned in that mod. This mod doesn't repeat ownership or naming. (The precept and thought numbers were noted when it listed 1.6 only; recheck them against the 1.7 build.)
- **Alpha Memes' `AM_Horses`** has a horses-only precept with a +25% caravan riding speed. Not repeated here.
- **VME's `VME_Nomad`** meme is travel flavour with no riding logic. The Riding precepts list it as an associated meme.

## Testing

**Profiles:**
- `saddlebound`: Harmony, Core, Ideology, RimBridgeServer, Giddy-Up 2 - Continued (Workshop, needs Steam running) and the mod.
- `saddlebound-headless`: the same with no window.
- `multifloors-mods` and its `-headless` twin (`saddlebound-multifloors` until 2026-12-26): plus Prepatcher and MultiFloors (Workshop), and ColonistBarJobs, for `riding_essential_mount_on_other_level`. It starts on a copy of `saddlebound`'s save.
- `saddlebound-mountownership` and its `-headless` twin: plus Mount Ownership (Workshop 3741896357), for `pleasure_ride_mount_ownership`. Also a copy of `saddlebound`'s data folder and save.

The test save was made on 2026-11-15 with these mods loaded, so the player has an ideoligion.

**Scenarios** (`tools/BridgeTools/Scenarios/SaddleboundScenarios.cs`): riding goes through Giddy-Up's real `Mount` and `Dismount`, so the patches run for real. Time off a mount is faked by backdating the tracker, not by stepping days. Each scenario swaps the colonists' ideoligion's precept for its issue and puts the old one back.

| Suite | Scenarios | What it checks |
|---|---|---|
| `setup` | `setup_no_load_errors` | No errors mention the mod, the meme loaded, and the player has an ideoligion |
| | `setup_giddyup_api` | Every Giddy-Up member the adapter uses resolves, and `Mount`, `Dismount`, `GenerateMounts` and `Pawn.Kill` carry the mod's patches |
| `riding` | `riding_tracks_mount_and_dismount` | Mounting and dismounting update the tick, and the horse's record names the rider |
| | `riding_save_forgets_gone_pawns` | Saving drops the last ride of a discarded rider, the record of a discarded horse and the discarded rider's rides on a kept horse, and keeps the rest |
| | `riding_respected_thought` | "Rode recently" while riding and for a day after, gone after that, and no Essential thought |
| | `riding_essential_stages` | Just rode, a day and a bit, 3 days and 5 days give stages 0, none, 1 and 2 |
| | `riding_essential_long_ride` | A pawn mounted 5 days ago and still riding is at stage 0 |
| | `riding_essential_suppressed_no_mounts` | No penalty with no animal, or with only a wild horse. The penalty comes back with a trained horse. |
| | `riding_essential_mount_on_other_level` (also `levels`) | With MultiFloors: no penalty with no animal on either level, and the penalty with a trained horse only on the level above (`UpperLevel`) |
| | `riding_disliked_memory` | Mounting gives "had to ride", and no "rode recently" |
| `mounts` | `mount_death_memory` | A ridden horse dies: both colonists get "our mount died", only the rider gets "my mount died", and the record is dropped |
| | `mount_death_unridden_ignored` | A horse no one rode isn't mourned |
| `glory` | `mounted_kill_glory` | A mounted kill gives the memory. A kill on foot, or killing a colonist from the saddle, doesn't. |
| `preferred` | `preferred_mount_choices` (also `setup`) | The editor's species list has the horse and dromedary, not the chicken, and only mountable races. A chosen species can't be picked twice. A preferred mount isn't a venerated animal. |
| | `preferred_mount_memory` | With Riding: Essential and the horse preferred, the horse gives "rode a preferred mount" and the dromedary "rode a lesser mount" |
| | `preferred_mount_lesser_needs_essential` | With Riding: Respected, the dromedary gives neither |
| | `preferred_mount_none_no_memory` | An ideoligion with no preferred mounts gives neither |
| | `preferred_mount_generation` | Five Horde Riders ideoligions (fixed seed) get two distinct mountable species and Riding: Essential. One without riding precepts gets none, and any other gets what its riding precepts call for. |
| `raids` | `horde_mount_chance` | A test prefix running after the mod's reads the four chances Giddy-Up would use and skips generation: Giddy-Up's chances without the meme, 90 for all four (enemy and visitor, industrial and pre-industrial) with it, the settings put back afterwards, and Giddy-Up's chances again with the setting off |
| | `horde_traders_mounted` | Real trade caravans from a friendly faction, with Giddy-Up's visitor chances at 0 and pack-animal riding off, so only the mod can mount anyone: without Horde Riders no trader rides; with it, some do within five caravans. Needs a colonist on the map, since a caravan incident without one does nothing yet reports success |
| `recreation` | `pleasure_ride_mounts_and_rides` | The giver returns Giddy-Up's Mount job on the horse with the ride queued. The rider mounts, is still riding that horse 600 ticks later, has moved, and has more recreation; the joy kind is the right one and the tracker counts it as riding |
| | `pleasure_ride_disliked_never` | Neutral, the giver gives a ride. With Riding: Disliked it gives none and its chance is 0; with Essential its chance is doubled |
| | `pleasure_ride_skips_unfit_mount` | A hungry horse, a tired one and one set so no one may ride it aren't picked; a fit horse further away is |
| | `pleasure_ride_prefers_preferred_species` | Of a horse and a dromedary, the preferred species is picked, both ways round |
| | `pleasure_ride_hostiles_stop` | A manhunter spawned mid-ride ends the ride, and the giver gives nothing while it's there |
| | `pleasure_ride_mount_ownership` (needs Mount Ownership) | The horse Mount Ownership assigned to the rider is picked over a nearer one, another colonist picks the horse assigned to them, and the joy kind is Mount Ownership's joyriding |

The riding scenarios set clear weather and a temporary game condition that offsets the outdoor temperature to the middle of the rider's comfortable range (and clear the tile temperature cache, which holds condition offsets), since the test map can be too hot to enjoy riding. Stage colonists spawn drafted, so they're undrafted first.

**Results:**
- **2026-12-14, pleasure ride:** 24/24 on `saddlebound-headless` (Mount Ownership and MultiFloors scenarios skipped), and 25/25 on `saddlebound-mountownership-headless` (MultiFloors skipped), with no errors logged on either. Not yet seen: a ride the game chose on its own, in a windowed game, and where mounts end up parked after rides.
- **2026-12-13, Horde mounts for traders and visitors:** 19/19 on `saddlebound-headless`, then the `raids` suite three more times, with no errors logged.
- **2026-11-22, MultiFloors:** 19/19 on `saddlebound-multifloors-headless`, and 18/18 on `saddlebound-headless`, where the levels scenario skips.
- **2026-11-22, pruning gone pawns:** 18/18 on `saddlebound-headless`, with no leaks reported by the runner's new leak check once the stage discards its destroyed pawns.
- **2026-11-15, first run:** 12/12 on `saddlebound-headless`, and nothing in the launch log but an About.xml warning (Harmony's Workshop link, since added).
- **Fault planting:** with three faults hot reloaded (riding now ignores `IsMounted`, mounted kills skip the mounted check, and "my mount died" never fires), exactly `riding_essential_long_ride`, `mounted_kill_glory` and `mount_death_memory` failed. After reverting, 12/12 again.
- **2026-11-15, preferred mounts:** 17/17 on `saddlebound-headless`. With three more faults planted (preferred never matches, generation adds none, and the lesser memory ignores Essential), exactly `preferred_mount_memory`, `preferred_mount_lesser_needs_essential` and `preferred_mount_generation` failed. After reverting, 17/17 again.
- **Windowed, 2026-11-15:** `ordo/stage_saddlebound` (`SaddleboundTools.cs`) gives the player's ideoligion Riding: Essential and the horse and dromedary. The Ideoligions tab drew Riding: Essential among the precepts and a "Preferred mounts" section with both animals' icons, and in dev edit mode an "Add mount..." button, with no errors in the log. The bridge's `click_ui_target` didn't open that button's menu, nor vanilla's "Add animal...", so the species menu itself wasn't seen.
- **Not yet checked in game:** the settings window, the species menu and creating an ideoligion at game start, a real mounted raid, caravans, save and reload, and VME loaded.

## Planned

**Tests still to write** (from the handoff):
- `caravan_counts_as_riding`: an Essential pawn in a world caravan with their paired mount gets no penalty. Once back and on foot, the penalty returns on schedule.
- `save_load_tracker`: the ticks and per-mount records survive a save and reload.
- `horde_raid_mounted`: over many large generated raids, Horde Riders are mounted far more often than a faction without the meme.
- A showcase clip of a mounted Horde Riders raid. It needs a caption source other than an `AbilityDef`.

**Preferred mounts, possible next steps:**
- Horde Riders raids could bring their ideoligion's preferred species, by weighting Giddy-Up's animal pick in `GenerateMounts`.
- An issue icon. It has none, like vanilla's venerated animals.

**Pleasure ride, next steps:**
- Watch it in play: how often colonists choose it (`baseChance` 1.5 is a guess), and whether Giddy-Up's parking leaves mounts far from base after rides. If it does, end the ride with `GoDismount` near where it started.
- A scenic-ride variant (ride to a high-beauty or waterside spot, pause, ride back), and perhaps a light "exercised" hediff on the mount.

**Version 1 leftovers:**
- **Mounted Glory's on-foot penalty:** "fought on foot with a mount available" −1, while drafted and unmounted with a free mount. A situational worker using `HasRideableMount`.
- **VME exclusion:** exclude Horde Riders with VME's city-builder meme when VME is loaded.
- **Mount Ownership stacking:** next to its +1/+4 riding thoughts, Essential's +3 may stack too high. Lower it, or add a profile with Mount Ownership to judge it.
- **Icons:** the meme and the three issues use vanilla placeholders.

**Version 2:**
- **Saddle Lord role** (specialist, Animals 6+): +15% move speed while mounted (a `StatPart`), +10% mounted ranged accuracy (a postfix after Giddy-Up's `AdjustedAccuracy`; check they stack sensibly), and a Rallying Charge ability (vanilla `CompAbilityEffect_GiveHediff`, filtered to mounted allies). Inactive while unmounted.
- **Eating Mounts** (Abhorrent / Horrible / Disapproved / Acceptable, −8/−5/−2): events from slaughtering a mountable animal and eating its meat. Meat has no pawn: map `ingestible.sourceDef` to the race and check `MountableCache` by the race's `shortHash`. Check whether the cache covers races switched off in Giddy-Up's settings.
- **Steed Kinship** meme: requires Mount Death: Mourned and Eating Mounts: Abhorrent.
- **Mount Training: Revered:** "bonded with a steed" +2 on taming or training a mountable animal, and +10% tame and train chance.
- **Stabling: Desired** (low priority): +1 for mounts kept in a roofed pen or barn, −1 for mounts sleeping outside.
- **Left out:** a Naming of the Steed ritual (about 40% of the effort, and it overlaps Mount Ownership's naming), and styles.

## Open questions

- **The name:** Saddlebound, or something else (the handoff's alternative was RidingCreeds)?
- **Horde mounts** is its own setting, on by default. Is that the right default?
- **Lesser mounts:** the −1 applies only with Riding: Essential. Should Respected cultures feel it too, or should the preferred bonus scale with the Riding precept?
- **Scope:** keep Steed Kinship and the Eating Mounts ladder for version 2, or stay a riding-only mod?
- **Balance:** the Essential ladder (−5 after 4 days) is in line with vanilla's Essential precepts. Check it in play.
