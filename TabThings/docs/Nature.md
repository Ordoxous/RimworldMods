# Nature

Four pages of [Tab Things](../README.md)' Survey tab, and the mod Nature Tab (`Ordo.NatureTab`) until 2027-01-01, when the tab was called Nature:
- **Plants:** the harvestable wild plants on the current map, such as berry bushes, wild healroot, agave and, if you turn it on, trees.
- **Minerals:** the visible ore, such as steel, gold, plasteel, jade, uranium and compacted machinery.
- **Animals:** the Animals tab, moved in: the game's, or a mod's replacement such as Animal Tab. Its button is hidden, and its hotkey (F4) opens this page.
- **Wildlife:** the Wildlife tab, moved in the same way. Its hotkey (F5) opens this page.

Plants and Minerals are tables with one row per kind.

The mod was called Flora Tab (`Ordo.FloraTab`) until 2026-11-21. Classes about plants keep "Flora" in their names (`FloraSurvey`, `FloraRow`, `FloraHighlight` and so on), because flora means plants.

## Dependencies

- **Hard:** none. It has no Harmony patches; hiding the Animals and Wildlife buttons is an XML patch.
- **DLCs:** none needed. With Ideology, marking trees gives vanilla's warning about tree-loving ideoligions once per click.

## How it works

| Part | Where |
|---|---|
| The main button: `Ordo_Nature`, order 40, the same as vanilla's Animals button, which it replaces | `mod/Defs/MainButtons.xml` |
| The Animals and Wildlife buttons: hidden (`buttonVisible`), and given `MainButtonWorker_NaturePage`, so each hotkey opens its page, switches to it, or closes the window if that page is showing | `mod/Patches/MovedTabs.xml`, `src/MainButtonWorker_NaturePage.cs` |
| The survey: one row per plant kind, with its counts, readiness, risk and distance | `src/Nature/FloraSurvey.cs` |
| The forecast: the map's next 7 days hour by hour, used for frost and days until ready | `src/Nature/MapForecast.cs` |
| Harvest and Cancel for a whole row | `src/Nature/FloraDesignations.cs` |
| The window: the page tabs, and the shared toolbar with area and distance dropdowns (Plants and Minerals only) and a search box. Each page adds its own toggles. It resizes to fit when a survey changes the page's size. | `src/MainTabWindow_Nature.cs` |
| The table both pages use: columns that each say how they sort and draw, the header, scrolling, hover and jump-to-next | `src/TablePage.cs` |
| The pages: their columns, toggles and row buttons | `src/Nature/PlantsPage.cs`, `src/Nature/MineralsPage.cs`, `src/PawnTablePage.cs` (Animals and Wildlife) |
| Minerals: the survey, Mine and Cancel, and the hover highlight | `src/Nature/MineralSurvey.cs`, `src/Nature/MineralDesignations.cs`, `src/Nature/MineralHighlight.cs` |
| Hover highlight: hovering a row outlines its plants on the map. Yellow is marked for harvest, red at risk, green ready and white growing. If none are on screen, an arrow at the screen edge points to the nearest ready one. | `src/Nature/FloraHighlight.cs` |

**What's listed:** plants in the map's `ThingRequestGroup.HarvestablePlant` lister group, meaning plants whose def has a harvest product. Stumps aren't listed. Plants in fog are never listed, even in god mode, which shows the fogged map.
- **Trees** are hidden by default. **Trees with extras** (also off by default) lists trees that give anything but wood logs (`FloraYields.GivesMoreThanWood`), such as a mod's fruit tree, even with Trees off. Both are saved with the game.
- **Cultivated plants** are hidden by default. "Cultivated" uses vanilla's `Plant.DeliberatelyCultivated()`: the plant is in a growing zone set to that plant, or on a building that supports plants.
- **Only ready** hides kinds with nothing ready now.
- **Hide yieldless** is on by default. It hides kinds that give nothing when harvested: no `harvestedThingDef` and no secondary output. Every vanilla plant in the group has a product, so this only affects modded plants with a harvest yield but no product.
- **Area** limits the list to plants in the home area or an allowed area. Plants and Minerals each keep their own area and Within distance. These, the Plants checkboxes above and each page's sort are saved with the game (`GameComponent_NatureTab`); a hosted window such as Numbers' keeps its own sort. The choice is kept by name, since each map has its own areas: on another map, such as after a gravship flight, it picks that map's home area or its area of the same name, and lists plants anywhere if there isn't one.
- **Within** limits the list to plants within N cells of the base, in a straight line. The base is the middle of the home area, or of the free colonists if there's no home area, or else the middle of the map. Hovering the button or one of its choices marks that middle on the map and draws the circle it reaches (`GenDraw.DrawCircleOutline`, which has no radius limit, unlike `DrawRadiusRing`).
- Harvest marks only the plants listed, so an area or distance limit also limits what it marks.

**Columns:**

| Column | What it shows |
|---|---|
| Yields | Everything harvesting gives (see below), as icons that open info cards, plus their names. Sorts by the first one's name. |
| Count, Ready | Plants listed, and how many are `HarvestableNow` |
| Next ready | How long until the soonest growing plant is ready, or "stalled" if none will grow. The tooltip adds how many are ready within about 10 days (vanilla's `HarvestableSoon`), how many aren't growing, and when the cold stops growth if that falls within the forecast. |
| Yield now | The deterministic part of `Plant.YieldNow()`: growth, health and the difficulty's crop yield factor, without the random rounding. With several yields it shows each amount, like `125 + 2`. It sorts by what all the yields are worth together (`BaseMarketValue`), so rows giving different things compare. |
| At risk | Plants dying now (`Plant.Dying`, or blighted), plants reaching old age within 7 days, and plants frost kills within 7 days. Sort by it to harvest these first. |
| Nearest | Straight-line cells from the base to the nearest plant of that kind |
| Marked | Plants designated for harvest |

**Several yields** (`src/Nature/FloraYields.cs`): vanilla plants give only `plant.harvestedThingDef`. Mods add more with Vanilla Expanded Framework's `VEF.Plants.DualCropExtension`, for example Alpha Biomes' techno tree, which also gives components. VEF's `Plant.PlantCollected` prefix gives `secondaryOutput`, or one of `randomSecondaryOutput` picked evenly when `randomOutput` is set, as `(int)(outPutAmount × Growth)`. It gives this only if the plant `CanYieldNow`, the harvester is humanlike or a mechanoid, and `Rand.Value` is under the harvester's `PlantHarvestYield`. The tab reads the extension by reflection and caches it per def, so it needs no VEF dependency. The estimate assumes a 100% harvester, and a random output counts at its share (1/n). This is untested in game, since the test profiles don't load VEF.

**Frost doesn't kill wild plants.** Plants that freeze go leafless (`Plant.CheckMakeLeafless`, below a threshold set for each plant, `LeaflessTemperatureThresh`), but only those with `dieIfLeafless` die. In vanilla those are crops, roses and daylilies, glowstool and bryolux. No vanilla wild plant has it: wild plants just stop growing in the cold, and old age is what kills them. A berry bush lives 6 grow-days × 8, so 48 days.

**The forecast** (`MapForecast`, recomputed once an in-game hour):
- **Temperature** is the world tile's for each hour (`TileTemperaturesComp.OutdoorTemperatureAt`, with its daily swing and variation). It adds the map's current offset, such as a cold snap, assumed to last the whole week.
- **Glow** is `GenCelestial.CelestialSunGlow` for the tile, in clear weather.
- **Resting** is `Plant.Resting`'s rule: no growth before 25% or after 80% of the local day.

**Days until ready** follows `Plant.TickLong`: growth per tick is `1 / (60000 × growDays) × GrowthRate` while the plant isn't resting.
- **Outdoors**, the light and temperature factors are summed hour by hour into a growth curve for each plant kind. The plant's own fertility, noxious haze and drought factors multiply it, and a binary search finds the hour it reaches `harvestMinGrowth`. Past 7 days it extrapolates at the week's average.
- **Indoors or under a roof**, the light is steady, so it uses today's `GrowthRate` for the hours that aren't resting.
- **What it leaves out:** weather dimming the sun, and artificial light outdoors. The growth scenario saw a real day come in 9% under the forecast in clear weather.

**Row actions:**
- **Click the plant name** to jump to and select the next plant of that kind. At-risk plants come first, then ready ones, then the order goes by position.
- **Click a product's icon** to open its info card. Clicking the names opens the first product's card.
- **Harvest** checks every listed plant with vanilla's `CanDesignateThing`, using `Designator_PlantsHarvest`, or `Designator_PlantsHarvestWood` for trees. It then designates the plant the way `Designator_Plants.DesignateThing` does: an existing cut designation becomes a harvest designation. It skips the wood designator's per-tree messages. The button is enabled when the designator would take at least one listed plant, and left out for a kind the game never lets be harvested: a tree whose `CompPlantPreventCutting` forbids cutting (the anima tree), or a plant whose harvest tag isn't `Standard`.
- **Cancel** removes the row's harvest designations.

**Cost, and why it doesn't use TD Find Lib or Ctrl-F:**
- **No faster with a dependency:** TD Find Lib's search (`QuerySearch.Get`) also starts from `listerThings.ThingsInGroup(ThingRequestGroup.Plant)` and filters each thing. It keeps no index of its own, so depending on it would make nothing faster.
- **The lister does the work:** the game keeps the `HarvestablePlant` group up to date as plants spawn and despawn, so a survey walks only that group.
- **Only while open:** the survey runs only while the tab is open. That's when it opens, when the map changes, after a button press, and at most once a second of real time.
- **The forecast is shared:** it costs 168 samples an hour, and each plant kind's growth curve is built once per forecast.

## Minerals page

**What's listed:** cells of every def with `building.isResourceRock` and a `mineableThing`. That's vanilla's steel, silver, gold, uranium, plasteel, jade and compacted machinery, Odyssey's obsidian, and any modded ore that sets the flag. Plain stone (granite, marble and the rest) isn't listed. Fogged cells are never listed, even in god mode, so ore inside unexplored rock shows up only once it's uncovered. Area and Within limit it just as on Plants.

**Cost:** there's no lister group for mineables, but `listerThings.ThingsOfDef` indexes by def. So a survey walks only the ore kinds' own cells, never the map's ordinary rock.

**Columns:** every column with data sorts.

| Column | What it shows |
|---|---|
| Mineral, Yields | The rock and what mining it gives. Click the rock to jump to its next vein, nearest the base first. Click the product for its info card. |
| Cells | Visible cells |
| Veins | Groups of cardinally touching cells, the way vein mining spreads |
| Yield | `Mineable.TrySpawnYield` without its randomness: at least 1 of `EffectiveMineableYield` (difficulty's mine yield factor), times `mineableDropChance`. Wasteable yields scale with `yieldPct`, which mining damage adds to as HitPoints / MaxHitPoints × the miner's MiningYield. So the estimate assumes a 100% miner, and a part-mined cell counts what it has banked plus what's left. |
| Value | Yield × the product's `BaseMarketValue`. This is the default sort. |
| Overhead | Cells under thick (overhead mountain) roof. That roof collapses if it ends up more than 6 cells from a support. |
| Nearest, Marked | As on Plants. Marked counts both Mine and Mine vein designations. |

**Row actions:**
- **Mine** checks each listed cell with vanilla's `Designator_Mine.CanDesignateThing`, then adds a Mine designation and removes any smoothing designation, as `DesignateSingleCell` does. It skips that method's ideoligion warning for each cell and gives it once per click instead. It also skips its god-mode instant mining. Cells already marked, including for vein mining, are left alone.
- **Mine vein** marks the nearest vein that vanilla's `Designator_MineVein` would still take (its cell nearest the base has no Mine vein designation), with vanilla's `FloodFillDesignations`: every visible touching cell of the kind, whatever the area or distance, and Mine designations in it become Mine vein ones. Vanilla's `JobDriver_Mine` floods again from each vein cell it mines, so cells uncovered later are marked too. Press again for the next vein. The button is left out for kinds without `veinMineable`.
- **Cancel** removes both Mine and Mine vein designations from the row's cells.
- **The hover highlight** outlines marked cells in yellow, overhead cells in orange and the rest in white. If none are on screen, an arrow points to the vein nearest the base.

## Animals and Wildlife pages

Both are a `PawnTablePage`, which takes over one main button: `AnimalsPage` for `Animals` and `PawnTableDefOf.Animals`, `WildlifePage` for `Wildlife` and `PawnTableDefOf.Wildlife`. The Wildlife page lists what `MainTabWindow_Wildlife` lists: spawned, unfogged wild animals and wild men, not in a prison cell. Animal Tab doesn't replace the Wildlife window, only adds a Handler column to its table, so Wildlife draws the vanilla table with that column.

**Two modes:**
- **Hosting a mod's window:** when the `Animals` button's `tabWindowClass` is a `MainTabWindow_PawnTable` other than vanilla's, as with Animal Tab (`Fluffy.AnimalTab`, `AnimalTab.MainTabWindow_Animals`), the page draws that window's `DoWindowContents` in its own rect, so its filter bar and buttons come along. It uses the button def's own `TabWindow` instance, because Animal Tab's filters reach the window through its static `Instance`, which its constructor sets. The page makes the window's table as its `PostOpen` would (`CreateTable`, via the publicized assembly), then fits each table the window makes (`SetMinMaxSize`) below the tabs and toolbar and wraps its `pawnsGetter` with the search. Animal Tab makes a new table whenever its filter bar opens or closes, so the page checks for a new table each time it uses it. The window resizes every frame, to follow the filter bar. Each time its page is shown, by opening the tab on it or switching to it, the page calls the window's `PostOpen`, as the game does when the window's own tab opens. Numbers (`Mehni.Numbers`) replaces the Wildlife window with `MainTabWindow_NumbersWildLife` when a game loads (on by default), and the Animals one with `MainTabWindow_NumbersAnimals` if its "cooler than the Animal tab" setting is on. Those windows pick their table def in `PostOpen` and show Numbers' colonist table until then. Their pawn filter is static and shared by all of Numbers' windows, so it has to be set again on every switch between the two pages. Since the class can change after startup, the page looks the window up again whenever the button's `tabWindowClass` changes, and never hosts a vanilla window the game made before the change. Numbers draws its buttons from (0, 0) rather than from the rect it's given, so the page draws a hosted window inside a `GUI.BeginGroup` at the page's rect.
- **Vanilla:** otherwise it draws the vanilla `PawnTable` for `PawnTableDefOf.Animals`, made just as `MainTabWindow_PawnTable` makes it, over `mapPawns.ColonyAnimals`. Columns that other mods add to that table def show up here too. In this mode the Manage auto-slaughter button sits in the toolbar; a hosted window draws its own. Area and Within don't apply in either mode.

- **Search** filters by the animal's name, its gendered kind label ("hen") or its race ("chicken").
- **Refresh:** vanilla refreshes the table only when `MainTabWindowUtility.NotifyAllPawnTables_PawnsChanged` finds a `MainTabWindow_PawnTable`, and this window isn't one. So the page marks the table dirty on each 1-second survey instead.
- **Size:** the table is made with the screen size minus the window's tabs, toolbar and margins as its limit, and made again when the screen size changes.
- **Mods that patch vanilla's `MainTabWindow_Animals`** won't reach the vanilla mode, since it doesn't use that window. A replacement window that isn't a `MainTabWindow_PawnTable` isn't hosted, and the vanilla table shows instead. Mods that open the Animals tab through `MainButtonDefOf.Animals` get the Animals page, through the worker.

## Testing

**Profiles:**
- `naturetab`: Harmony, Core, RimBridgeServer and the mod.
- `naturetab-headless`: the same with no window.
- `naturetab-animaltab` and `naturetab-animaltab-headless`: as `naturetab`, plus Ideology and Animal Tab, for the hosted mode. Without Ideology, Animal Tab logs an error the first time its window is made: its static `MemeDef_Rancher` field looks up Ideology's Rancher meme. `animals_hosts_animal_tab` only runs when Animal Tab is loaded.
- `naturetab-numbers` and `naturetab-numbers-headless`: as `naturetab-animaltab`, plus Numbers, which replaces the Wildlife window (and the Animals one, if its setting is on). Its scenario only runs when Numbers is loaded.
- **Run the whole suite headless.** Steps advance one tick per frame, and windowed frames are capped, so the growth scenario's 60,000 ticks take many minutes windowed and the bridge stops answering until they're done. Windowed, run only `suite=animals` or another short suite.
- `naturetab-profiling`: as `naturetab`, plus Dubs Performance Analyzer. It's windowed, because DPA fails headless.

### Profiling

`mod/Analyzer.xml` gives the mod its own Dubs Performance Analyzer tab, under Modder > NatureTab. It names each method that does real work: the window's drawing and update, the survey, the forecast, the highlight and the row actions. The 1.7 DPA build only finds some methods when given whole `Types`, and it skips names it can't find without logging anything. So after adding or renaming methods, regenerate the list with `ordo/profiling_targets mod=NatureTab`.

**All of the mod's work happens while the tab is open,** and none of it runs in game ticks, so `ordo/run_scenarios profile=true` shows nothing for it.

**DPA can't time most of it.** Patched through `rimworld/dpa_patch_methods`, with the category set to Update or GUI, DPA recorded only `WindowUpdate`, which also runs `FloraHighlight:Draw`. It recorded nothing from the window's `OnGUI`: `DoWindowContents` and everything it calls, which includes the survey and the forecast. That was over 30 s at Superfast with the tab open. So the Modder tab is likely to show only `WindowUpdate` and the highlight.

**Instead, the `perf` suite times the work directly.** `perf_survey_and_forecast` runs the survey and the forecast 20 times each with a stopwatch, on whatever map it runs on. It logs a line starting `[NatureTab perf]`, because the runner doesn't report checks that pass. It fails if:
- a forecast rebuild averages 5 ms or more
- a survey with a new forecast averages 20 ms or more
- a survey with the hour's forecast averages 10 ms or more

To run it:
1. Load a save with plenty of plants in `naturetab-profiling` or `naturetab`.
2. Run `ordo/run_scenarios mod=Ordo.NatureTab suite=perf`.
3. Read the line with `rimbridge/list_logs`.

The test save is `naturetab-perf` in the `naturetab-profiling` data folder. It's the 250×250 Crashlanded debug colony on a desert map, with berry bushes, healroot, agave, ambrosia, oaks and poplars spawned across the map.

**Results,** 2026-11-20, windowed, on the `naturetab-perf` save with 827 plants of 10 kinds, trees and cultivated plants included:

| What | When it runs | Average | Worst |
|---|---|---|---|
| Forecast rebuild | Once an in-game hour | 0.19 ms | 0.27 ms |
| Survey with a new forecast | The first survey each in-game hour | 1.2 ms | 1.5 ms |
| Survey with the hour's forecast | Once a second of real time while the tab is open | 1.0 ms | 1.4 ms |
| `WindowUpdate`, from DPA | Every frame while the tab is open | 0.00015 ms | 0.0017 ms |

That's about 1 ms once a second while the tab is open, and nothing while it's closed.

**Scenarios** (`tools/BridgeTools/Scenarios/TabThingsNatureScenarios.cs`). Counts are compared with a survey taken before anything is placed, or by checking that a row contains the placed plants, so plants already on the map don't affect the results.

| Suite | Scenarios | What it checks |
|---|---|---|
| `setup` | `setup_main_button` | The button def loads, opens `MainTabWindow_Nature` and takes the Animals button's order. The Animals and Wildlife buttons are hidden and have the page worker. |
| `survey` | `survey_counts_ready_soon_and_yield` | 2 grown and 1 young berry bush: count +3, ready +2, yield +2 full harvests, and the product is berries |
| | `survey_skips_unharvestable_and_fogged` | Grass has no row. Wild healroot is listed, and hidden once fogged. |
| `filter` | `filter_trees` | An oak is hidden by default and listed with Trees on |
| | `filter_trees_with_extras` | A willow made to give berries is listed with Trees with extras and Trees off; an oak isn't; both are with Trees |
| | `filter_cultivated` | A potato counts as wild until a potato growing zone covers it |
| | `filter_only_ready` | A kind with nothing ready is hidden, and shown once one plant is grown |
| `filter area` | `filter_area` | Only the bush in the home area is listed, and Harvest marks only it |
| | `filter_distance_and_nearest` | An agave 1 cell from the base is the row's nearest. Within 5 cells lists it but not one 12 cells away. |
| | `filter_area_and_distance_per_page` | The home area and 50 cells set on Plants aren't used by Minerals, and are back on returning to Plants |
| | `filter_area_follows_the_map` | On a second (pocket) map, a chosen area is that map's area of the same name, or anywhere if it has none, and the home area is that map's home; back on the first map it's the first area again |
| | `saved_with_the_game` | Each page's area and Within, the Plants checkboxes and the Plants and Wildlife sorts survive a save and load of the component, saving again writes the same, and a new component (a new game) starts from the defaults. Also in the `save` suite. |
| `designate` | `designate_ready_and_cancel` | Harvest marks the grown bush and not the young one, and replaces a cut designation. A second press marks nothing. Cancel clears the designations. |
| | `designate_trees` | A grown oak is marked for wood |
| | `designate_anima_tree_no_harvest` | Royalty only: an anima tree's row has no Harvest button and Harvest would mark none of it; a grown oak's can be harvested now |
| `risk` | `risk_old_age_and_dying` | A bush 2 days from its lifespan counts as old age, with old age in 2 days. A bush past its lifespan is dying. |
| | `risk_forecast_first_hour_below` | The forecast's first-hour-below search, on a made-up forecast |
| | `risk_frost_kills_only_die_if_leafless` | On a made-up forecast with -100° at hour 12, an outdoor potato is killed in 0.5 days and a berry bush isn't. With no frost, nothing is killed. |
| `growth` | `growth_days_until_ready_matches_a_day` | A ready bush is ready in 0 days. A young bush's growth over a real day, stepped 2000 ticks at a time, is within 25% of the forecast's. |
| `perf` | `perf_survey_and_forecast` | Times the survey and the forecast on the current map. See Profiling. |
| `minerals` | `minerals_*` | Ore kinds, counts, veins, yield, overhead, fog, Mine, Mine vein (`minerals_mine_vein`: the nearer of two veins first, whole, then the other, then none) and Cancel, area and distance |
| `animals` | `animals_lists_colony_animals_and_searches` | Lists tame animals and not wild ones; search by kind ("chicken" finds a rooster) and by name; hosts a window only with Animal Tab |
| | `animals_hotkey_opens_the_page` | The Animals worker opens the tab on Animals, closes it, and switches to Animals from another page |
| | `animals_hosts_animal_tab` | Only with Animal Tab: hosts its window (the same instance as its `Instance`), lists a tame muffalo, and keeps the search after its filter bar rebuilds the table |
| | `wildlife_lists_wild_animals_and_searches` | Lists wild animals and not tame ones; "hare" finds the hare |
| | `wildlife_hotkey_opens_the_page` | F5 opens Wildlife, F4 switches to Animals, F5 back, and F5 again closes |
| | `numbers_wildlife_and_animals_pages_show_their_tables` | Only with Numbers: with both its settings on, Wildlife hosts its wild animals table and Animals its animals table, each with the right pawns, also after switching back; with the Animals setting off, Animals hosts what it had before |

**Stepping time:** one `context.Step(60000)` grew a bush only about half as much as 30 steps of 2000 ticks did. That was seen twice, against two different estimates. A diagnostic stepping 2000 ticks at a time saw growth match the game's own `GrowthPerTick × 2000` to within 10%. Step in chunks when a test depends on ticking over a long time.

**Results:** 2026-11-22, after Mine vein, Trees with extras and hiding Harvest for anima trees: `naturetab-headless` 31/31 passed with no leaks and the three mod scenarios skipped; with Royalty added to the profile's mod list for one run, 32/32 including `designate_anima_tree_no_harvest`, and no errors in the log. The new column and toggle haven't been looked at in a windowed game yet.

**Results:** 2026-11-22, after saving the choices and sorts with the game: `naturetab-headless` 29/29 passed with the two mod scenarios skipped, and no errors in the log. A real save and load of the game, after `ordo/long_events markDisplayed` let the headless load run, logged only the game's own "Couldn't find valid neighbor for road piece" from the autosave; the `area` suite run after it passed except `filter_distance_and_nearest`, which said the map was too small around the base. That was the scenarios' own leftovers, saved into that save: `filter_cultivated`'s growing zone and the `minerals` ore (placed as player buildings) made the game add home area, 180 cells by the end of a run, which moved the base to (21, 16) and the far cell off the east edge. Ore is now placed unowned, `filter_cultivated` removes the home area its zone added, and both distance scenarios use the side of the base with room. After that a full run left the home area empty, and a second run in the same session passed.

**Results:** 2026-11-21, after the Numbers, per-page area and Within fixes: `naturetab-numbers-headless` 30/30 passed and `naturetab-headless` 28/28 with the two mod scenarios skipped, with no errors in the log. In `naturetab-numbers` windowed, F5 showed Numbers' wild animals table inside the Wildlife page, below the page tabs and toolbar, once the hosted window was drawn in a group (before that, Numbers' buttons covered the tabs). Hovering a Within choice marked the base's middle and drew the circle; on the 33x33 test map a 25-cell circle lies wholly off the map, where the game doesn't draw, so it was checked with the radius scaled down. Checked by eye from screenshots.

**Results:** 2026-11-21, after adding the Wildlife page: `naturetab-headless` 26/26 passed with the Animal Tab scenario skipped, and `naturetab-animaltab-headless` 27/27. In `naturetab-animaltab` windowed, F5 opened the Wildlife page with a wild muffalo and hare, the hunt and tame columns and Animal Tab's Handler column, and Wildlife was gone from the bottom bar. That was checked by eye from a screenshot.

**Results:** 2026-11-21, `naturetab-animaltab-headless`, after hosting Animal Tab: 25/25 passed. `naturetab-animaltab` windowed: the animals suite passed, and F4 showed Animal Tab's window inside the page, with its handler, milk and meat columns, filter button and auto-slaughter icon. That was checked by eye from a screenshot. Opening Animal Tab's filter bar was only tested by its scenario, not by eye.

**Results:** 2026-11-21, `naturetab-headless`, after adding the Animals page: 24/24 passed. Then in the windowed `naturetab` profile, F4 opened the Resources tab on the Animals page, with a trained muffalo and rooster in the vanilla table, Manage auto-slaughter in the toolbar, and the Resources button between Assign and Wildlife. That was checked by eye from a screenshot.

**Results:** 2026-11-20, `naturetab-headless`, after adding risk, area and days until ready: 14/14 passed, with no errors in the log. Earlier the same day, in the windowed `naturetab` profile, the first version of the tab opened next to Wildlife with correct counts, and Harvest appeared only on rows with unmarked ready plants. That was checked by eye from a screenshot.

## History

- 2026-11-20: first version.
- 2026-11-20: hovering a row outlines its plants on the map.
- 2026-11-20: Dubs Performance Analyzer tab (`mod/Analyzer.xml`), the `naturetab-profiling` profile, and the `perf` suite. A survey of 827 plants takes about 1 ms.
- 2026-11-20: At risk (dying, old age, frost), Next ready from an hourly forecast, Area and Within filters, and the Nearest column. Soon became part of Next ready's tooltip.
- 2026-11-20: several yields per plant, Hide yieldless, sortable columns, and the Minerals page. The tab became Resources.
- 2026-11-21: the Animals tab moved in as a third page.
- 2026-11-21: with Animal Tab loaded, the Animals page hosts its window.
- 2026-11-21: the Wildlife tab moved in as a fourth page.
- 2026-11-21: the tab became Nature, since it holds animals as well as resources.
- 2026-11-21: the mod became Nature Tab: package `Ordo.NatureTab` (was `Ordo.FloraTab`), folder and project `NatureTab`, button def `Ordo_Nature`, window `MainTabWindow_Nature`, keys `Ordo_NatureTab_*`, and the `naturetab*` test profiles. It was never published, so no one's mod list or saves depended on the old names.
- 2026-11-21: a hosted window is told it opened when its page is shown, so Numbers' Wildlife and Animals windows show their own tables instead of Numbers' colonist table. The area choice carries over to another map by name, and each page has its own. Not tested in game yet: no test profile loads Numbers.

## Open questions

- **Not seen in game yet:** the hover highlight. Hovering a row may need a person's mouse.
- **Seen:** the toolbar and columns were seen in a windowed game during the profiling run.
- **Width:** the window is 1026 px wide. On a 1280 px screen it fits, but narrower screens would clip the right-hand buttons.
- **Truncated label:** "Within: Any distance" is cut off to "Within: Any dista..." on its 130 px button.
- Should rows be grouped by product, for example several berry-like plants from mods all giving berries?
- **Hotkeys:** F4 and F5 (the Animals and Wildlife hotkeys) open their pages. Plants and Minerals have no hotkey of their own.
