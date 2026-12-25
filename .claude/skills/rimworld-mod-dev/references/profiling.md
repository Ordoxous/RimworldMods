# Profiling with Dubs Performance Analyzer

## Timing a scenario run

1. Use a GABS profile that loads Dubs Performance Analyzer (DPA) on top of the mod's normal list, with its own data folder so the normal test profiles never load DPA. For SillyAnimalThings, that's `sillyanimalthings-profiling`; for the MultiFloors fork and its levels, `tweaks-multifloors-profiling` (run with `mod: MultiFloors`).
2. Call `ordo/run_scenarios` with `profile: true` (and `suite`, `filter` or `mod` as usual).

The runner patches every method `ordo/profiling_targets` lists for each mod under test into DPA, through RimBridgeServer's `rimworld/dpa_*` tools. It resets DPA before each scenario and snapshots it after, because DPA only keeps the last 2000 ticks and a full run can be longer. The result's `profile` section has per-method calls, total, average and worst time (with the scenario it happened in), and per-scenario totals.

- **It needs a window.** Headless, DPA logs "Caught analyzer trying to begin a new update cycle before finishing the previous one", which fails every scenario. Expect about 5x the headless run time.
- Only time inside game ticks counts, so a scenario's own setup, such as dealing damage directly, doesn't show.
- Times include whatever the method calls, and the first call of something is much slower than later ones (JIT and caches). One ability's landing took 94 ms the first time and 2-13 ms after. Judge by average and by later calls.
- What matters is per-tick cost. Look for anything called every tick with a non-trivial average (above about 0.01 ms), then for one-off spikes above about 15 ms.

## Profiling a running game: `tools/perf_profile.ps1`

For "what's eating performance" in the player's own game (or any running one), without scenarios:

```
pwsh tools/perf_profile.ps1 -Targets 'Verse.Map:MapPreTick;Verse.Map:MapPostTick;Verse.TickList:Tick'
pwsh tools/perf_profile.ps1 -Kinds mapcomponents,gamecomponents -Seconds 60
pwsh tools/perf_profile.ps1 -Engine Dpa -Kinds workgivers -Targets 'RimWorld.JobGiver_Work:TryIssueJobPackage'
```

It plays the game at Ultrafast for `-Seconds`, pauses it again, removes its patches (also on failure) and prints each method's calls per tick, ms per tick, average and worst call. It refuses to start while a window such as the Esc menu forces a pause.

- **`ordo/perf_targets`** lists the methods a vanilla loop dispatches to in the running game, as `Type:Method;...`: `workgivers` (each WorkGiverDef's scanner methods), `jobgivers`, `mapcomponents`, `gamecomponents`, `worldcomponents`, `comps`, `hediffs`, `needs`, `things`. Vanilla calls these through a base class, so naming the base method times nothing useful. `-Kinds` passes them on.
- **`ordo/perf_timer`** (the default engine) puts a Stopwatch prefix and postfix around each target. It sees OnGUI code, counts frames (at `Root_Play.Update`) and ticks, and reports per tick and per frame. Each timed call costs about 0.3 µs, so methods called millions of times a minute (`Pawn.Tick`, `ThingWithComps.Tick`, `WorldObject.DoTick`) come out inflated: on 2026-12-14, timing 380 methods raised the tick from about 1.5 to 4.8 ms. Time a few hot methods at a time, and compare them with each other.
- **`-Engine Dpa`** uses Dubs Performance Analyzer, which must be in the mod list. DPA keeps only its last 2000 ticks, about 4 s at Ultrafast, so the script snapshots and resets every 4 s and adds the snapshots up.
- **Work down the tree.** Start with the children of `TickManager.DoSingleTick`, `Map.MapPreTick`/`MapPostTick` and `Pawn.Tick`/`TickInterval` (read them with the decompiler), then the kinds, then `ordo/patches` on whatever is slow: a mod's cost hides inside the vanilla method it patches, and its prefix or postfix can be timed by name (`Mod.Namespace.PatchClass:Postfix`).
- **TPS at Ultrafast is ticks plus drawing.** The game fits as many ticks into a frame as its budget allows, so a slow frame lowers TPS too. `Verse.TickManager:TickManagerUpdate` against `Verse.Root_Play:Update` shows the split. A fullscreen game behind another window isn't minimized and still draws every frame, so its TPS varies with what the camera shows.
- **The cost can be the game's state, not a mod.** On 2026-12-14 the player's colony fell from 900 to about 340 TPS during Vanilla Events Expanded's Long Night: plants across a 250x250 map died of darkness, and each death (`Thing.Kill`, then `DeSpawn` and `ListerThings.Remove`) cost about 1 ms, roughly every fifth tick. Once the die-off passed it was back to about 480. Look at `rimworld/get_map_summary`'s active conditions and at `Thing:Kill`, `Thing:TakeDamage` and `Plant:TickLong` before blaming a mod.
- `rimworld/play_for` sometimes leaves the game running (2026-12-14, once in about ten runs): always `rimworld/pause_game` after it, as the script does.

## Hitches: worst call, then GC

For hitches rather than low TPS, run `ordo/perf_timer` passively (start, wait while the player plays, read, stop: no `play_for`, so their speed isn't touched) and sort by `maxMs`, working down from `DoSingleTick`'s children. On 2026-12-22 that led in four passes to single `Pawn_JobTracker.DetermineNextJob` calls of 520-570 ms, inside the MultiFloors fork's `ScanJobsOnOtherLevel` (a pawn finding no work scans every level), whose cost was mostly bill product counts (Everybody Gets One's `ShouldDoNow` prefix, Better Workbench Management's per-extra-product counts, the fork's per-level count).

- **A spike that moves to a different method each pass suggests GC.** Check it with `dotnet-counters` (Microsoft's tool; it works against Waylith's runtime): `dotnet tool install dotnet-counters --tool-path <scratchpad>\tools`, then `dotnet-counters collect -p <pid> --counters System.Runtime --refresh-interval 1 --format csv -o gc.csv --duration 00:01:00`, and look at `dotnet.gc.pause.time` and the gen2 collections. Attaching to the player's game needs their approval (the auto-mode classifier blocks it otherwise). On 2026-12-22 the player's game had 5.1 GB gen2 plus 3.5 GB LOH and paused 2.2 s a minute, at most 0.19 s in any one second: a real cost, but not the 0.5 s spikes.
- **A rare spike: catch the call itself with `slowMs`.** `ordo/perf_timer` `start` with `slowMs: 50` also records each main-thread call of a target that took that long: the tick, the timed calls it ran inside (`path`), its instance and arguments (things, pawns, defs, work givers, bills and maps are named), and the timed targets under it with their counts and time (`children`). `read` returns the slowest 40 as `slow`. Time a chain of targets (`DetermineNextJob`, the level search, the work givers from `ordo/perf_targets` kind `workgivers`) so `children` says where the time went. It allocates an argument array per timed call while on.
- A shell script that calls `perf_timer` with `pwsh -File` gets an array parameter as one string (`-Kinds 'workgivers,jobgivers'` arrives as one kind, which lists nothing, silently): split it on commas in the script.
- `ordo/patches` names who patches a slow method; time each prefix or postfix by name.
- A Harmony timer on a method that another mod's prefix skips (Everybody Gets One on `Bill_Production.ShouldDoNow`) shows almost no time; time the skipping prefix instead.

## UI code: DPA doesn't see OnGUI

`rimworld/dpa_patch_methods` patched a main tab's `DoWindowContents` and the methods it calls without error, but DPA recorded no calls to them, with the category set to either Update or GUI. It recorded only the window's `WindowUpdate`. That was NatureTab, windowed, over 30 s with the tab open. So for work done while drawing, use `ordo/perf_timer` (above), or time it with a `Stopwatch` in a scenario and `Log.Message` the numbers, because the runner doesn't report checks that pass. NatureTab's `perf_survey_and_forecast` is an example; read its line with `rimbridge/list_logs`.

## Timing someone else's slow UI in the player's own game

How the bill tab's FPS drop was found (2026-11-22, Tweaks' `CacheBillCounts`):

1. Read FPS off the screen (`rimworld/take_screenshot`; the player's readout mod shows FPS and TPS) with the window open and closed. A paused game's TPS reads 0, so a drop there is all drawing.
2. Turn a mod's features off one at a time with `rimworld/update_mod_settings` and `write: false`, which changes nothing on disk, to see which part of the window costs it.
3. To time individual methods, hot reload a timing body into an existing bridge tool: a new tool needs a restart, but a changed body and new private methods apply (see reload-and-debug.md). Branch on an argument value, for example `ordo/runtime_info` with `mod: "perf:bills"`, call the suspects through reflection N times over the selected thing's data, and return the milliseconds. Find a mod's types and methods from its DLL's metadata (`System.Reflection.Metadata` in PowerShell) when no decompiler is installed. Revert the source afterwards; the body stays loaded until the game restarts.
   - **Only call methods that read.** Name them in a list; a "call everything that takes a Bill" loop would also run the ones that delete, rename or suspend bills.
   - **Don't call a patch's helper on its own if it sets static state its caller clears.** Calling Tweaks' `CountOtherLevels` directly left `MultiFloorsBills.counting` set, and every bill in the player's game counted the wrong level until it was cleared.
   - `Harmony.GetPatchInfo` on the slow method names every mod patching it; calling one mod's postfix directly (its `ref` parameters matched by name) gives that mod's share.

## A DPA tab for players: `mod/Analyzer.xml`

DPA reads `Analyzer.xml` from a mod's root folder and adds a tab under Modder > <Mod>. Without DPA it does nothing. See `SillyAnimalThings/mod/Analyzer.xml` for the format.

- List each method by name (`Type:Method`). The 1.7 build of DPA only finds methods in a few of a mod's types when given `Types`, and doesn't read `NestedTypes`.
- DPA skips names it can't find without logging anything, so regenerate the list with `ordo/profiling_targets` after adding or renaming methods.
