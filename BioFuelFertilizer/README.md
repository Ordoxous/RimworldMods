# BioFuelFertilizer

Plant growers (hydroponics basins, plant pots and any other `Building_PlantGrower`, from any mod) take VE Recycling's reclaimed biopacks (`VRecyclingE_ReclaimedBiopack`) as fuel. Colonists deliver them with the vanilla refuel job (Hauling). While a grower has fuel, its cells' fertility is multiplied (x1.5 by default).

Needs Harmony and Vanilla Recycling Expanded. VE Recycling's biopacks need Biotech, which destroys them on spawn without it.

## Design

- `BiopackFertilizer` (a `[StaticConstructorOnStartup]` class) adds a `CompProperties_BiopackFertilizer` to every ThingDef whose `thingClass` is or derives from `Building_PlantGrower`. Doing this in code, after defs finish loading, rather than with an XML patch:
  - reaches subclasses such as VFE Farming's `Building_PlantGrower_NoEmptyLines` without replacing their class, and growers whose `thingClass` or `comps` come from a parent def;
  - runs after Dubs Bad Hygiene's `DefExtensions.ResolveReferences`, which removes refuelable comps from powered growers while its hydroponics setting is off. That removal can no longer touch this comp, so no DBH code is needed;
  - comes after the game's def error check, so the comp doesn't need to hide the "consumes fuel per tick, but tickerType isn't Normal" config error.
- A grower that already has a refuelable comp is skipped with a log message. That's DBH's water tank on powered growers when its hydroponics setting is on: a thing can only use one refuelable comp.
- `CompBiopackFertilizer : CompRefuelable` burns fuel on whichever tick the grower gets (`CompTick`, `CompTickRare` or `CompTickLong`), at `fuelConsumptionRate` per day. Vanilla `CompRefuelable` burns only in `CompTick`, which rare-ticking growers never get. A powered grower burns nothing while its power is off.
- Growers with `tickerType` `Never` (plant pots) are switched to `Rare`, so they burn their fuel too.
- A postfix on `FertilityGrid.CalculateFertilityAt` multiplies the fertility of a cell whose grower has fuel. `FertilityAt` is a one-line wrapper that could be inlined, so the private method is the one patched. Plants read fertility live (`Plant.GrowthRateFactor_Fertility`), so the bonus starts and stops with the fuel.
- The comp has no out-of-fuel overlay, since an empty grower is normal. Fuel is labelled with the biopack's name.
- Settings: fertility multiplier (default 1.5), capacity per cell (2.5) and daily use per cell (0.1, one pack per cell every 10 days). Capacity and use scale with the grower's area, and are applied again whenever the settings are saved.
- Biopacks don't help hydroponics by decaying on them: VE Recycling's `CompDissolutionEffect_ChangeTerrain` changes the floor under a decayed stack, and a basin's fertility comes from the building, not the floor.

## Testing

Profiles `biofuelfertilizer` and `biofuelfertilizer-headless` load Harmony, Core, Biotech, RimBridgeServer, Vanilla Expanded Framework, Vanilla Recycling Expanded and this mod. Scenarios are in `tools/BridgeTools/Scenarios/BioFuelFertilizerScenarios.cs`: `setup` (every grower has one biopack comp and ticks, the patch is on), `fertility` (the bonus on basins and pots while fueled, and not after), `fuel` (burn rates with and without power, pots, settings), `ai` (a hauler fills a basin).

- `ordo/hot_reload_defs` drops the comps added in code, so restart after a def reload.

Results: 2026-12-06, `biofuelfertilizer-headless`: 6 of 6 pass, no leaks, no load errors.

- Biopacks stack to 5, so one refuel trip brings 5, half a 1x4 basin's 10. The game refuels again only below 30% (`autoRefuelPercent`), so a basin is rarely full. The `ai` scenario waits for a stack, not a full basin.
- The test save is past tick 75,000, so an autosave falls in the first run and every 60,000 ticks after; headless, it hangs the clock (see live-testing.md). Clear it with `ordo/long_events markDisplayed: true` and rerun.

## History

- Removed in `bef3baa`, then restored from the commit before it.
- Reworked on restore: the comp is added in code instead of by an XML patch (which also swapped VFE Farming's grower class for vanilla's), its own `CompTickRare` replaces a Harmony patch on `Building_PlantGrower.TickRare`, the Dubs Bad Hygiene prefix and config error are gone, plant pots now burn their fuel (they never ticked, so a single biopack gave them the bonus forever), and the settings text is translated.
