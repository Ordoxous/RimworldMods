# TabThings

Shows "Tab Things" in game, package ID `Ordo.TabThings`. One **Survey** main tab, in the Animals button's place, for what's on the map. Two earlier mods, each with a page of its own here:

- [Nature](docs/Nature.md), was Nature Tab (`Ordo.NatureTab`): the Plants, Minerals, Animals and Wildlife pages.
- [Improve](docs/Improve.md), was Improve Tab (`Ordo.ImproveTab`): the Improve page, there only with Simple Improve.

The pages were the two mods' READMEs. Test results and history in them from before 2027-01-01 are about those mods.

## Dependencies

- **Hard:** none, and no Harmony.
- **Optional:** Simple Improve (`Zei33.SimpleImprove`) for the Improve page, and MultiFloors.

## How it fits together

| Part | Where |
|---|---|
| The window: pages, search, areas and distances | `src/MainTabWindow_Nature.cs` |
| What a page is (`IResourcePage`), and a page that is a table of rows | `src/TablePage.cs` |
| A table whose rows open to show their items, used by Improve | `src/GroupedPage.cs` |
| A page that hosts a pawn table tab | `src/PawnTablePage.cs` |
| The Plants and Minerals pages | `src/Nature` |
| The Improve page | `src/Improve` |

- **One table.** Improve Tab had a copy of Nature Tab's, as the two mods' public table types would have clashed in BridgeTools. `GroupedPage` is now a `TablePage`.
- **The Improve page exists only with Simple Improve** (`MainTabWindow_Nature.MakePages`). Only `SimpleImproveAdapter` names its types.
- **Old names are kept:** the namespaces `Ordo.NatureTab` and `Ordo.ImproveTab`, both game components, as saves name them, and the button's defName `Ordo_Nature`, as Tab Groups' settings do. The button's label is now "survey", as furniture isn't nature. `Ordo_Improve` is gone.
- Both old mods are marked incompatible in `About.xml`.

## Testing

`pwsh -NoProfile -File tools/test_matrix.ps1 -Mod TabThings -Windowed` runs everything. Scenarios are in `TabThingsNatureScenarios.cs` and `TabThingsImproveScenarios.cs`; the latter's names start with `improve_`. The `naturetab` profiles have no Simple Improve, `improvetab` does. `ordo/stage_improvetab` furnishes the map and opens the Improve page.

**Results, 2027-01-01:** all 42 scenarios pass.

## History

- **2027-01-01:** made from the two mods.
