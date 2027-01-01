---
name: rimworld-mod-dev
description: How to build, deploy, test, reload, debug, profile and record RimWorld mods in this repo (RimworldMods) — running the game through the gabs MCP server and RimBridgeServer, the ordo/* bridge tools, the in-game scenario suite, def and C# hot reload, and the pitfalls of RimWorld 1.7 on Waylith. Use when building or deploying any mod here, starting the game, testing a change in game, writing scenarios, setting up testing for a new mod, reloading without a restart, attaching a debugger, profiling with Dubs Performance Analyzer, or recording a showcase video.
---

# RimWorld mod development in this repo

Each mod is a folder at the repo root (`SillyAnimalThings`, `Tweaks`, `MechUpgradesUi`, ...) holding `<Mod>.csproj`, C# under `src/` and the mod's files (About, Defs, Patches, Languages, textures) under `mod/`. The project name, assembly name and deployed folder under `RimWorld\Mods` are all the same. `tools/` holds the shared test tooling:

| Path | What it is |
|---|---|
| `tools/BridgeTools` | A RimBridgeServer companion DLL that adds the `ordo/*` tools: spawning, casting, scenarios, reloading, profiling, recording. Not a mod. |
| `tools/BridgeTools/Scenarios` | The in-game regression suite: one `<Mod>Scenarios.cs` per mod, registered in `ScenarioSets.cs` |
| `tools/BridgeTools/Showcase` | Records captioned clips with sound: one `<Mod>Showcase.cs` per mod, registered in `ShowcaseSets.cs` |
| `tools/test_matrix.ps1` | Runs a mod's whole suite over the headless profiles it needs, and reports what has passed on the current game and mod builds |
| `tools/ScenarioTests` | A VSTest adapter that lists the scenarios as unit tests in Rider and runs or debugs them through `test_matrix.ps1` |
| `tools/HotReloadDelta` | Makes .NET hot reload deltas for a running game (`hot_reload.ps1 -Project <Mod>`, with `-Game Live` for the player's) |
| `tools/promote.ps1` | Copies deployed builds from the test install into the player's own game |
| `tools/new_worktree.ps1` | Makes a checkout of its own for a piece of work, so sessions stay out of each other's files |
| `tools/profiles` | The GABS profiles as a manifest, and the script that applies it |
| `tools/ProcessAudioCapture` | Records only the game's sound, for the showcase |

Each mod's `README.md` is its developer documentation: design, how to test it, test results, history and open questions. Read it before working on the mod and update it after. The repo's own `README.md` lists the mods and the layout. A mod still being set up may have a `HANDOFF.md` instead, until its work is done and folded into a README.

## The everyday loop

1. **Build and deploy** to the test install (see [build-deploy.md](references/build-deploy.md)). If other sessions may be working in this repo, work in a worktree (`tools/new_worktree.ps1`). `CopyToRimworld` builds first, so one command does both:
   ```
   dotnet build <Mod>/<Mod>.csproj -t:CopyToRimworld
   ```
   Do the same for `tools/BridgeTools/BridgeTools.csproj` when the tools changed. `dotnet` may not be on `PATH`; it's at `~/.dotnet/dotnet.exe`.
2. **Start the game** through the `gabs` MCP server (`games_start`, game id of your test slot, with the mod's profile), then `games_connect`. Profiles open straight into a blank 33x33 test map. Prefer a `-headless` profile unless you need to see the game. Before starting a windowed profile, start `pwsh -NoProfile -File tools/return_focus.ps1` in the background: the user works or plays while tests run, and it gives focus back if the game's window takes it. See [live-testing.md](references/live-testing.md).
3. **Test** with `ordo/run_scenarios` (pass `suite` or `filter` to narrow it, and `mod` if several mods are loaded). Add `_rimBridgeTimeoutMs` to its arguments for a run over 60 s. For a mod's whole suite over every profile it needs, run `tools/test_matrix.ps1 -Mod <Mod>`; its `-Report` shows what has passed on the current builds. Call bridge tools with `games_call_tool`; find them with `games_tool_names` (brief) and `games_tool_detail`.
4. **Change and retest without restarting**: XML via deploy + `ordo/hot_reload_defs`; C# via `tools/HotReloadDelta/hot_reload.ps1 -Project <Mod>`. See [reload-and-debug.md](references/reload-and-debug.md). The bridge tools hot reload the same way (`-Project BridgeTools`). Restart for Harmony patches, changed signatures, new bridge tools or tool parameters, and new scenarios or clips.
5. **Stop** with `games_stop`, or `games_kill` for a headless game. Your test slot is free for other sessions 10 minutes later, or at once with `tools/slots.ps1 -Release`.
6. **Promote** with `tools/promote.ps1 -Mod <Mod>` when the user wants the build in their own game.

The running game is the fixture: keep one running and run suites one after another. Each scenario sets up its own site and cleans up.

## References

Load what the task needs:

- [build-deploy.md](references/build-deploy.md): how the shared build files work, deploying, checking that the deployed DLL is the new one, decompiling the game, and where the repo's conventions are.
- [live-testing.md](references/live-testing.md): GABS and its profiles, the test save, the `ordo/*` tools, the scenario suite, and every known pitfall when driving the game.
- [profiles.md](references/profiles.md): every existing GABS profile, what it loads and which suites it is for. Search it for the mod's name.
- [writing-scenarios.md](references/writing-scenarios.md): writing or changing scenarios, with the stage helpers, cleanup and lessons from flaky tests.
- [new-mod-setup.md](references/new-mod-setup.md): setting up a new or existing mod for live testing, with its own GABS profiles, scenarios and showcase.
- [reload-and-debug.md](references/reload-and-debug.md): def hot reload, C# hot reload and its limits, attaching Rider's debugger.
- [profiling.md](references/profiling.md): timing a mod with Dubs Performance Analyzer during a scenario run, finding what slows a running game (the player's own too) with `tools/perf_profile.ps1`, and the mod's own `Analyzer.xml` tab.
- [showcase.md](references/showcase.md): recording captioned clips and a highlight reel with the game's sound.
- [rimworld-gotchas.md](references/rimworld-gotchas.md): RimWorld 1.7 and Waylith API behaviour that looks like a bug but isn't.

## Rules that save the most time

- **Read the game's or another mod's code in the decompiled copy first**: `C:\Users\Ben\RimWorldDecompiled` holds the game (`game\Assembly-CSharp`, every DLC included, plus `Waylith` and `RimWorld`) and every mod in the player's active list (`mods\<packageId>\<Dll>\`, one `.cs` per type; `index.tsv` maps mod names to folders). Grep it, don't guess an API or decompile into the scratchpad again. It's how to answer questions across mods ("which mods call `Map.IsPlayerHome`", "which job givers search only the pawn's map"), which a DLL at a time can't. **Start with its `index\` tables** (see `index\README.md`): `mods.tsv` (every installed mod: active or not, folder, description), `defs.tsv` (every def of the game and every mod), `xml_patches.tsv`, `types.tsv` (every type with its base types) and `harmony.tsv` (who patches what). One grep there answers "which mod adds this def", "who patches `JobGiver_GetRest`", "every subclass of `ThinkNode_JobGiver`". Refresh both after Workshop updates or mod list changes with `pwsh -NoProfile -File tools/decompile_mods.ps1` (only changed DLLs are redone, then the index is rebuilt, about 5 minutes). Use the `decompiler` MCP server for call graphs and IL. Details in [build-deploy.md](references/build-deploy.md).
- Follow the repo README's Conventions. The build enforces the About.xml rules (`ORDO001` errors); the rest, such as one Harmony ID per mod, patching through `TryPatch` and `WorkshopReference` for other mods' DLLs, are up to you.
- While the user's own game is running, test profiles may be started without asking, headless or windowed; keep windowed runs short. Tell the games apart by path (`Get-Process RimWorld | select Id, Path`: test games run from `D:\RimWorldTest`, `-2` or `-3`). GABS stops the process it launched, not whatever is called RimWorld (checked 2026-12-26), so `games_kill` leaves the user's game alone; a hook (`tools/guard_test_slot.ps1`) blocks stopping a test game another session started, and `rimworld-main`.
- **Write the first version of a fix so it can be hot reloaded, where possible**, so the user can have it in their running game without a restart: change a method body that already runs, or one the mod's existing patches already call, before adding a Harmony patch, a startup table row or a changed signature, and keep lambdas and LINQ out of the methods it changes. Check with `hot_reload.ps1 -Game Live -DryRun`, which applies nothing. Don't bend the lasting code for it: when the clean version needs a restart, make a small reloadable one first, then replace it. See "Writing a fix that hot reloads" in [reload-and-debug.md](references/reload-and-debug.md).
- Deploys go to the test install only, and the user's game changes only through `tools/promote.ps1` or `hot_reload.ps1 -Game Live`. Both are fine while it runs; a promoted build applies at the next start. DLLs and companions load only at startup, so restart the test game after deploying one.
- Sessions test side by side in three **test slots**, each a test copy of the game with a GABS game of its own (`rimworld`, `rimworld-2`, `rimworld-3`). Your first deploy or start takes one; `pwsh -NoProfile -File tools/slots.ps1` shows which is yours, and that is the game id to pass to GABS. See "Test slots" in [build-deploy.md](references/build-deploy.md).
- Test profiles launch a slot's copy of the game, such as `D:\RimWorldTest`, made by `tools/test_install.ps1`. Its own Mods folder links the profiles' Workshop mods (Harmony and RimBridgeServer among them), so test games run without the Steam client, and the player's game never sees those mods twice. The project's `.claude/settings.json` has a PreToolUse hook that syncs it before every `games_start`. Test games don't connect to Steam (no `steam_appid.txt`), so the user can launch their own game meanwhile. When `games_connect` times out, read `~/.gabs/<game id>/launch.log` before anything else.
- A failed bridge call leaves a blocking "attention" item: clear it with `games_ack_attention` before carrying on.
- Read errors with `ordo/log` at `minimumLevel: error`; `rimbridge/list_logs` keeps only the last few dozen lines. Warnings are flooded by the bridge's own startup timing.
- Never record the user's microphone, which is ffmpeg's only audio input on this machine.
- Test animal AI against manhunters: enemy-faction animals flee.
- The game is Waylith (Vulkan/GLFW on .NET 10), not Unity. Don't assume Unity flags, Mono or Unity APIs.
