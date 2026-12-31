# RimworldMods

Ordoxous' RimWorld 1.7 mods, plus the tooling used to test them in a running game. Each mod has its own folder and its own `README.md` for working on it.

## Mods

| Folder | Name in game | Package ID | What it does | Needs | In-game tests |
|---|---|---|---|---|---|
| [AllowedThings](AllowedThings/README.md) | Allowed Things | `Ordo.AllowedThings` | A new panel for the item filter of stockpiles, bills, policies and pens: browse by category, search by item, category or mod, a one-line summary, and conditions (fresh, tainted...) apart from the items, hiding those they rule out. With presets that storages can follow, undo, copy and paste between screens, and a window of all storage | Harmony | 39 scenarios |
| [SillyAnimalThings](SillyAnimalThings/README.md) | SillyAnimalThings | `Ordo.SillyAnimalThings` | Gives animals abilities, granted by tags and gated by training, that the AI uses when animals fight | Harmony, Odyssey (Biotech optional) | 50 scenarios, 22 showcase clips |
| [MechUpgradesUi](MechUpgradesUi/README.md) | Mech Upgrade Policies | `Ordo.MechUpgradesUi` | Apparel-style upgrade policies for Mechanoid Upgrades: mechs fetch allowed upgrades and drop unwanted ones by themselves. Policies can be copied as text into another save | Biotech, Mechanoid Upgrades (MultiFloors optional) | 40 scenarios, 4 showcase clips |
| [LegendaryIsUnique](LegendaryIsUnique/README.md) | LegendaryIsUnique | `Ordo.LegendaryIsUnique` | A Legendary craft of a weapon that has an Odyssey unique variant makes the unique version | Harmony, Odyssey (VSE optional) | 8 scenarios |
| [Tweaks](Tweaks/README.md) | Tweaks | `Ordo.Tweaks` | Small, individually switchable changes to the base game and other mods | Harmony, Biotech, WVC Work Modes, XML Extensions (MultiFloors, Simple Sidearms and others optional) | 222 scenarios |
| [BioFuelFertilizer](BioFuelFertilizer/README.md) | BioFuelFertilizer | `Ordo.BioFuelFertilizer` | Hydroponics basins, plant pots and other plant growers take VE Recycling's reclaimed biopacks as fuel; a fueled grower's cells get a fertility multiplier while the packs are used up over time | Harmony, Vanilla Recycling Expanded (Biotech, for the biopacks) | 7 scenarios |
| [BlueprintMaterials](BlueprintMaterials/README.md) | Blueprint Materials | `Ordo.BlueprintMaterials` | A Select Material gizmo on blueprints: change a placed blueprint's material, or a floor to another in its group, without cancelling it. Each material shows its stock and what the selection needs, with "Most in stock" and "Cheapest" quick picks | Harmony (MultiFloors optional) | 16 scenarios, 2 showcase clips |
| [ColonistBarJobs](ColonistBarJobs/README.md) | Colonist Bar Job Icons | `Ordo.ColonistBarJobs` | An icon on each colonist bar portrait for what the colonist is doing now: the bench, item or building they work on, or the kind of work. Its tooltip gives the bill and progress, a click jumps to the job, and with Biotech mechs get icons in their control groups | Harmony (MultiFloors and Complex Jobs optional) | 16 scenarios |
| [NatureTab](NatureTab/README.md) | Nature Tab | `Ordo.NatureTab` | A Nature main tab, in place of Animals and Wildlife, with four pages: harvestable wild plants by kind (counts, days until ready, yields, plants at risk, one-click harvest), visible ore by kind (cells, veins, yield, value, overhead mountain, one-click mining), and the Animals and Wildlife tabs moved in, hosting Animal Tab's window when it's loaded | none | 35 scenarios |
| [ImproveTab](ImproveTab/README.md) | Improve Tab | `Ordo.ImproveTab` | An Improve main tab listing the colony's furniture, buildings and art by kind and material, with quality counts, beauty and value. Each kind opens to show its pieces. Mark a piece, a kind or everything listed for Simple Improve to improve, to a target quality; art is listed view only | Simple Improve | 7 scenarios |
| [DisallowedZone](DisallowedZone/README.md) | Disallowed Zone | `Ordo.DisallowedZone` | A zone you switch on in danger: while on, it's taken out of every colonist's and animal's allowed area, Unrestricted included, so pawns leave it, skip work in it and route around it | Harmony | 20 scenarios |
| [PolicyThings](PolicyThings/README.md) | Policy Things | `Ordo.PolicyThings` | Loading policies: haulers keep a shuttle loaded with what its policy allows, such as gear below excellent, up to a mass limit, after every trip. Apparel policy exceptions: items with their own quality, hit points and toggles, such as good T-shirts in an excellent only policy. And drug groups: similar drugs (confections, coffee, tea, alcohol...) in the drug policy window: one row of settings per group, members share one cooldown and are taken in a set order, each can be switched off per policy, with a group carry count, a tolerance limit and an Assign tab readout of when each group is next due. Groups ship as XML and are edited in the window | Harmony (Odyssey for shuttles, MultiFloors optional) | 40 scenarios |
| [AnimalGrazing](AnimalGrazing/README.md) | Animal Grazing | `Ordo.AnimalGrazing` | A grazing post to plant on open ground: handlers lead penned livestock out and tie them there to graze, up to the post's capacity and through its animal filter, and lead them back to their pen on Recall. Made for landing a gravship full of animals somewhere safe | Harmony (Odyssey optional) | 31 scenarios |
| [Saddlebound](Saddlebound/README.md) | Saddlebound | `Ordo.Saddlebound` | Ideology memes and precepts for Giddy-Up riders: riding as a cultural need, preferred mount species, mourning fallen mounts, glory for kills from the saddle, and Horde Riders factions that raid, trade and visit mounted | Harmony, Ideology, Giddy-Up 2 - Continued (MultiFloors optional) | 26 scenarios |
| [TabGroups](TabGroups/README.md) | Tab Groups | `Ordo.TabGroups` | Folds the bottom bar's main buttons into group buttons (Colonists, Knowledge, World, Other, Tools): clicking a group lists its tabs, hotkeys still work, and any button can be moved between groups in the settings, from a group's list with shift-click, or by pasting a shared layout. Long groups get a search box | Harmony | 13 scenarios |
| [BillThings](BillThings/README.md) | Bill Things | `Ordo.BillThings` | Everything about bills. A clearer Nice Bill Tab: each bill says why it isn't being worked on, named or automatic bill groups, and recipes grouped by apparel layer, weapon type and body part, with their stock and a filter for what can be made now. Crafting policies: named bill settings shared by every bill under them, across benches and, through a library, saves | Harmony, Nice Bill Tab (its Expansion, BWM and Everybody Gets One optional) | 52 scenarios |
| [OutfitPlanner](OutfitPlanner/README.md) | Outfit Planner | `Ordo.OutfitPlanner` | A planner window for outfits: sets of apparel, belt items included, that can all be worn together. A body part by layer grid shows what is filled, clashing items are dimmed and swapped in when picked, and each item gets a material, bench and bill repeat mode. Adds the bills to a bench or exports the outfit as a Dubs Mint Menus clone, then shows where they stand: bill status, stock, per-part protection, comfortable temperatures, title and role requirements | Harmony (Dubs Mint Menus and Everybody Gets One optional) | 21 scenarios |
| [WallCabinets](WallCabinets/README.md) | Wall Cabinets | `Ordo.WallCabinets` | Wall-mounted versions of VFE Production's drug, fabrication, kitchen sink, machining, smithing and tailor cabinets, to match VGE's wall tool cabinet: the same bonus and benches as the floor ones, sharing their limit per workbench | Odyssey, VEF, VFE Production, Vanilla Gravship Expanded (Dubs Bad Hygiene, Better Architect Menu and Progression: Production optional) | 8 scenarios |
| [RoleThings](RoleThings/README.md) | Role Things | `Ordo.RoleThings` | Shows who would be good at an ideoligion role: a Roles tab, also opened from the Social tab, ranks the colonists for each role by skill, passion and the work it would stop, and the role change ritual shows their level on the portraits | Harmony, Ideology (Vanilla Skills Expanded and MultiFloors optional) | 14 scenarios |

### Skipped

On hold since 2026-12-13 and unloaded from the solution in Rider. Their READMEs record where each stood.

| Folder | Name in game | Package ID | What it does | Needs | In-game tests |
|---|---|---|---|---|---|

## Layout

A mod's folder holds:

- `<Mod>.csproj`, which lists only the mod's references to other mods (see [Conventions](#conventions))
- its C# under `src/`
- what ships in the mod (About, Defs, Patches, Languages, textures) under `mod/`
- its `README.md`
- an `IDEAS.md` of ideas not yet planned or built; an idea moves into the README once it's taken on

The project name, assembly name and deployed folder under `RimWorld\Mods` are the same.

| Path | What it is |
|---|---|
| `Directory.Build.props` | Settings for every project: .NET 10, `Ordo.<Mod>` namespaces, the RimWorld reference packages, publicizing `Assembly-CSharp`, and the `out/Assemblies` output in every configuration. `SteamLibraryDirectory` defaults to `D:\SteamLibrary`; override it (or `RimWorldDirectory`) in a git-ignored `Directory.Build.local.props` |
| `Directory.Build.targets` | Targets for every project: `WorkshopReference`, copying `mod/` into `out/`, the `CopyToRimworld` deploy target, and the About.xml check |
| `build/LocalRimWorldReferences.targets` | In Debug builds, swaps the `Krafs.Rimworld.Ref` assemblies for the installed game's when the versions match, so the IDE shows real method bodies |
| `shared/` | C# compiled into every mod as internal types, so no mod depends on another's DLL. `shared/Harmony` (`TryPatch`) goes into each mod whose About.xml depends on Harmony; `shared/NoJobAuthors` (`SharedAuthors`: whether anyone can finish a recipe's unfinished items) goes into each whose About.xml names doug.nojobauthors; `shared/Defaults` (`ModDefaults`: whether 1trickPwnyta's Defaults is active, which of its categories are on, saving its settings) into each whose About.xml lists `defaults.1trickPwnyta`, with the reference to it; `shared/MultiFloors` (`MultiFloorsStack`: whether MultiFloors is active, a map's other levels, a map with its levels, home checks that count levels) into each mod whose About.xml lists `telardo.MultiFloors`, with the reference to MultiFloors (the local fork when it's checked out). A mod's own level helpers build on it |
| `tools/BridgeTools` | A companion DLL for RimBridgeServer that adds the `ordo/*` tools: spawning, scenarios, def and C# reloading, profiling, and showcase recording. Not a mod |
| `tools/deploy.ps1` | What `CopyToRimworld` runs: puts a build in the test install, and keeps it with its source so a game running it can be hot reloaded |
| `tools/promote.ps1` | Copies deployed builds into the player's own game, unless their scenarios fail; `-Status` compares the two installs |
| `tools/new_worktree.ps1` | Makes a checkout of its own for a piece of work, with the MultiFloors fork in it |
| `tools/profiles` | The GABS test profiles (`profiles.json`), and `sync_profiles.ps1`, which sets them up |
| `tools/check_multifloors.ps1` | Builds the mods that integrate with MultiFloors against the released MultiFloors instead of the fork |
| `tools/update_docs.ps1` | Puts the scenario counts in the mods table |
| `tools/BridgeTools/Scenarios` | The in-game regression suites, one `<Mod>Scenarios.cs` per mod |
| `tools/BridgeTools/Showcase` | Records captioned clips with the game's sound, one `<Mod>Showcase.cs` per mod |
| `tools/HotReloadDelta` | `hot_reload.ps1` applies C# changes to a running game, the test one or the player's, without a restart |
| `tools/ProcessAudioCapture` | Records only the game's sound, for the showcase |
| `tools/decompile_mods.ps1` | Keeps a decompiled copy of the game and every active mod at `C:\Users\Ben\RimWorldDecompiled`, redoing only changed DLLs, then runs `index_mods.ps1` |
| `tools/index_mods.ps1` | Indexes every installed mod into tables beside the decompiled copy (`index\`): mods, defs, XML patches, types and Harmony targets |
| `tools/test_matrix.ps1` | Runs the whole scenario suites of one or more mods over the fewest headless profiles, several games at a time (`-Windowed` adds the scenarios that need a window, `-Changed` takes only what your work since master affects); `-Report` shows what has passed on the current game and mod builds |
| `tools/ScenarioTests` | Shows the scenarios as unit tests in Rider, to run or debug from there; `test_matrix.ps1` runs them |
| `tools/return_focus.ps1` | Gives keyboard focus back when a windowed test game takes it on launch; start it in the background before starting a windowed profile |
| `.run/Deploy.ps1` | Builds one mod, or with `All` the whole solution at once, and deploys to the test install |
| `.claude/skills/rimworld-mod-dev` | How to build, deploy, test, reload, debug, profile and record any mod here. Written for coding agents, but it's the most complete guide to the workflow |

## Building

```
dotnet build <Mod>/<Mod>.csproj                      # build into <Mod>/out
dotnet build <Mod>/<Mod>.csproj -t:CopyToRimworld    # build, then deploy to the test install
pwsh -NoProfile -File tools/promote.ps1 -Mod <Mod>   # copy that build into your own game
```

- Deploying goes to a test copy of the game (`RimWorldTestDirectory`, `D:\RimWorldTest`; Claude Code sessions also use `D:\RimWorldTest-2` and `-3`, one each), so work in progress never reaches the game you play. `tools/promote.ps1` does that as a separate step.
- Mods load only at startup, so a deploy or promotion takes effect at the next start. Both work while a game runs. `tools/HotReloadDelta/hot_reload.ps1` changes one that is running.
- The configuration defaults to Debug, which hot reload and the debugger need. Every configuration builds to `out/Assemblies`.
- Building copies `mod/` into `out/` and removes files deleted from `mod/`. Deploying makes the mod's folder in the test install match `out/`. It fails with `ORDO003` while other sessions hold every test copy.
- Building checks `mod/About/About.xml` against the About.xml rules below, and fails with an `ORDO001` error on the line at fault. It also fails with `ORDO002` when the RimWorld reference package doesn't match the installed game; `-p:AllowRimWorldVersionMismatch=true` builds anyway.
- Mods that depend on Workshop mods compile against the Workshop copies under `steamapps\workshop\content\294100` (see `WorkshopReference` below). When a dependency has no 1.7 folder, they fall back to its 1.6 one.

## Testing

Tests run inside the real game. GABS launches RimWorld with a per-mod profile, a separate data folder that opens straight into a blank test map. RimBridgeServer exposes the game as tools, and `ordo/run_scenarios` runs the mod's scenario suite against it. A headless profile runs a suite in seconds. Each mod's README lists its profiles, suites and latest results; `tools/test_matrix.ps1 -Report` shows what has passed on the current builds. The `rimworld-mod-dev` skill covers the whole workflow, including setting up a new mod.

## Conventions

Rules marked **(checked)** fail the build when broken.

### Names and layout

- Package IDs are `Ordo.<Mod>`, and C# namespaces `Ordo.<Mod>`. New defNames use the `Ordo_` prefix.
- A mod has `src/`, `mod/About/About.xml`, `mod/Languages/English/Keyed` if its code shows any text, a `README.md`, a row in the mods table above, and a scenarios file in `tools/BridgeTools/Scenarios`.
- Each mod's `README.md` is its developer documentation: design, how to test it, results, history and open questions. Update it with any change to the mod.

### Project files

- A mod's `.csproj` holds only references to other mods. Build settings belong in `Directory.Build.props` and `Directory.Build.targets`, so a mod with no dependencies is just `<Project Sdk="Microsoft.NET.Sdk" />`.
- Reference a Workshop mod by assembly name and Workshop ID, never by `HintPath`:
  ```xml
  <ItemGroup>
      <WorkshopReference Include="MechanoidUpgrades" WorkshopId="3365118555" />
  </ItemGroup>
  ```
  It resolves to the mod's 1.7 `Assemblies` folder, or its 1.6 one, and stays out of the output. A missing mod fails the build with a message saying which one. For a mod that keeps its DLL in a folder under `Assemblies`, add `Subfolder="net472"` (as ImproveTab does for Simple Improve).

### About.xml

- **(checked)** `packageId` is `Ordo.<Mod>`, `author` is `Ordoxous`, `url` is the mod's folder on GitHub, `supportedVersions` includes the current RimWorld version, and `name` and `description` aren't empty.
- **(checked)** Every dependency has a `displayName`, and every dependency other than a DLC has a `steamWorkshopUrl` or `downloadUrl`.
- **(checked)** Every dependency, DLCs included, is also in `loadAfter`.
- **(checked)** So is every optional integration: each mod named in a `MayRequire` or `MayRequireAnyOf` in `mod/`, or in a `ModsConfig.IsActive("…")` in the code. DLCs are exempt, since they always load first. An integration found only by type name, such as ColonistBarJobs' CM Mood Bar, isn't caught, so add it by hand.
- **(checked)** `brrainz.harmony` is a dependency if and only if the mod's own code uses `HarmonyLib` (`shared/` doesn't count). Every project compiles against Harmony, so About.xml is the only place that says whether a mod needs it.

### Harmony

- One Harmony ID per mod: its package ID, `Ordo.<Mod>`. `typeof(X).Namespace` gives it from any class in the root namespace.
- Patch from a `[StaticConstructorOnStartup]` class. Use the `Mod` constructor only when a patch must be in place before defs finish loading, and say why in a comment.
- Patch by hand with `AccessTools` lookups, not `[HarmonyPatch]` attributes, and through `harmony.TryPatch(original, "Type.Method", "what stops working", prefix: …)` from `shared/Harmony`. When `original` is null it logs a warning and returns false, and it logs an error if patching throws. Either way the patches after it still apply. A throw in a `[StaticConstructorOnStartup]` constructor would skip them, and leave the class unusable.
- Null-check every other lookup (fields, inner types, another mod's types) before using it, and skip the feature that needs it. When one patch only makes sense with another, apply it only if `TryPatch` returned true for the first, as DisallowedZone does.

### Other mods

- A hard dependency is a `WorkshopReference`, and the calls into it go through one adapter class, as Saddlebound's `GiddyUpAdapter` does.
- An optional mod's types are touched only inside a `[MethodImpl(MethodImplOptions.NoInlining)]` method that runs when the mod is active, as Tweaks does for BiotechPatch, so they're never resolved when it's missing. Its XML is guarded with `MayRequire`.
- A Harmony patch method whose signature names an optional mod's type is passed by name, `new HarmonyMethod(typeof(X), nameof(Prefix))`, never as a delegate (`new HarmonyMethod(Prefix)`). C# caches a method group's delegate in a hidden static field of that delegate's type, and dev mode's `ReportProbablyMissingAttributes` reads the type of every static field of every type, so a missing mod logs a `TypeLoadException`. The same goes for any static field or lambda that names its types.
- Each optional integration gets its own GABS profile pair, so its scenarios run.

### Code and XML

- Formatting is set in `.editorconfig`, which Rider and `dotnet format` both read: spaces, never tabs; 4 for C#, project files, JSON and PowerShell, and 2 for XML and Markdown; LF line endings.
- C#: file-scoped namespaces, braces on their own line, and one parameter per line in method signatures. `dotnet format whitespace <project>` fixes indentation and braces; Rider's reformat also wraps parameters.
- Text the code shows players goes through `Keyed` translations and `.Translate()`.
- Log lines start with `[<Mod>]`.
- Settings are a `<Mod>Settings : ModSettings` and a `<Mod>Mod : Mod`.
- Fields RimWorld loads from XML or saves keep its camelCase names; `.editorconfig` allows them.
- XML: guard DLC content with `MayRequire="Ludeon.RimWorld.<DLC>"`.
