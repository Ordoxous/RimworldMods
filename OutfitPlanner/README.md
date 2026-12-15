# Outfit Planner

`Ordo.OutfitPlanner`. A window for planning outfits: named sets of apparel that can all be worn together, belt items (packs, shield belts, utility slots) included. The outfit becomes production bills, either added straight to a bench or exported to Dubs Mint Menus' Clones tab to paste from its bill menu.

This README is for working on the mod. For building, deploying and testing, load the repo's `rimworld-mod-dev` skill.

## Dependencies

- **Hard:** Harmony, for the button in Mint's bill menu and the def hot reload hook.
- **Optional:**
  - [Dubs Mint Menus](https://steamcommunity.com/sharedfiles/filedetails/?id=1446523594) (`Dubwise.DubsMintMenus`, 1.7 folder). Closed source; read it by decompiling `1.7/Assemblies/DubsMintMenus.dll`. Compiled against with a `WorkshopReference`, touched only from `[MethodImpl(NoInlining)]` methods in `src/MintMenus.cs` behind `MintMenus.Active`, and through loops rather than lambdas, so no static delegate field names its types.
  - [Everybody Gets One - Continued](https://steamcommunity.com/sharedfiles/filedetails/?id=3530806680) (`Memegoddess.EverybodyGetsOne`). Not compiled against: its repeat modes are plain `BillRepeatModeDef`s, listed with the others, and it keeps their X in the bill's `targetCount`. It needs TD Find Lib (`Memegoddess.TDFindLib`), or it logs a type load error at startup.

## Compatibility with the user's mod list

Checked 2026-12-15 against the mods in the user's list that touch bills, benches or apparel, by decompiling them:

| Mod | What it does here | Result |
|---|---|---|
| Better Workbench Management, 1.7 Waylith (3819555998) | Postfixes `BillUtility.MakeNewBill` (drop-on-floor default, the selected bench's restriction), `Bill_Production.Clone` and `ExposeData` (its extra data, kept per bill object, not per load ID) | Fine: planner bills are made through `MakeNewBill`, so they get its defaults like any new bill, and Mint's template clones carry its data |
| Default Ingredient Radius (2909706985) | Postfixes `MakeNewBill` | Fine, the same way |
| Everybody Gets One (3530806680) | Repeat modes `TD_PersonCount`, `TD_XPerPerson`, `TD_WithSurplusIng`, and colonist and slave variants; X in `targetCount` | Listed with every other mode; the three "one per ... (+ X)" modes start at X = 0 |
| Nice Bill Tab + Expansion (3520130671, 3721023311) | Replace the bench bill tab; the Expansion draws Dubs Mint Menus' Clones tab inside it (`DubsMintMenusBillClones`) | Fine, and an exported outfit can be pasted from a bench's own bill tab too |
| Animal Apparel: Framework and its armor packs (3513825850 and others) | Apparel for animals, made at benches, tagged `AnimalApparel`/`AnimalOnly`, covering animal body part groups | Left out of the catalog: only apparel that covers part of the human body and isn't tagged `AnimalOnly` or for named races (`defName...` tags) is listed |
| Layered Apparel (3632480044) | Cosmetic layering and rendering; doesn't touch `CanWearTogether` | No effect |
| Mechanitors can wear hats too (3527369806) | XML only | Its changes show through the defs |
| VAE Accessories, Medieval Tailor, VFE Production, Progression: Production, More Gravship Workbenches, Workbench Shelf | More apparel, benches and recipes | Listed like vanilla's. A recipe shared by several benches shows its first bench "+N", with all of them in the tooltip |

## How it works

| File | What it does |
|---|---|
| `src/Outfit.cs` | `Outfit` (name, adults or children, items) and `OutfitItem` (apparel, recipe, material, repeat mode, count). Defs are stored by defName: settings load before defs, and a def from a removed mod shouldn't lose the rest of the outfit. `OutfitItem.Problem` says why an item can't be used (apparel gone, wrong age, no recipe); such items are kept and shown, but left out of `WearableItems` (grid, clashes) and `UsableItems` (bills, totals, export) |
| `src/OutfitPlannerMod.cs` | The settings, which hold the outfits, so every game shares them. No settings page. `MainButtonWorker_OutfitPlanner` toggles the window |
| `src/OutfitPlannerStartup.cs` | Resets the catalog after a def hot reload |
| `src/ApparelCatalog.cs` | Every apparel a human can wear that some recipe with a bench makes, built once. The clash rule is vanilla's `ApparelUtility.CanWearTogether` on the Human body. The grid's cells use `ApparelProperties.GetInterferingBodyPartGroups`, the same groups the clash rule compares. Its rows are only groups some apparel names, as interfering groups also bring in LeftHand, MiddleFingers and the like |
| `src/OutfitBills.cs` | A `Bill_Production` per item: repeat mode, X in `repeatCount` for "do X times" and `targetCount` for every other mode. With a material chosen, the other defs of the ingredient the material comes from are disallowed; fixed extras keep theirs, even a stuff such as steel. Adding to a bench skips recipes it already has a bill for |
| `src/MintMenus.cs` | Export: a `DubsMintMenus.FBenchTemplate` named after the outfit, replacing one of the same name, saved with Mint's settings. Its `BenchDef` (the icon, and Mint skips templates whose def is missing) is the bench that makes the most items. Its bills get load IDs below -1,000,000 and below any already in Mint's templates; Mint's own are small (-11, -21). Renaming an outfit renames its template; deleting it asks whether to delete the template too. The button: a prefix on `DubGUI.InputField` for the `"BenchSearch"` field narrows it by the button's width and draws the button in the gap |
| `src/Dialog_OutfitPlanner.cs` | The window. Outfits on the left (names kept unique, as the Mint template is found by name); the catalog in the middle, with a search box, the Unresearched and Hide clashing toggles, and a filter set by clicking a grid cell; the outfit on the right: the grid, item rows (material, bench when more than one recipe makes it, repeat mode, count), totals (insulation and equipped offsets add up; armor is per part, so it's in each item's tooltip; the cost and work of one set) and the two export buttons. Picking an item that clashes replaces what it clashes with. The clash map and the grid's axes are cached with the catalog (rebuilt at most once a second, or when the outfit's items change), and tooltips are built only when hovered. Saves a second after anything changes, by comparing `OutfitPlannerSettings.Fingerprint`, so quitting with the window open loses nothing |

The window is a `Window`, not a main tab, so it opens over Mint's bill menu without closing it.

### Def hot reload

Two things break after one, both handled: `BodyDefOf.Human` still points at the old body def, whose parts belong to the old body part groups, so the body is looked up by name; and implied recipes come back with their product listed twice, so `RecipeDef.ProducedThingDef` (which wants exactly one product) is null, and `ApparelCatalog.Produces` is used instead. The scenarios look defs up by name for the same reason, so they can be run again after a reload.

## Testing

- Profiles: `outfitplanner` and `outfitplanner-headless` (Harmony, Core, Biotech, RimBridgeServer, Dubs Mint Menus, TD Find Lib, Everybody Gets One, Outfit Planner).
- Scenarios: `tools/BridgeTools/Scenarios/OutfitPlannerScenarios.cs`, suites `setup`, `catalog`, `bills` and `mint`. They never add to the mod's settings. The Mint scenario removes the templates it exports (`OutfitPlannerTools.cs`). The material scenario uses a made-up recipe (`OutfitBills.Make(item, recipe)`), as no vanilla stuffed apparel has a stuff extra.
- The window is checked by eye in the windowed profile: open Mint's bill menu (main tab `MintBillMenu`), click the box button after the bench search, pick items, export, and look in the Clones tab.

## Test results

2026-12-15, `outfitplanner`: 11/11 scenarios pass, and again after `ordo/hot_reload_defs`. By eye: the Mint button opens the planner; picking a T-shirt, pants, duster and cowboy hat fills the grid and dims the bowler hat, button-down shirt, parka and other clashing items; exporting adds an "Outfit" clone with the three bills under the electric tailoring bench's icon; switching the outfit to children keeps the three adult items, each marked as left out, with the footer counting them. Not yet tried in the user's full mod list.

## History

- 2026-12-15: made. Started as a request to make Dubs Mint Menus' bill menu better at building non-overlapping sets of equipment; done instead as a separate planner that exports into it.
- 2026-12-15: code review fixes: unique load IDs for exported bills; a chosen material no longer disallows a recipe's fixed extras; the catalog resets after a def hot reload (and survives one); outfit names stay unique, and renaming or deleting an outfit takes its Mint template along; switching adults and children keeps the items that don't fit; items without a recipe are marked, not exported silently; clashes, grid axes and tooltips cached or built lazily. Compatibility check against the user's mod list: animal apparel left out, Everybody Gets One's colonist and slave modes start at 0, shared recipes show all their benches.

## Open questions

- The grid's rows and columns come from everything craftable, so a big mod list could make it tall; it isn't scrolled.
- Apparel limited to one gender is listed without a mark.
- Nice Bill Tab replaces the bench bill tab; the planner has no button there, only in Mint's bill menu and the bottom bar.
