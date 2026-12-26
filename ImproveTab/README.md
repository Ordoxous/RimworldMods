# ImproveTab

Shows "Improve Tab" in game, package ID `Ordo.ImproveTab`. It adds an **Improve** main tab listing the colony's buildings that have quality (furniture, production benches, art and the rest), one row per kind and material, such as "Silver dining chair". Each row opens to show its pieces. From the one screen you can mark a piece, a kind or everything listed for [Simple Improve](https://steamcommunity.com/sharedfiles/filedetails/?id=3538863870) to improve, to a target quality.

## Dependencies

- **Hard:** Simple Improve (`Zei33.SimpleImprove`, Workshop 3538863870). It does the improving: the designation, the Improving work type, the jobs and the target quality. This mod only lists things and marks them.
- **Optional:** MultiFloors, for counting every level's colonists.
- **No Harmony:** the mod has no patches. Simple Improve needs Harmony itself.
- Simple Improve ships only a 1.6 folder, with its DLL in `1.6\Assemblies\net472`. The project's `WorkshopReference` passes `Subfolder="net472"`, which `Directory.Build.targets` added for it. It loads and works on 1.7, as the scenarios show.

## How it works

| Part | Where |
|---|---|
| The main button: `Ordo_Improve`, order 48 (after Wildlife) | `mod/Defs/MainButtons.xml` |
| Every call into Simple Improve: marking, cancelling, reading the mark and target, and its warnings | `src/SimpleImproveAdapter.cs` |
| The survey: the groups (one per def and stuff) and their pieces | `src/FurnitureSurvey.cs` |
| The table: Nature Tab's `TablePage`, copied and given groups that open to show their items in the same columns | `src/GroupedTable.cs` |
| The window: the toolbar, the columns, Improve and Cancel | `src/MainTabWindow_Improve.cs` |
| Hover highlight: outlines a row's pieces on the map (yellow marked, white not), with an arrow to the nearest when none are on screen | `src/ImproveHighlight.cs` |
| The Art toggle, the Below filter and the sort, saved with the game | `src/GameComponent_ImproveTab.cs` |

**What's listed:** `listerBuildings.allBuildingsColonist` with a `CompQuality`, spawned and not fogged, on the current map. Minified furniture in storage isn't listed. Groups are by `(def, Stuff)`.

**What can be improved** is Simple Improve's own test (`Designator_MarkForImprovement.CanDesignateThing`): a quality building with a `blueprintDef`, meaning one built from the Architect menu, and not already legendary. Art (sculptures, grave markers with art and so on) is made at a workbench and installed, so the game gives it only an install blueprint (`ThingDefGenerator_Buildings.ImpliedBlueprintAndFrameDefs`) and Simple Improve refuses it. The **Art** toggle (on by default) lists these "view only", with a tooltip saying why.

**Simple Improve's comp:** since its December 2026 update, Simple Improve declares `SimpleImproveComp` on every improvable building's def at startup (`CompInjectionPatch`, `LateCompInjectionPatch`), so every such building has it. Before that, a building got it only when its gizmos were first drawn. `SimpleImproveAdapter.Comp(add: true)` still adds it to a building without one, and does nothing for one that has it.

**Marking** follows Simple Improve's group gizmo (`ApplyQualityTargetToGroup`): for each piece below the target, or each piece that isn't legendary for "any improvement", set `TargetQuality` (on the comp; before December 2026 it was in `SimpleImproveMapComponent` by thing ID) and `IsMarkedForImprovement = true`, which adds the designation. A piece already marked gets the new target. After a click the mod gives Simple Improve's warnings once: legendary needs an inspiration or a role, and no colonist doing Improving work has the Construction skill for the target (`GetSkillRequirement`, `GetBestCaseSkillRequirement`). **Cancel** sets `IsMarkedForImprovement = false`, which drops any materials already delivered, as Simple Improve's own cancel does.

**Columns:**

| Column | Group row | Piece row |
|---|---|---|
| Kind | Icon and label in its material. Click to jump to the next piece, worst first | The piece. Click to jump to it and select it |
| Count | Pieces | |
| Quality | A slot for each quality, awful to legendary, with the count in that quality's color. Sorts worst first (the default sort) | The piece's quality |
| Room | How many rooms the pieces are in | The room's role label, or outdoors |
| Beauty, Value | Totals | The piece's own |
| Marked | How many are marked; the tooltip gives the count for each target | Its target, or "Any improvement" |
| Improve... | A menu: "Any improvement" and each quality, each with how many pieces it would mark. "view only" for art | The same for one piece |
| Cancel | Unmarks the kind | Unmarks the piece |

With a group open, its pieces sort by the sort column's own value where it has one (quality, beauty, value), otherwise by thing ID.

**Toolbar:** Art; Below (only kinds with a piece below a quality); **Improve all...** and **Cancel all**, for every group the search shows; open all and close all; search (kind, material or a piece's room). Open groups are remembered while the game runs, not saved.

**Cost:** the survey walks only the colonist buildings list, only while the tab is open. That's when it opens, when the map changes, after a button, and at most once a second of real time. Only rows in view are drawn, since open groups in a big colony can make thousands of rows.

**Why a copy of Nature Tab's table, not shared code:** `shared/` compiles into each mod. Nature Tab's scenarios name `TablePage<FloraRow>` and `Column<FloraRow>`, so a shared table would have to be public. BridgeTools references every mod, so it would then see two public `Ordo.Column<T>` types and fail to compile wherever one is named.

## Testing

**Profiles:**
- `improvetab`: Harmony, Core, RimBridgeServer, Simple Improve and the mod.
- `improvetab-headless`: the same, headless.

**Suites** (`tools/BridgeTools/Scenarios/ImproveTabScenarios.cs`): `setup` (the button), `survey` (groups by kind and material, art view only, the Below filter), `mark` (marking to a target, never-selected things having the comp once, retargeting, cancelling; any improvement skipping legendary). They use silver and gold dining chairs and sculptures, which the test map has none of.

**Results:**
- 2026-12-06, `improvetab-headless`: 6/6 passed, no errors in the log.
- 2026-12-06, `improvetab` (windowed), staged with `ordo/stage_improvetab`: checked by eye. Groups and their quality counts, opening a group, room names, "view only" art, and the Improve menu's counts for each target (any improvement and excellent take 2 of a normal, good and legendary set; good takes 1). Choosing a target marks the pieces and shows Simple Improve's skill warning. No errors in the log. Not seen: the hover highlight, since on the 33x33 test map the window covers every cell.
- Look at it with `ordo/stage_improvetab` in the windowed profile: a roofed bedroom and furniture outside it, two steel chairs marked, and the tab open. Don't save afterwards.

## History

- 2026-12-06: first version.
- 2026-12-26: `mark_to_a_target_and_cancel` no longer expects a never-selected chair to lack Simple Improve's comp, since Simple Improve now declares it on the defs. No change to the mod's behaviour.
- 2026-12-24: with MultiFloors (optional), the "nobody can improve to this quality" warning counts the colonists of every level of the stack, since MultiFloors sends them between levels to work (`src/MultiFloorsLevels.cs`). Not yet tested in game.

## Open questions

- **MultiFloors:** only the current map is listed. Furniture on other levels would need each level's map surveyed, as Tweaks does for other features.
- **Tab Groups:** `Ordo_Improve` isn't in any of Tab Groups' default groups.
- **Improving art:** would need a job of its own (an artist working the piece again), since Simple Improve can't do it.
