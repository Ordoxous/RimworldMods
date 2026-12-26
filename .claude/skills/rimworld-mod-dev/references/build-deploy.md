# Building and deploying

## Paths

- RimWorld: `D:\SteamLibrary\steamapps\common\RimWorld` (1.7, game data under `Data\`, `Assembly-CSharp.dll` in the install root). `Directory.Build.props` sets `SteamLibraryDirectory` to `D:\SteamLibrary`; override it in a git-ignored `Directory.Build.local.props` on another machine.
- `dotnet` may not be on `PATH`: use `~/.dotnet/dotnet.exe`. If a build step prints nothing at all, check that it actually ran.
- **Two installs.** Builds deploy to the session's test slot, `D:\RimWorldTest` (`RimWorldTestDirectory`), `D:\RimWorldTest-2` or `-3`, and reach the player's game only through `tools/promote.ps1`. In both, mods are in `Mods\<ProjectName>` and BridgeTools in `BridgeTools\Ordo` (companions load from there, not from `Mods`). A mod never deployed since the split (2026-12-26) is still a junction to the player's copy in the test install.

## Building

```
dotnet build <Mod>/<Mod>.csproj                      # build into <Mod>/out
dotnet build <Mod>/<Mod>.csproj -t:CopyToRimworld    # build, then deploy to the test install
pwsh -NoProfile -File tools/promote.ps1 -Mod <Mod>   # then, when it's ready, into the player's game
```

- The configuration defaults to Debug, and every configuration builds to `out/Assemblies`, so `-c` isn't needed. The Debug build embeds its PDB and isn't optimized, which is what hot reload and the debugger need.
- `CopyToRimworld` depends on `Build`, then runs `tools/deploy.ps1`: it makes the test install's folder match `out/`, and keeps the build in `~/.gabs/rimworld/builds/<Project>/<MVID>` with its source and compiler arguments, for hot reload. A DLL a game has loaded is moved aside (to `RimWorldReplaced` on the same drive), so a running game doesn't block it.
- **Test slots.** Three, so sessions can test different builds at the same time. Each is an install, a GABS game (`rimworld`, `rimworld-2`, `rimworld-3`) and a note in `~\/.gabs\/rimworld\/slots\/<n>.json` of who used it last. The code is in `tools\/common.ps1`.
  - A session gets a slot at its first deploy, `test_matrix.ps1` or `games_start`, and keeps it while its game or script runs and for 10 minutes after its last use. Then another session may take it. A session that comes back later may get another slot, so deploy again: `games_start` and `test_matrix.ps1` name the builds you didn't deploy. A game id that isn't your slot's is blocked, with the right one named. `tools\/slots.ps1` lists the slots.
  - At most 4 test games run at once over all slots, or 1 while the player's game runs, and no further one while less than 3 GB of memory is free. Two games can't use the same profile folder. `test_matrix.ps1` waits for its turn; `games_start` is blocked with the reason, so try again later.
  - With no slot free, a deploy fails with `ORDO003`. Wait; don't work around it, and don't stop another session's game.
  - Slots separate builds, not source. Sessions editing the same checkout still build each other's edits, so use a git worktree for a longer change.
  - Results are recorded for every slot in one place. Each scenario keeps its last run on each of the last 8 builds, and a report looks at the builds in your own slot.
- **Promoting:** `tools/promote.ps1 -Status` compares the installs, `-Mod a,b` (or `All`, `BridgeTools`) promotes what's deployed, not what's in the source tree. It stops when a scenario fails on that build, and warns about ones not run on it; `-Force` overrides. It works while the player's game runs, for the next start. Promote only when the user asks for a build in their game.
- **Work in your own checkout** when another session may be active: `tools/new_worktree.ps1 -Name <name>` makes one at `../RimworldMods.worktrees/<name>`, on its own branch, with a worktree of the fork inside. Sessions then can't build or commit each other's half-done edits.
- **MultiFloors as released:** with the fork checked out, everything compiles against the fork. `tools/check_multifloors.ps1` (about 45 s) builds the mods that use MultiFloors against the released code. Run it before promoting or publishing one after changing its MultiFloors code.
- Building copies `mod/` into `out/` and deletes files from `out/` that are no longer in `mod/`, except `Assemblies`.
- Building checks `mod/About/About.xml` (target `CheckAboutXml` in `Directory.Build.targets`) and fails with `ORDO001` errors naming the line. The rules are in the repo README's Conventions.
- `shared/` holds C# compiled into every mod as internal types (Rider shows them under a `shared` folder in each project). `shared/Harmony` (`HarmonyPatching.TryPatch`) is compiled only into mods whose About.xml mentions `brrainz.harmony`, so a mod without Harmony never references it. A change there rebuilds every mod that includes it.
- Other mods' DLLs come in as `<WorkshopReference Include="<AssemblyName>" WorkshopId="<id>" />`, resolved before compiling to the 1.7 `Assemblies` folder, or the 1.6 one. A missing Workshop mod fails the build with its ID.
- In Debug, `build/LocalRimWorldReferences.targets` swaps each assembly `Krafs.Rimworld.Ref` provides for the file of the same name in the install root, when the version in `Version.txt` matches the package's. Rider then shows real method bodies. The build prints "Local RimWorld referenced: true (69 assemblies ...)". Only the package's names are swapped, because the root also holds the .NET runtime's DLLs. Release builds compile against the package. Both produce the same assembly references (checked on 2026-11-21). Pass `-p:EnableLocalRimWorldReferences=false` to turn the swap off.
- `RimWorldDirectory` has no trailing slash, so write `$(RimWorldDirectory)\Mods`, not `$(RimWorldDirectory)Mods`.
- `Krafs.Rimworld.Ref` follows the installed game: `Directory.Build.props` reads its `Version.txt` and takes the newest package up to that build, so a game update needs no change here. When that isn't the installed build, the build fails with `ORDO002` (target `CheckRimWorldVersion`, in every configuration; not in Rider's design-time builds). If the matching package is out, `dotnet restore --force --no-http-cache` picks it up; if it isn't yet, pass `-p:AllowRimWorldVersionMismatch=true` to build against the nearest older one, with the local swap above off. Without the game, a fallback version in the same file is used. Pass `-p:RimWorldRefVersion=<version>` to pin one.
- BridgeTools sets `IsRimWorldMod` false (no About.xml check, no `mod/` copy). It references every mod project through a glob, so a new mod needs no change there.
- Mods compile against a publicized `Assembly-CSharp` (`Krafs.Publicizer`), so protected and private game members are reachable. Overrides of protected methods must then be declared `public override`.

## Checking a deploy

- **Stale DLLs:** restoring files with `git` or copying files with old timestamps can make `dotnet build` skip compiling and deploy the old DLL. Use `-t:Rebuild` when in doubt.
- Check the deployed DLL, not the source: search it for a new class or method name, or compare hashes with `out/Assemblies`.
- `ordo/runtime_info` reports the assembly the game actually loaded, with its path and `moduleVersionId`, the name of its folder in the build archive.

## Reading the game's code

- **DecompilerServer** (pardeike, v1.5.0 since 2026-11-28; `~\Tools\decompiler-server\decompilerserver-v1.5.0-win-x64\DecompilerServer.exe`) is a user-scope MCP server, `decompiler`, with its `decompiler-mcp` skill in `~\.claude\skills`. Grep the decompiled copy (below) first for reading code; use this server for call questions (`find_callers`, `find_usages`, `find_callees`), IL before writing a transpiler (`get_il`), string literals in loaded assemblies, and comparing two versions of a DLL under aliases (`compare_contexts`, `compare_symbols` with `compareMode: "body"`), such as a game update, a RimBridgeServer update, or two builds of the same mod. Its tools load at session start. Use a byte search over the Workshop folder to find which of hundreds of mods' DLLs holds a string.
- ilspycmd is installed globally since 2026-11-23, at `~\.dotnet\tools\ilspycmd.cmd` (a `.cmd`, so run it from PowerShell, not Git Bash). For a DLL the decompiled copy (below) does not hold, run `ilspycmd.cmd -p -o <out> <dll>`, with `<out>` in the scratchpad. Scratchpad output doesn't survive between sessions, so expect to regenerate it.
- **A decompiled copy of the game and every active mod** is kept at `C:\Users\Ben\RimWorldDecompiled` (since 2026-12-19; 587 DLLs, 170 MB): `game\<Dll>\` and `mods\<packageId>\<Dll>\`, one `.cs` per type, with `index.tsv` (packageId, mod name, DLL, folder). Grep it for questions across mods ("which mods call `Map.IsPlayerHome`", "which job givers search the map") instead of loading DLLs one by one. Refresh it after Workshop updates or mod list changes with `pwsh -NoProfile -File tools/decompile_mods.ps1` (only changed DLLs are redone; `-All` for every installed mod, not only active ones). It reads the active list from `ModsConfig.xml`, so it reflects the player's own game, not a test profile.
- **The index** (`C:\Users\Ben\RimWorldDecompiled\index`, by `tools/index_mods.ps1`, rebuilt at the end of `decompile_mods.ps1`): tab-separated tables of every installed mod (723 with the game's DLCs, 2026-12-19), def (84k), XML patch operation (23k), decompiled type (37k) and Harmony patch target (8k), each row naming its file. `index\README.md` has the columns and example greps. The tables cover what the game loads (root folders and the newest version folder up to 1.7, with their optional `Mods\<mod>` folders; `loadFolders.xml` isn't read). Types and Harmony targets cover the active mods only, since only those are decompiled. `harmony.tsv` comes from attributes and `AccessTools` lookups by regex, so it misses targets built at run time.
- **Rider's index isn't the tool for this.** Its MCP tools (`search_symbol`, `find_usages`) only see the solution open in the IDE, which is this repo. Adding the 580 decompiled `.csproj` files ilspycmd wrote would make the user's IDE load and index every mod while they work. A grep over the tables and the `.cs` files answers the same questions in seconds. To browse one mod's code with navigation, open its folder's `.csproj` in a separate Rider window.
- Other mods' DLLs decompile the same way, with `-r "D:\SteamLibrary\steamapps\common\RimWorld"` so it resolves the game's types: Workshop mods are under `D:\SteamLibrary\steamapps\workshop\content\294100\<id>`. For MultiFloors, read the source of the fork in `MultiFloors/` (its own private repo, git-ignored here) instead; its `PrepatcherFields` lists the fields it injects and `HarmonyPatch_ExposePrepatcherFields` which of them are saved.
- Waylith's own engine code is in `Waylith.dll`, and its launcher is in `RimWorld.dll`. When the user opens one in Rider's Assembly Explorer, the decompiled types land in `%APPDATA%\JetBrains\Rider2026.2\resharper-host\DecompilerCache`, where they can be read. Rider's MCP tools can't reach them directly.

## Conventions

The repo's rules are in the Conventions section of the root `README.md`: names, project files, About.xml, Harmony, other mods, code and XML. Read it before adding a mod or a dependency. The About.xml rules fail the build; nothing else checks the others. A few that matter for the tooling here:

- Run `dotnet format whitespace <project>` after writing C#; it fixes indentation and braces but doesn't wrap parameters.
- Package IDs are `Ordo.<Mod>`. The bridge tools treat any running mod with code whose packageId starts with `Ordo.` as "ours".
- A mod's `.csproj` holds only `WorkshopReference` items (and comments on them). Put any build setting in the root files instead.
