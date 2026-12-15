# Outfit Planner

`Ordo.OutfitPlanner`. A window for planning outfits: named sets of apparel that can all be worn together, belt items (packs, shield belts, utility slots) included. The outfit becomes production bills, either added straight to a bench or exported to Dubs Mint Menus' Clones tab to paste from a bill menu, and the planner shows where those bills stand.

This README is for working on the mod. For building, deploying and testing, load the repo's `rimworld-mod-dev` skill.

## What it does

- **Outfits** (left): new, copy, rename (names kept unique), delete (asks about an exported clone), and copy or paste as a line of text.
- **Catalog** (middle): every apparel a human can wear that a bench makes. Search; sort by name, sharp, blunt or heat armor, cold or heat insulation, work or market value; show unresearched; hide what clashes; filter by a grid cell. Clashing pieces are dimmed, and picking one swaps it in. One-gender apparel is marked.
- **Outfit** (right):
  - A header with adults or children (Biotech) and "Check for" a royal title or Ideology role, whose apparel requirements the footer then checks.
  - A grid of body part groups by layer, with the average sharp, blunt and heat damage the outfit stops on each group. Its corner ("Coverage") folds it away, remembered; when it would leave the item list fewer than three rows, its rows scroll under a fixed header row.
  - Two-line item rows. The top line holds the piece and, on the right, its bills on this map ("6/(11+1)", as the bill tab shows it; suspended or paused) or "No bill · N in the colony". The bottom line holds material, bench, repeat mode, X, details (minimum quality, the hit points from which pieces count, whether worn pieces count, with "use for every item"), and remove.
  - Undo for the last pick, swap or removal.
  - The footer: the comfortable temperature range and equipped offsets; one set's cost and work, and how many sets the stock covers for the adults or children it's for; warnings for items left out, mixed genders and unmet requirements; with Ideology, what the player's ideoligions dislike about it (clothing and human leather precepts) and the apparel they desire, ticked when the outfit has it. It is as tall as its text, up to 30% of the column, then scrolls.
  - Buttons: export to Mint clones, add bills to a bench, update bills (set the bills on this map to match, and delete those of items taken out).
- **Buttons to open it:** the bottom bar ("outfit planner"), Mint's bill menu (after the bench search), and every bench's bill tab, vanilla or Nice Bill Tab (top right).

## Dependencies

- **Hard:** Harmony, for the buttons and the def hot reload hook.
- **Optional:**
  - [Dubs Mint Menus](https://steamcommunity.com/sharedfiles/filedetails/?id=1446523594) (`Dubwise.DubsMintMenus`, 1.7 folder). Closed source; read it by decompiling `1.7/Assemblies/DubsMintMenus.dll`. Compiled against with a `WorkshopReference`, touched only from `[MethodImpl(NoInlining)]` methods in `src/MintMenus.cs` behind `MintMenus.Active`, and through loops rather than lambdas, so no static delegate field names its types.
  - [Everybody Gets One - Continued](https://steamcommunity.com/sharedfiles/filedetails/?id=3530806680) (`Memegoddess.EverybodyGetsOne`). Not compiled against: its repeat modes are plain `BillRepeatModeDef`s, listed with the others, and it keeps their X in the bill's `targetCount`. It counts worn apparel only when the bill's "count equipped" is on, which planner bills set. It needs TD Find Lib (`Memegoddess.TDFindLib`), or it logs a type load error at startup.

## Compatibility with the user's mod list

Checked 2026-12-15 against the mods in the user's list that touch bills, benches or apparel, by decompiling them:

| Mod | What it does here | Result |
|---|---|---|
| Better Workbench Management, 1.7 Waylith (3819555998) | Postfixes `BillUtility.MakeNewBill` (drop-on-floor default, the selected bench's restriction), `Bill_Production.Clone` and `ExposeData` (its extra data, kept per bill object, not per load ID) | Fine: planner bills are made through `MakeNewBill`, so they get its defaults like any new bill, and Mint's template clones carry its data. Scenarios pass with it loaded |
| Default Ingredient Radius (2909706985) | Postfixes `MakeNewBill` | Fine, the same way |
| Everybody Gets One (3530806680) | Repeat modes `TD_PersonCount`, `TD_XPerPerson`, `TD_WithSurplusIng`, and colonist and slave variants; X in `targetCount` | Listed with every other mode; the three "one per ... (+ X)" modes start at X = 0 |
| Nice Bill Tab + Expansion (3520130671, 3721023311) | Replace the bench bill tab; the Expansion draws Dubs Mint Menus' Clones tab inside it (`DubsMintMenusBillClones`). This tab is the "bill menu" of the user's first screenshot | Fine: an exported outfit can be pasted from a bench's own bill tab, and the planner's button shows there, between its search box and its settings icon |
| Animal Apparel: Framework and its armor packs (3513825850 and others) | Apparel for animals, made at benches, tagged `AnimalApparel`/`AnimalOnly`, covering animal body part groups | Left out of the catalog: only apparel that covers part of the human body and isn't tagged `AnimalOnly` or for named races (`defName...` tags) is listed |
| Layered Apparel (3632480044) | Cosmetic layering and rendering; doesn't touch `CanWearTogether` | No effect |
| Mechanitors can wear hats too (3527369806) | XML only | Its changes show through the defs |
| VAE Accessories, Medieval Tailor, VFE Production, Progression: Production, More Gravship Workbenches, Workbench Shelf | More apparel, benches and recipes | Listed like vanilla's. A recipe shared by several benches shows its first bench "+N", with all of them in the tooltip |

## How it works

| File | What it does |
|---|---|
| `src/Outfit.cs` | `Outfit` (name, adults or children, the requirement to check for, the recipes it last put on benches, items) and `OutfitItem` (apparel, recipe, material, repeat mode, count, minimum quality, minimum hit points to count, count worn). Defs are stored by defName: settings load before defs, and a def from a removed mod shouldn't lose the rest of the outfit. `OutfitItem.Problem` says why an item can't be used (apparel gone, wrong age, no recipe); such items are kept and shown, but left out of `WearableItems` (grid, clashes, protection) and `UsableItems` (bills, totals, export) |
| `src/OutfitPlannerMod.cs` | The settings, which hold the outfits and the catalog's toggles and sort, so every game shares them. No settings page. `MainButtonWorker_OutfitPlanner` toggles the window |
| `src/OutfitPlannerStartup.cs` | Resets the catalog after a def hot reload; the button in a bench's bill tab (a postfix on `ITab_Bills.FillTab`, 100 from the tab's right edge, clear of vanilla's paste and Nice Bill Tab's icons and search; it can cover Nice Bill Tab's dev mode button); the shared button icon, the T-shirt's |
| `src/ApparelCatalog.cs` | Every apparel a human can wear that some recipe with a bench makes, built once. The clash rule is vanilla's `ApparelUtility.CanWearTogether` on the Human body. The grid's cells use `ApparelProperties.GetInterferingBodyPartGroups`, the same groups the clash rule compares; its rows are only groups some apparel names. `CatalogSorting` sorts by a stat at the default material, and labels one-gender apparel |
| `src/OutfitBills.cs` | `Apply` sets a bill to match an item, for new bills and for updating ones on benches: repeat mode, X (`repeatCount` for "do X times", else `targetCount`), `includeEquipped` (vanilla's default is off, so "one per person" would make a spare for everyone dressed), `hpRange` from the item's minimum (default 50%, below which colonists mind tattered apparel), `qualityRange` from its minimum quality, and with a material chosen the material ingredient narrowed (fixed extras such as steel kept) and `limitToAllowedStuff`, so other materials don't count. `PlanUpdate`/`Update` set the bills for the outfit's recipes on the map's benches and delete those of recipes it put on benches before that neither it nor another outfit still has |
| `src/OutfitStatus.cs` | The map's bills by recipe, the colony's pieces (stored and unforbidden, plus worn by free colonists) and its adults and children, rebuilt at most once a second. A recipe's bill line is the first bill's `RepeatInfoText` (caught when a mode has none), with the bill count and suspended or paused |
| `src/OutfitProtection.cs` | Average damage stopped on a body part group: each covering piece, at its material and minimum quality, lets through 1 - min(a/2, 1) - (min(a, 1) - min(a/2, 1)) / 2 of a hit, as the game's armor roll deflects below half the armor and halves below it; layers multiply. Penetration and sharp turning blunt are left out |
| `src/OutfitRequirements.cs` | Royal titles with required apparel and the player's ideoligions' roles with apparel requirements, by key ("title:", "role:"), checked like `ApparelRequirement.IsMet` over the outfit's apparel defs |
| `src/OutfitIdeology.cs` | The player's ideoligions' clothing (nudity) and human leather precepts, checked by reimplementing each thought worker's condition (and its `_Social` twin's, which is the same) over the outfit's apparel defs, matched by worker class name; a precept with another worker isn't checked. Gendered thoughts apply to an outfit for that gender or either (one-gender pieces decide it). Human leather counts only for a chosen material. Vanilla's "covered face" counts anything over the upper head, hats included, and so does this. Desired apparel (`Precept_Apparel`) by target gender |
| `src/OutfitSharing.cs` | Outfits as one line of text, `OutfitPlanner1:` then fields separated by `|`, `;` and `,`; unknown apparel skipped on paste |
| `src/MintMenus.cs` | Export: a `DubsMintMenus.FBenchTemplate` named after the outfit, replacing one of the same name. Its `BenchDef` (the icon, and Mint skips templates whose def is missing) is the bench that makes the most items. Its bills get load IDs below -1,000,000 and below any already in Mint's templates. Renaming an outfit renames its template. The button in Mint's bill menu: a prefix on `DubGUI.InputField` for the `"BenchSearch"` field narrows it and draws the button in the gap |
| `src/Dialog_OutfitPlanner.cs`, `.Catalog.cs`, `.Outfit.cs` | The window, in three parts: outfits, sharing and undo; the catalog with its caches (rebuilt at most once a second, or when the outfit's items change) and lazy tooltips; the outfit's header, grid, item rows, footer and buttons. Saves a second after anything changes, by comparing `OutfitPlannerSettings.Fingerprint`, so quitting with the window open loses nothing |
| `src/Dialog_OutfitItem.cs` | An item's details: minimum quality, hit points to count, count worn, and giving every item the same |

The window is a `Window`, not a main tab, so it opens over Mint's bill menu or a bench's bill tab without closing them.

### Def hot reload

Two things break after one, both handled: `BodyDefOf.Human` still points at the old body def, whose parts belong to the old body part groups, so the body is looked up by name; and implied recipes come back with their product listed twice, so `RecipeDef.ProducedThingDef` (which wants exactly one product) is null, and `ApparelCatalog.Produces` is used instead. The scenarios look defs up by name for the same reason, so they can be run again after a reload.

## Testing

- Profiles: `outfitplanner` and `outfitplanner-headless` (Harmony, Core, Biotech, RimBridgeServer, Dubs Mint Menus, TD Find Lib, Everybody Gets One, Outfit Planner); `outfitplanner-billmods` and its headless twin add Better Workbench Management, Nice Bill Tab and Nice Bill Tab - Expansion. `outfitplanner-dlc` and its headless twin add Royalty and Ideology.
- Scenarios: `tools/BridgeTools/Scenarios/OutfitPlannerScenarios.cs`, suites `setup`, `catalog`, `bills` (bills, counting, updating, status), `plan` (protection, requirements, ideoligion, sharing, sorting) and `mint`. They never add to the mod's settings. The Mint scenario removes the templates it exports (`OutfitPlannerTools.cs`). The material scenario uses a made-up recipe (`OutfitBills.Make(item, recipe)`), as no vanilla stuffed apparel has a stuff extra; the requirement scenario a made-up `ApparelRequirement` (and a real title with Royalty), and the ideoligion scenario (Ideology only) ideoligions of its own, made with `IdeoGenerator.MakeIdeo` and never added to the world.
- The window is checked by eye in a windowed profile. With the bridge, `click_ui_point` on its buttons can miss; `get_ui_layout` then `click_ui_target` works, and float menus are answered with `execute_context_menu_option`.

## Test results

2026-12-15, layout and Ideology batch: 19/19 scenarios pass in `outfitplanner-dlc-headless` (Royalty and Ideology), the Royalty title check in `plan_requirements` included; no errors logged. By eye in `outfitplanner-dlc` at 1280x720 (window 1180x700): with three items the footer takes its three lines and the item list has room for about six rows; "Coverage" folds the grid to its header row and back; the save's own ideoligion shows "Collective Family desires: Broadwrap", and "Check for" appears, as it has roles. The grid's scrolling wasn't seen: vanilla's eight body part groups fit. After the review fixes, by eye again, with two colonists and 75 cloth: the header's buttons follow the name, clear of the learning helper; "Coverage" is a button; empty rows show a dash; bench names show whole ("Electric tailor bench +1"); "No bill · 2 in the colony" in grey; "Slave suppression offset -5% (slaves)"; "stock makes 0 of 2 sets" in gold. 19/19 still pass. The test save has no ideoligion of its own, so each load generates a random one for the player. Vanilla's "face uncovered" and "covering anything but hair or face" precepts are commented out in Ideology's defs, so their conditions are only there for mods that bring them back.

2026-12-15: 18/18 scenarios pass in `outfitplanner-headless` and in `outfitplanner-billmods`; the first 11 also after `ordo/hot_reload_defs` (before the second batch of features). By eye, in `outfitplanner-billmods`: the shirt button in a hand tailoring bench's Nice Bill Tab opens the planner; the grid shows per-part protection (cloth: some sharp and heat, no blunt); items show "No bill · 0 in the colony", then after "Add bills to a bench" each shows its bill's "0/(0+0)"; the details window opens from "...". Before that: picking items fills the grid and dims clashing ones; exporting adds a Mint clone; switching to children keeps the adult items, marked as left out. Not yet tried in the user's full mod list, nor with Royalty or Ideology for the requirement check.

## History

- 2026-12-15: made. Started as a request to make Dubs Mint Menus' bill menu better at building non-overlapping sets of equipment; done instead as a separate planner that exports into it.
- 2026-12-15: code review fixes: unique load IDs for exported bills; a chosen material no longer disallows a recipe's fixed extras; the catalog resets after a def hot reload (and survives one); outfit names stay unique, and renaming or deleting an outfit takes its Mint template along; switching adults and children keeps the items that don't fit; items without a recipe are marked, not exported silently; clashes, grid axes and tooltips cached or built lazily. Compatibility check against the user's mod list: animal apparel left out, Everybody Gets One's colonist and slave modes start at 0, shared recipes show all their benches.
- 2026-12-15: second batch, from a review of missing features. Bills count worn pieces, from a hit point minimum, of the chosen material only, at a minimum quality. Item rows show their bills' status or the colony's count; update bills; how many sets the stock covers. Per-part protection in the grid, comfortable temperature range, catalog sorting. One-gender marks and warning, royal title and role requirement check, undo, text sharing, and a button in every bench's bill tab. The window split into three files.
- 2026-12-15: the right column lays out by space: the footer sizes to its text, the grid folds or scrolls to keep three item rows. An Ideology check needing no role picked: clothing and human leather precepts, desired apparel. Review fixes: header buttons after the name (the learning helper covered them at the right edge), "Coverage" as a button, a dash for unprotected rows, bench labels taking the row's spare width and dropping their last word before "...", "No bill" in grey, slave suppression marked "(slaves)", "Nothing" spelled the same in the header and its menu.

## Open questions

- Outfits aren't tied to vanilla apparel policies yet, so nothing makes the right colonists wear them, and "one per person" counts every colonist rather than those meant to wear the outfit.
- Ideology checks only what thoughts the outfit itself causes: not role apparel worn by others, not the "desired apparel" clashing with role apparel (the ideoligion screen already warns of that), and not mood from apparel quality or tattered pieces.
