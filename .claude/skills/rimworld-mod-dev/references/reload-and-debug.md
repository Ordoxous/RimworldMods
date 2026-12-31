# Reloading without restarting, and debugging

Defs and C# can both be changed in a running game, headless or windowed. Checked on 2026-11-12, with the full SillyAnimalThings suite passing on games changed both ways.

## Defs (XML): `ordo/hot_reload_defs`

Deploy the changed XML (`dotnet build <Mod>/<Mod>.csproj -t:CopyToRimworld`; the DLL can stay loaded). `CopyToRimworld` builds first, so this also deploys any C# changed since the game started, which the running game doesn't load. That doesn't get in the way of C# hot reload. For the player's game, promote as well (`tools/promote.ps1 -Mod <Mod>`): it reads the XML from its own install. Then call `ordo/hot_reload_defs`. It takes about 1.5 s and returns when the reload has finished. Check the change took, for example with `ordo/ability_def`.

- It runs the same reload as dev mode's `Actions\Hot reload Defs` (`PlayDataLoader.HotReloadDefs`), but also works headless, where the debug action hangs. A synchronous long event only runs once its loading screen has been drawn (`QueuedLongEvent.alreadyDisplayed`), and nothing is drawn headless, so the tool marks each event as drawn by reflection. `ordo/long_events` shows the loading queue.
- **The reload rebuilds every def from XML, so anything a mod adds to defs in code at startup is lost.** For example, SillyAnimalThings adds abilities and trainables to races. Such a mod must patch `PlayDataLoader.HotReloadDefs` with a Harmony postfix that queues its setup again with `LongEventHandler.QueueLongEvent`. Neither `LongEventHandler.ExecuteWhenFinished` (it runs before the reload has started) nor `LoadAllPlayData`'s flag (it means `recovering`, not a hot reload) works for this. See `SillyAnimalThings/src/SillyAnimalThings.cs`.

## C#: .NET hot reload through `tools/HotReloadDelta`

Waylith's runtime (`.NET 10.0.15-waylithclr`) accepts hot reload updates for a mod's Debug build with no setup: `MetadataUpdater.IsSupported` is true, and no `DOTNET_MODIFIABLE_ASSEMBLIES` or debugger is needed. `ordo/runtime_info` reports this. The game loads mods from their files into the default load context.

Edit the code, then:

```
pwsh -NoProfile -File tools/HotReloadDelta/hot_reload.ps1 -Project <Mod>               # the test game
pwsh -NoProfile -File tools/HotReloadDelta/hot_reload.ps1 -Project <Mod> -Game Live     # the player's own game
```

It asks the running game which build it loaded (`moduleVersionId` in `ordo/runtime_info`), takes that build's source from the archive `tools/deploy.ps1` keeps, makes the delta from it to this checkout, and applies it. There is no baseline to take first, and it doesn't matter what was edited, built, deployed or promoted since the game started. Repeat for further edits: deltas chain per running game, in `~/.gabs/rimworld/sessions`. The archive keeps the last 20 builds of each project, and is pruned only while no RimWorld runs.

**The player's game (`-Game Live`):**

- Everything that differs from the build it runs is applied, so work in progress in this checkout would go too. Look with `-DryRun`, and take only some files with `-Files <path>,<path>`.
- A change to a method with a lambda, local function or query is refused (see below); `-Force` overrides, which risks breaking that method until their next restart.
- Hot reload only when the user asks for the change in their running game. It's gone at the restart, so also deploy and promote it.
- It needs bridge tools from 2026-12-26 or later in that game, and a build deployed since then. Otherwise it says so: promote both, and it works from the next start.

- **Applies:** changed method bodies, new methods, new fields, and new types (whose static initializer runs on first use).
- **Needs a restart** (the script says so and writes nothing): removed methods, changed signatures, new properties ("new PropertyGet"; use a method instead), and new constructors or virtual methods on existing types. Removed types and fields are only noted, since they stay loaded harmlessly.
- **Lambdas break under Harmony:** on 2026-12-14 a delta of Tweaks' `MapComponent_ToolAssignments.Assign`, which has non-capturing lambdas, applied fine but threw `BadImageFormatException: Field token out of range` at its next call, from Harmony's JIT hook (`MonoMod...Core60Runtime.JitHookDelegateHolder.CompileMethodHook`) compiling the re-emitted lambda (`<Assign>b__14#2_1#2`). It hit lambdas the edit didn't touch, and a second delta didn't fix it: the method stays broken until restart. Keep deltas to methods without lambdas or LINQ delegates; the script refuses them for the player's game.
- **Not rerun:** static constructors, such as `[StaticConstructorOnStartup]` Harmony patching. A new or changed Harmony patch needs a restart. Static field initializers run in the static constructor too, so the delta compiles but a changed table (`static readonly Dictionary<...> X = new() { ... }`) keeps its old contents. To change one live, build it on first use in a method instead: a new field plus `static Dictionary<...> X() => x ??= new() { ... }`. The new field starts null, so the method builds the new contents (OutfitPlanner's `ApparelCatalog.LayerMerges`, 2026-12-16).
- **Files linked in from elsewhere in the repo reload too** (since 2026-11-28): `shared/`, and the MultiFloors fork's `tests/` in BridgeTools. The snapshots mirror the repo, and take every `.cs` file on the compiler's command line. Files outside the repo and generated ones under `obj` count as unchanged.
- **Lost on restart:** the deployed DLL on disk is unchanged, so deploy (and promote) the change for the next start.
- **Smart App Control:** with it on, Windows blocked the freshly built `HotReloadDelta.dll` ("An Application Control policy has blocked this file"; Code Integrity events 3033/3077). The user turned it off on 2026-11-28. If it's back on, don't work around it: restart the game instead.
- **`dotnet` on PATH:** a runtime-only install can come before `~/.dotnet`, and building with it fails with "SDK not found". Since 2026-12-16 the script, like `.run/Deploy.ps1`, uses the first `dotnet` that has an SDK.
- `ordo/apply_update` with no delta paths fails for every assembly ("The assembly update failed."): the runtime rejects an empty delta. It says nothing about whether real deltas will apply; try a real one.

### Writing a fix that hot reloads

Aim for this in the first version of a fix, where possible. Applying it to the player's game still waits until they ask.

1. **Look for a hook that already runs** at the broken spot: a patch method of ours, a method it calls, or a shared hook such as the MultiFloors fork's `NeedsAcrossLevels` (every job giver's `TryIssueJobPackage`). `ordo/patches` shows what's patched in the running game.
2. **Change only bodies without lambdas, local functions or queries**, and put new logic in new methods or types. Startup tables aren't rebuilt and lookups may have cached the old answer, so handle both in the method that reads them.
3. **Dry-run it on the player's game**: `hot_reload.ps1 -Project <Mod> -Game Live -DryRun -Files <path>`. It lists the methods it would update.
4. **Test it the way it will be applied**: start a test game on the build without the fix, see the new scenario fail, hot reload the fix, see it pass.
5. **Then make the lasting version**, if the clean code isn't the reloadable one, and deploy, test and promote it for the next start.

Example (2026-12-31, the fork's Fix 92): the clean fix was one row in a static table, which is built at startup and whose initializer has lambdas. A few lines in `IndexOf`, which reads the table, added the row in the running game; the row itself replaced them afterwards.

When it can't be done (a new Harmony patch, a changed signature, a new def class), write the clean fix and say it needs a restart.

### The bridge tools

The bridge tools hot reload the same way: `hot_reload.ps1 -Project BridgeTools`. Checked on 2026-11-13, by editing a tool's method and an async scenario, then reverting both as a chained second delta. RimBridgeServer loads them with `Assembly.LoadFile` into their own non-collectible load context, which the runtime accepts.

- **Applies:** edits to the bodies of scenarios, showcase clips, `Stage` and existing tools, including async methods.
- **Needs a restart:**
  - A new tool, or a change to a tool's parameters. RimBridgeServer reads the `[Tool]` methods once, at startup.
  - A new scenario or clip. The lists that hold them (`SillyAnimalThingsScenarios.All` and the like) are static field initializers, which aren't rerun. Untested, but it follows from the rule above. To add one without restarting, add it in an existing entry's method instead.

How it works: `HotReloadDelta` does what `dotnet watch` does on the build side. It compiles the loaded build's source and the current source with Roslyn using the build's own arguments, finds changed and new members, and emits metadata, IL and PDB deltas with `EmitDifference`. Its baseline comes from the archived copy of the loaded DLL and its embedded PDB. `ordo/apply_update` calls `MetadataUpdater.ApplyUpdate` in the game.

Tools that don't work here: Reloader and Rimworld-Doorstop need Unity's Mono runtime or Doorstop, which Waylith doesn't have. Lib.QuickReload is deprecated and HotSwap archived. EditCompileReload would probably work, since it's plain .NET, but it supports fewer kinds of change than the runtime's own hot reload.

## Scenarios as unit tests in Rider

`tools/ScenarioTests` makes the scenarios in BridgeTools show as tests, under the class and method that implement them. Running them deploys their mods and BridgeTools to the user's slot, then runs `test_matrix.ps1` with `-TestsFile` and `-EventsFile`. Debugging them adds `-WaitForDebugger`: one game at a time, whose scenarios wait until `ordo/runtime_info` says a debugger is attached. Each result shows as its scenario ends: `ordo/run_scenarios` writes them to its `progressFile`. The game stays running for the next run (`-Keep`), unless it was debugged, failed or had a window.

- **Scenarios are found by a regular expression** over the source (`ScenarioSource.cs`), so an entry must keep the form `new("name", "suites", Method, ...)` or `new("name", "suites", context => Method(context, ...), ...)`, and its class must be in `ScenarioSets.cs`. Rider looks again after BridgeTools is built.
- **What Rider needs** (2026.3, read from its decompiled code and log): the `TestProjectMasks` entry in `RimworldMods.sln.DotSettings`; a reference to `Microsoft.NET.Test.Sdk`; BridgeTools' `.deps.json`; and a `*.TestAdapter.dll` below the folder of BridgeTools' DLL. When tests are missing, search `backend.*.log` for `BridgeTools,net10.0,VsTest`.
- **`IFrameworkHandle2.AttachDebuggerToProcess` isn't supported by Rider**, whose handler throws. The adapter runs `rider64 attach-to-process netcore <pid> <solution>` instead, which the running Rider picks up.
- An agent can run them with Rider's MCP `test_run_start`, but that uses the user's slot; prefer `test_matrix.ps1`.

## Debugging in Rider: attach to the running game

The game ships the .NET debugging files (`mscordaccore.dll`, `mscordbi.dll`) next to `coreclr.dll`, and a Debug build embeds its PDB, so breakpoints map to the source with no setup.

- Start the game through GABS; `games_status` gives its PID as `gamePid`. In Rider, use Run > Attach to Process and pick **.NET Debugger**, not ".NET and Native" or LLDB. The user does this in Rider; Rider's MCP `xdebug_*` tools may also attach.
- Breakpoints in mod code stop the game, with locals, stepping, method-calling expressions and the call stack down through the game's own code. Rider reports "didn't find the associated module" until the mod's DLL loads, then binds the breakpoint.
- While stopped, the game's main thread is paused, so bridge calls hang until you resume. A scenario run started before the stop carries on afterwards.
- Stopping the debug session detaches; the game keeps running.
- **Not combinable with `ordo/apply_update`:** while a debugger is attached, the runtime refuses updates ("Assembly updates cannot be applied while a debugger is attached"). Detach first, or use Rider's own hot reload through the debugger (untested here).
