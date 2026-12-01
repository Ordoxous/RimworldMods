# Workbench Upgrades catalogue

Every planned upgrade, with the benches it fits. The rules these follow (kinds, durability, tiers, fit rules, bonus scaling) are in the [README](README.md). Keep this file in step with the defs once they exist.

The v1 catalogue has 65 upgrades: 24 tools, 28 attachments and 13 modifications. An item shared between families is listed once, in the family it fits first.

**In the game:** the defs are in `mod/Defs/Catalogue_*.xml`, one file per family below, with the numbers (bonus, wear, charges, cost) this table leaves out. All 65 are in; the mechanitor ones (`Catalogue_Mechanitor.xml`) load only with Biotech. Where the built upgrade differs from the table:

- **Work light:** +5% speed. Vanilla has no darkness penalty on a bench's own stats to remove.
- **Dust extraction hood:** no filth from the bench's bills, and +3% speed.
- **Refrigerated prep drawer:** 25% less food poisoning and +5% speed, in place of keeping staged ingredients from rotting (a possible Ingredient Staging integration).
- **Sterile prep surface:** 50% less food poisoning, rather than counting as a sterile tile.
- **Copper kettle:** named brewing kettle, made of steel (vanilla has no copper).
- **Parts sorting bins and mech disassembly rig:** raise what shredding mechanoids gives, which is the machining table's butchery recipe.
- **Precision jig:** 10% less of every ingredient at the fabrication bench, in place of one less plasteel per advanced component.
- **Cleanroom enclosure:** its quality bonus works while the bench is in a roofed room with cleanliness of at least 0.5 (a room floored with sterile tiles).
- **Mechlink tuning array and gestation accelerator:** gestation goes 18% and 43% faster, which takes about 15% and 30% off its time.
- **Lab glassware:** at research benches it gives research speed, and uses a charge per 2,500 research work.

**Bench names used below**

| Name | defName |
|---|---|
| Crafting spot | `CraftingSpot` |
| Butcher spot, butcher table | `ButcherSpot`, `TableButcher` |
| Campfire | `Campfire` |
| Fueled stove, electric stove ("both stoves") | `FueledStove`, `ElectricStove` |
| Fueled smithy, electric smithy ("both smithies") | `FueledSmithy`, `ElectricSmithy` |
| Smelter | `ElectricSmelter` |
| Hand tailor bench, electric tailor bench ("both tailor benches") | `HandTailoringBench`, `ElectricTailoringBench` |
| Art bench | `TableSculpting` |
| Stonecutter | `TableStonecutter` |
| Brewery | `Brewery` |
| Drug lab | `DrugLab` |
| Refinery | `BiofuelRefinery` |
| Machining table | `TableMachining` |
| Fabrication bench | `FabricationBench` |
| Simple research bench, hi-tech research bench ("both research benches") | `SimpleResearchBench`, `HiTechResearchBench` |
| Mech gestator, large mech gestator ("both gestators") | `MechGestator`, `LargeMechGestator` |
| Subcore encoder | `SubcoreEncoder` |

## Generic

| Item | Kind | Fits | Durability | Effect |
|---|---|---|---|---|
| Tool rack | Attachment | Any T1–T3 bench | None | +1 tool slot; tools wear 25% slower |
| Work light | Attachment | Any T2–T3 bench | Breakdown | No darkness penalty, +3% speed |
| Dust extraction hood | Attachment | Any T2–T3 bench | Breakdown | No filth from the bench |
| Reinforced frame | Modification | Any T1–T3 bench | None | Bench +50% HP, half the flammability |
| Assistant intelligence link | Modification | Any T3 bench | None | Skill requirements −2, +10% speed |

## Kitchen

| Item | Kind | Fits | Durability | Effect |
|---|---|---|---|---|
| Knife set | Tool | Campfire, both stoves | Wear | Speed |
| Cookware | Tool | Campfire, both stoves | Wear | Speed, lower food poisoning chance |
| Roasting spit | Attachment | Campfire | None | Speed |
| Range hood | Attachment | Both stoves | None | Lower food poisoning chance, cleaner room |
| Refrigerated prep drawer | Attachment | Electric stove | Breakdown | Ingredients staged at the bench don't rot |
| Extra burner | Modification | Fueled stove | None | +20% speed, +30% fuel use |
| Induction cooktop | Modification | Electric stove | None | +35% speed, more power draw |
| Sterile prep surface | Modification | Both stoves | None | Bench counts as a sterile tile |

## Butchery

| Item | Kind | Fits | Durability | Effect |
|---|---|---|---|---|
| Butcher knife | Tool | Butcher spot, butcher table | Wear | Speed |
| Bone saw | Tool | Butcher table | Wear | Speed, meat yield |
| Meat hooks | Attachment | Butcher table | None | Meat and leather yield |
| Drainage channel | Modification | Butcher table | None | No blood filth |

## Crafting spot

| Item | Kind | Fits | Durability | Effect |
|---|---|---|---|---|
| Hand tool roll | Tool | Crafting spot | Wear | Speed |

## Smithing and smelting

| Item | Kind | Fits | Durability | Effect |
|---|---|---|---|---|
| Hammer set | Tool | Both smithies | Wear | Speed, quality |
| Tongs | Tool | Both smithies, smelter | Wear | Speed |
| Files & whetstone | Tool | Both smithies | Wear | Quality for melee weapons |
| Crucible | Tool | Smelter | Charges | Smelting yield |
| Anvil | Attachment | Both smithies | None | Quality |
| Quench tank | Attachment | Both smithies | None | Quality for melee weapons |
| Bellows | Attachment | Fueled smithy | None | +25% speed, +25% fuel use |
| Power hammer | Attachment | Electric smithy | Breakdown | Large speed bonus |
| Grinding wheel | Attachment | Electric smithy | Breakdown + Charges (discs) | Melee quality, speed |
| Refractory lining | Modification | Both smithies, smelter | None | −30% fuel or power use |
| Slag recovery system | Modification | Smelter | None | Extra metal from slag |

## Tailoring

| Item | Kind | Fits | Durability | Effect |
|---|---|---|---|---|
| Shears | Tool | Both tailor benches | Wear | Speed |
| Needle kit | Tool | Both tailor benches | Wear | Speed, quality |
| Measuring tape | Tool | Both tailor benches | Wear | Quality |
| Dress form | Attachment | Both tailor benches | None | Quality |
| Treadle sewing machine | Attachment | Hand tailor bench | None | +20% speed |
| Electric sewing machine | Attachment | Electric tailor bench | Breakdown | Large speed bonus |
| Cutting table extension | Modification | Both tailor benches | None | −10% cloth or leather cost |

## Stone and art

| Item | Kind | Fits | Durability | Effect |
|---|---|---|---|---|
| Chisel set | Tool | Art bench, stonecutter | Wear | Speed, art quality |
| Mallet | Tool | Art bench, stonecutter | Wear | Speed |
| Maquette stand | Attachment | Art bench | None | Art quality |
| Frame saw | Attachment | Stonecutter | Charges (blades) | Stonecutting speed |
| Block moulds | Modification | Stonecutter | None | +3 blocks per chunk |

## Machining and fabrication

| Item | Kind | Fits | Durability | Effect |
|---|---|---|---|---|
| Wrench set | Tool | Machining table, refinery, fabrication bench | Wear | Speed |
| Calipers & gauges | Tool | Machining table, fabrication bench | Wear | Quality for guns and gear |
| Power drill | Tool | Machining table | Wear | Speed |
| Microtool kit | Tool | Fabrication bench, subcore encoder | Wear | Speed and quality for spacer gear |
| Bench vise | Attachment | Machining table, fabrication bench | None | Speed, quality |
| Lathe | Attachment | Machining table | Breakdown | Quality for guns |
| Mech disassembly rig | Attachment | Machining table | Breakdown | Mechanoid butchery yield |
| CNC mill | Attachment | Fabrication bench | Breakdown | Large quality and speed bonus, heavy power draw |
| Precision jig | Attachment | Fabrication bench | Charges | Advanced components cost −1 plasteel |
| Parts sorting bins | Modification | Machining table | None | More parts from breakdown recipes |
| Cleanroom enclosure | Modification | Fabrication bench | None | More quality on spacer gear; the room must be sterile-clean |

## Chemistry

| Item | Kind | Fits | Durability | Effect |
|---|---|---|---|---|
| Mash paddle | Tool | Brewery | Wear | Speed |
| Mortar & pestle | Tool | Drug lab | Wear | Speed |
| Lab glassware | Tool | Drug lab, refinery, both research benches | Charges (breakage) | Yield; research speed at research benches |
| Catalyst cartridge | Tool | Refinery | Charges | Yield |
| Brewing kettle | Attachment | Brewery | None | Wort yield |
| Fume hood | Attachment | Drug lab | Breakdown | Speed, no filth |
| Distillation column | Attachment | Drug lab, refinery | Breakdown | Yield |

## Research

| Item | Kind | Fits | Durability | Effect |
|---|---|---|---|---|
| Drafting set | Tool | Both research benches | Wear | Research speed |
| Diagnostic scanner | Tool | Hi-tech research bench, fabrication bench, both gestators, subcore encoder | Wear | Speed |
| Chalkboard | Attachment | Both research benches | None | Research speed |
| Data terminal | Attachment | Hi-tech research bench | Breakdown | Large research speed bonus, heavy power draw |

## Mechanitor (Biotech)

| Item | Kind | Fits | Durability | Effect |
|---|---|---|---|---|
| Mechlink tuning array | Attachment | Both gestators | Breakdown | Gestation cycles −15% |
| Gestation accelerator | Modification | Both gestators | None | Gestation cycles −30%, double power draw |
