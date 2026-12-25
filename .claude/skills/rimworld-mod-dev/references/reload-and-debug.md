# Reloading without restarting, and debugging

Defs and C# can both be changed in a running game, headless or windowed. Checked on 2026-11-12, with the full SillyAnimalThings suite passing on games changed both ways.

## Defs (XML): `ordo/hot_reload_defs`

Deploy the changed XML (`dotnet build <Mod>/<Mod>.csproj -t:CopyToRimworld`; the DLL can stay loaded). `CopyToRimworld` builds first, so this also deploys any C# changed since the game started, which the running game doesn't load. Don't `-Reset` hot reload after such a deploy without restarting: its baseline would be the new DLL, not the one in memory. Then call `ordo/hot_reload_defs`. It takes about 1.5 s and returns when the reload has finished. Check the change took, for example with `ordo/ability_def`.

- It runs the same reload as dev mode's `Actions\Hot reload Defs` (`PlayDataLoader.HotReloadDefs`), but also works headless, where the debug action hangs. A synchronous long event only runs once its loading screen has been drawn (`QueuedLongEvent.alreadyDisplayed`), and nothing is drawn headless, so the tool marks each event as drawn by reflection. `ordo/long_events` shows the loading queue.
- **The reload rebuilds every def from XML, so anything a mod adds to defs in code at startup is lost.** For example, SillyAnimalThings adds abilities and trainables to races. Such a mod must patch `PlayDataLoader.HotReloadDefs` with a Harmony postfix that queues its setup again with `LongEventHandler.QueueLongEvent`. Neither `LongEventHandler.ExecuteWhenFinished` (it runs before the reload has started) nor `LoadAllPlayData`'s flag (it means `recovering`, not a hot reload) works for this. See `SillyAnimalThings/src/SillyAnimalThings.cs`.

## C#: .NET hot reload through `tools/HotReloadDelta`

Waylith's runtime (`.NET 10.0.15-waylithclr`) accepts hot reload updates for a mod's Debug build with no setup: `MetadataUpdater.IsSupported` is true, and no `DOTNET_MODIFIABLE_ASSEMBLIES` or debugger is needed. `ordo/runtime_info` reports this. The game loads mods from their files into the default load context.

1. Deploy a Debug build the normal way, start the game, then run `tools/HotReloadDelta/hot_reload.ps1 -Project <Mod> -Reset`. That saves the exact `csc` command line and snapshots the project's C# files as the baseline the game loaded. It warns when the deployed DLL isn't the one just built.
2. Edit the code, then run `hot_reload.ps1 -Project <Mod>`. It prints a folder; pass that to `ordo/apply_update` as `directory` (plus `mod` when several Ordo mods with code are loaded). Making the delta takes about 4 s and applying it a few milliseconds.
3. Repeat. Deltas chain: the script snapshots the source each delta applied, and the tool replays the chain to reach the game's current state. State lives in `tools/HotReloadDelta/state/<Mod>` (git-ignored).

The script refuses to make a delta from a stale baseline. That covers a baseline whose `deployed.hash` doesn't match the deployed DLL (it was redeployed since the last `-Reset`, or the baseline predates the check), and one whose saved `/reference` paths no longer exist. Fix either by restarting on the deployed build and running `-Reset`. (On 2026-12-13 Tweaks' 23 Nov baseline still pointed at the Workshop MultiFloors from before the fork.)

- **Applies:** changed method bodies, new methods, new fields, and new types (whose static initializer runs on first use).
- **Needs a restart** (the script says so and writes nothing): removed methods, changed signatures, new properties ("new PropertyGet"; use a method instead), and new constructors or virtual methods on existing types. Removed types and fields are only noted, since they stay loaded harmlessly.
- **Lambdas break under Harmony:** on 2026-12-14 a delta of Tweaks' `MapComponent_ToolAssignments.Assign`, which has non-capturing lambdas, applied fine but threw `BadImageFormatException: Field token out of range` at its next call, from Harmony's JIT hook (`MonoMod...Core60Runtime.JitHookDelegateHolder.CompileMethodHook`) compiling the re-emitted lambda (`<Assign>b__14#2_1#2`). It hit lambdas the edit didn't touch, and a second delta didn't fix it: the method stays broken until restart. Keep deltas to methods without lambdas or LINQ delegates, and never hot reload one that has them into the player's game.
- **Not rerun:** static constructors, such as `[StaticConstructorOnStartup]` Harmony patching. A new or changed Harmony patch needs a restart. Static field initializers run in the static constructor too, so the delta compiles but a changed table (`static readonly Dictionary<...> X = new() { ... }`) keeps its old contents. To change one live, build it on first use in a method instead: a new field plus `static Dictionary<...> X() => x ??= new() { ... }`. The new field starts null, so the method builds the new contents (OutfitPlanner's `ApparelCatalog.LayerMerges`, 2026-12-16).
- **Files linked in from elsewhere in the repo reload too** (since 2026-11-28): `shared/`, and the MultiFloors fork's `tests/` in BridgeTools. The snapshots mirror the repo, and take every `.cs` file on the compiler's command line. Files outside the repo and generated ones under `obj` count as unchanged.
- **Lost on restart:** the deployed DLL on disk is unchanged, so after a restart deploy a fresh build and `-Reset`.
- **The player's own game:** works the same, through `tools/gabp.ps1 ordo/apply_update` (first done 2026-11-28, three BridgeTools deltas into a running session). `-Reset` right after the player starts the game, before deploying anything else. Without that, the loaded build is hard to get back: on 2026-12-21 three rebuilds of the likely source (from commits and the uncommitted files, in a git worktree with the MultiFloors fork copied in) were all refused, because the loaded DLL had been built from uncommitted work at an unknown moment. Don't spend long on it; a restart is quicker.
- **Smart App Control:** with it on, Windows blocked the freshly built `HotReloadDelta.dll` ("An Application Control policy has blocked this file"; Code Integrity events 3033/3077). The user turned it off on 2026-11-28. If it's back on, don't work around it: restart the game instead.
- **The baseline must be what the game loaded.** The delta is made against the deployed DLL, and the runtime refuses one made against any other build ("The assembly update failed."): on 2026-11-28 the player's game had loaded an earlier build than the one rebuilt from the same commit. After deploying a newer build, put the loaded source back (`git checkout <commit> -- <file>`), rebuild and deploy it, make the delta, then redeploy the new build for the next start.
- **Edited before `-Reset`:** `-Reset` snapshots the source as it is now, so if the edit is already made, the baseline would include it. Save the edited file, put the loaded version back (an uncommitted edit can't come from git, so undo it by hand), run `-Reset`, restore the edited file, then make the delta. `-Reset` warns if what it built doesn't match the deployed DLL; no warning means the baseline is right.
- **Deploying while the game runs ends hot reloading for that session.** The user is fine with deploying one mod into their running game (it applies at the next start), but it replaces the DLL the deltas are made against, so the script refuses from then on. If more live changes are likely, hot reload them first and deploy last. After the next start, run `-Reset` before the first delta. It can be taken back up without a restart: copy the changed files from the baseline snapshot (`tools/HotReloadDelta/state/<Mod>/0/...`, the source as of the last `-Reset`) over the working tree, build and deploy (the build is deterministic, so its hash matches `deployed.hash` again), restore the edited files, and carry on with deltas; redeploy the latest build at the end for the next start. Done on 2026-12-24 for MultiFloors in the player's game, deltas 2 to 4 on top of a redeployed build.
- **`dotnet` on PATH:** a runtime-only install can come before `~/.dotnet`, and building with it fails with "SDK not found". Since 2026-12-16 the script, like `.run/Deploy.ps1`, uses the first `dotnet` that has an SDK.
- `ordo/apply_update` with no delta paths fails for every assembly ("The assembly update failed."): the runtime rejects an empty delta. It says nothing about whether real deltas will apply; try a real one.

### The bridge tools

The bridge tools hot reload the same way: `hot_reload.ps1 -Project BridgeTools`, then `ordo/apply_update` with `mod: BridgeTools`. Checked on 2026-11-13, by editing a tool's method and an async scenario, then reverting both as a chained second delta. RimBridgeServer loads them with `Assembly.LoadFile` into their own non-collectible load context, which the runtime accepts. The script finds them under `tools/`, reads the assembly name (`Ordo.BridgeTools`) from the csproj, and uses the copy deployed to the game's `BridgeTools\Ordo` folder.

- **Applies:** edits to the bodies of scenarios, showcase clips, `Stage` and existing tools, including async methods.
- **Needs a restart:**
  - A new tool, or a change to a tool's parameters. RimBridgeServer reads the `[Tool]` methods once, at startup.
  - A new scenario or clip. The lists that hold them (`SillyAnimalThingsScenarios.All` and the like) are static field initializers, which aren't rerun. Untested, but it follows from the rule above. To add one without restarting, add it in an existing entry's method instead.

How it works: `HotReloadDelta` does what `dotnet watch` does on the build side. It compiles the baseline and current source with Roslyn using the build's own arguments, finds changed and new members, and emits metadata, IL and PDB deltas with `EmitDifference`. Its baseline comes from the deployed DLL and its embedded PDB. `ordo/apply_update` calls `MetadataUpdater.ApplyUpdate` in the game.

Tools that don't work here: Reloader and Rimworld-Doorstop need Unity's Mono runtime or Doorstop, which Waylith doesn't have. Lib.QuickReload is deprecated and HotSwap archived. EditCompileReload would probably work, since it's plain .NET, but it supports fewer kinds of change than the runtime's own hot reload.

## Debugging in Rider: attach to the running game

The game ships the .NET debugging files (`mscordaccore.dll`, `mscordbi.dll`) next to `coreclr.dll`, and a Debug build embeds its PDB, so breakpoints map to the source with no setup.

- Start the game through GABS; `games_status` gives its PID as `gamePid`. In Rider, use Run > Attach to Process and pick **.NET Debugger**, not ".NET and Native" or LLDB. The user does this in Rider; Rider's MCP `xdebug_*` tools may also attach.
- Breakpoints in mod code stop the game, with locals, stepping, method-calling expressions and the call stack down through the game's own code. Rider reports "didn't find the associated module" until the mod's DLL loads, then binds the breakpoint.
- While stopped, the game's main thread is paused, so bridge calls hang until you resume. A scenario run started before the stop carries on afterwards.
- Stopping the debug session detaches; the game keeps running.
- **Not combinable with `ordo/apply_update`:** while a debugger is attached, the runtime refuses updates ("Assembly updates cannot be applied while a debugger is attached"). Detach first, or use Rider's own hot reload through the debugger (untested here).
