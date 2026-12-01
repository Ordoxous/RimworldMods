# Workbench Upgrades

Workbenches get slots for tools, attachments and modifications, and each fitted upgrade gives that one bench a bonus. Upgrades are physical things colonists make, haul, install, wear out and repair. Pawns never equip them.

- **Package ID:** `Ordo.WorkbenchUpgrades`
- **Needs:** Harmony (Biotech optional)

## Status

The project is set up (About.xml, an empty Harmony bootstrap in `src/Patches.cs`, and an empty scenario set in `tools/BridgeTools/Scenarios/WorkbenchUpgradesScenarios.cs`), but there are no features or defs yet. It has no GABS profile yet; make one when there's something to test in game. The full list of upgrades is in [UPGRADES.md](UPGRADES.md); this README holds the rules they follow.

## Goals

- Give every vanilla workbench a reason to invest in it beyond building a second one.
- Make quality matter for production gear, not just weapons and apparel.
- Create a steady, low-key demand for crafting and repair through durability.
- Keep upgrades sensible across bench tiers: hand tools carry over, machinery does not.

**Not in scope:** pawn-equipped tools (Survival Tools style), new workbenches, surgery and the human bill giver.

## Upgrade kinds

There are three kinds of upgrade, and each has its own slot type on the bench. Tools mostly give speed, attachments mostly give quality or yield, and modifications mostly change how the bench runs.

| Kind | What it is | How it's fitted | Durability | Quality |
|---|---|---|---|---|
| Tool | Hand-held kit kept in a bench slot | Hauled in and swapped like an item | Wear or Charges | Yes, scales the bonus |
| Attachment | Equipment mounted on the bench (vise, lathe, hood) | Construction job; becomes an item again when uninstalled | None if unpowered; Breakdown if powered; Charges for consumables | Yes, scales the bonus |
| Modification | A permanent change to the bench itself | Construction job; partly refunded on removal | None | No |

Modifications usually come with a cost, such as more fuel or power, or a room requirement. They are choices, not free stat gains.

## Durability

Each upgrade has one durability type, chosen to match what the item physically is. An anvil never wears out, a knife dulls, a lathe breaks down, and a saw blade gets used up.

| Type | Used by | How it drops | At zero | Fix |
|---|---|---|---|---|
| Wear | Most tools | HP lost per unit of work done at the bench. Higher quality wears slower. | Destroyed | Repair bill at a smithy or machining table, costing part of the materials |
| Breakdown | Powered attachments | Random breakdowns, like vanilla powered buildings | No bonus until repaired | A colonist repairs it with one component |
| Charges | Consumables (blades, crucibles, glassware, catalysts) | One charge used per bill completed. Quality sets the starting number. | Used up | Haulers restock from storage |
| None | Unpowered attachments, all modifications | Never | | |

- The bonus is full above 50% HP, then falls in a straight line to 50% of full at 1 HP.
- Upgrades don't deteriorate while installed and unused. Spares in storage deteriorate as normal items.
- Target lifespan at Normal quality: about 1.5 to 3 in-game years of regular use.
- Some attachments combine Breakdown and Charges (the grinding wheel breaks down and also uses discs). When either is at zero, the attachment gives no bonus.

## Bench tiers and slots

Every bench belongs to one of four tiers, and the tier sets how many slots of each kind it has. The tool rack adds one tool slot on T1–T3 benches.

| Tier | Benches (defName) | Tools | Attachments | Modifications |
|---|---|---|---|---|
| T0 Spot | `CraftingSpot`, `ButcherSpot`, `Campfire` | 1 | 0 (`Campfire`: 1) | 0 |
| T1 Manual | `FueledStove`, `FueledSmithy`, `HandTailoringBench`, `TableButcher`, `Brewery`, `TableStonecutter`, `TableSculpting`, `SimpleResearchBench` | 2 | 1 | 1 |
| T2 Powered | `ElectricStove`, `ElectricSmithy`, `ElectricSmelter`, `ElectricTailoringBench`, `TableMachining`, `DrugLab`, `BiofuelRefinery` | 3 | 2 | 2 |
| T3 Spacer | `FabricationBench`, `HiTechResearchBench`, `MechGestator`, `LargeMechGestator`, `SubcoreEncoder` | 3 | 3 | 2 |

The electric crematorium gets no slots. Royalty, Ideology and Odyssey add no benches. Anomaly's benches (bioferrite shaper, serum lab) are out of scope for v1.

## Fit rules

Each upgrade lists the exact benches it fits, and that list may cross tiers. Generic upgrades list a tier range instead. There is no "minimum tier" logic.

- **Hand tools and simple fixtures work across tiers.** A knife or an anvil works the same on a fueled or an electric bench, so replacing a fueled bench with an electric one keeps most of the kit.
- **Anything tied to how a bench runs is locked to that bench.** That covers fuel, power and machinery: bellows, power hammers, sewing machines, induction gear.
- **Spacer kit fits T3 benches only.**
- **The same item can be shared between benches.** For example, the chisel set fits both the art bench and the stonecutter.
- **Exclusion groups** stop two items that do the same job being fitted together. Because tier-specific machinery is already split across benches, v1 needs none; the field stays in the schema for later.
- **A bench can't take two of the same upgrade.**
- **Modded benches** get no slots unless a patch gives them a tier or adds them to an upgrade's bench list.

## Bonuses and quality

An upgrade's bonus is its base value × a quality multiplier × a condition multiplier. Modifications have no quality, so they always give their base value.

| Quality | Awful | Poor | Normal | Good | Excellent | Masterwork | Legendary |
|---|---|---|---|---|---|---|---|
| Bonus | ×0.5 | ×0.75 | ×1 | ×1.25 | ×1.5 | ×1.75 | ×2 |
| Wear | ×1.5 | ×1.25 | ×1 | ×0.9 | ×0.8 | ×0.65 | ×0.5 |
| Charges | ×0.5 | ×0.75 | ×1 | ×1.25 | ×1.5 | ×1.75 | ×2 |

| Bonus | Applies to | Starting values (at Normal) |
|---|---|---|
| Work speed | The bench's work speed | Tool +5% to +10%; attachment +10% to +20%; "large" = +30% |
| Quality | Products made at the bench | About +0.15 to +0.35 of a quality level per source, under a shared cap per bench |
| Yield | Product count or ingredient cost | +5% to +15%, or a fixed amount (for example +3 blocks per chunk) |
| Research speed | The research bench's research speed | +5% to +15% |
| Product HP | Max HP of products made | +15% |
| Side effects | Food poisoning, filth, darkness, skill requirements, fuel or power use | Fixed values per item, as listed in UPGRADES.md |

Speed bonuses from upgrades add together, then multiply with the vanilla tool cabinet and other facilities. All numbers are starting points for balancing.

## Player flow

The player sets which upgrade goes in each slot, and colonists do the hauling, building and repairs. A new **Upgrades** tab on the bench's inspect pane shows the slots and controls.

**Upgrades tab**

- One row per slot: the fitted item, its quality and condition, and its bonus.
- Per slot, the player picks a wanted upgrade, or "best available" for tool slots.
- Per slot, a minimum quality and a minimum condition (default 25% HP) below which haulers look for a replacement.
- A summary line with the bench's total speed, quality and yield bonuses.

**Fitting**

1. **Tools:** haulers bring the item from storage and swap it into the slot. The removed tool goes back to storage.
2. **Attachments:** the player places an install order, then a constructor brings the item and installs it. Uninstalling drops the item.
3. **Modifications:** the player places a build order with a material cost, like a blueprint on the bench. Removing one refunds about 50% of the materials.

**Upkeep**

- **Worn tools:** below the slot's minimum condition, haulers swap in a better spare if one exists. A worn tool in storage can be repaired with a repair bill.
- **Broken attachments:** an alert appears and a colonist repairs it with a component, like any broken-down building.
- **Used-up charges:** haulers restock from storage. If none are left, an alert names the bench and the missing item.
- **Destroyed tools:** an alert names the bench and the empty slot.

**When a bench is moved, replaced or destroyed**

- Moving (reinstalling) a bench keeps everything fitted.
- Deconstructing drops tools and attachments as items and refunds part of each modification.
- If the bench is destroyed, each fitted tool and attachment has a 50% chance to drop, damaged.

## Data model

There are three pieces: a `WorkbenchUpgradeDef` per upgrade, a `BenchTier` extension on each bench, and a `CompUpgradeSlots` comp that holds what's fitted. Tools and attachments also need a ThingDef so they exist as items; modifications don't.

**`WorkbenchUpgradeDef`**

| Field | Type | Notes |
|---|---|---|
| `kind` | enum | Tool, Attachment, Modification |
| `thing` | ThingDef | The item for tools and attachments; empty for modifications |
| `benches` | list of ThingDef | Exact benches it fits |
| `tiers` | IntRange | Generic upgrades only; used when `benches` is empty |
| `durability` | enum flags | Wear, Breakdown, Charges, None (Breakdown and Charges can combine) |
| `wearPerWork` | float | HP lost per 1,000 work, before quality |
| `baseCharges` | int | Charges at Normal quality |
| `exclusionGroup` | string | Optional |
| `costList`, `workToInstall` | list, float | Install or build cost |
| `effects` | list of `UpgradeEffect` | See below |

**`UpgradeEffect` subclasses**

| Class | Parameters | Used for |
|---|---|---|
| `StatOffset` | stat, value | Work speed, research speed |
| `QualityBonus` | amount, optional product filter | Quality, e.g. melee weapons only |
| `YieldFactor` | factor or flat amount, optional recipe filter | Meat, metal, blocks, drugs |
| `IngredientCostFactor` | factor, optional filter | Cloth and leather cost, plasteel cost |
| `ProductHPFactor` | factor, optional filter | Quench tank |
| `FuelFactor`, `PowerFactor` | factor | Bellows, refractory lining, induction cooktop |
| `FoodPoisonFactor` | factor | Kitchen items |
| `SuppressFilth` | | Hoods, drainage channel |
| `SkillRequirementOffset` | levels | Assistant intelligence link |
| `ExtraToolSlots` | count, wear factor | Tool rack |
| `GestationFactor` | factor | Mechanitor items |
| `RoomRequirement` | room stat, minimum | Cleanroom enclosure |

**`BenchTier`** (a `DefModExtension` on the bench ThingDef) holds `tier` plus optional per-bench slot overrides, such as the campfire's one attachment slot. Patches add it to vanilla benches, and other mods can add it to theirs.

**`CompUpgradeSlots`** is added to every bench with a `BenchTier`. It holds a `ThingOwner` for fitted tools and attachments, the list of built modifications, remaining charges, per-slot player settings, and a cached total of each bonus. The cache is rebuilt when anything is fitted, removed, worn past a threshold, broken or repaired.

```xml
<Ordo.WorkbenchUpgrades.WorkbenchUpgradeDef>
  <defName>Upgrade_Anvil</defName>
  <kind>Attachment</kind>
  <thing>WU_Anvil</thing>
  <benches>
    <li>FueledSmithy</li>
    <li>ElectricSmithy</li>
  </benches>
  <durability>None</durability>
  <workToInstall>800</workToInstall>
  <effects>
    <li Class="Ordo.WorkbenchUpgrades.QualityBonus">
      <amount>0.3</amount>
    </li>
  </effects>
</Ordo.WorkbenchUpgrades.WorkbenchUpgradeDef>
```

## Implementation notes

Work speed and research speed only need StatParts, so they can ship first. Everything else needs a Harmony patch, and each target below still needs confirming in the decompiler against RimWorld 1.7.

| Effect | Hook (to verify) | Notes |
|---|---|---|
| Work speed | StatPart on `WorkTableWorkSpeedFactor` | The same stat the vanilla tool cabinet feeds; no patch |
| Research speed | StatPart on `ResearchSpeedFactor` | Read from the bench by the research job; no patch |
| Quality | Prefix on `GenRecipe.MakeRecipeProducts` to note the bench (it receives the bill giver), then a postfix on `QualityUtility.GenerateQualityCreatedByPawn` | Keep the bench in a thread-static field and clear it in a finalizer |
| Yield | Postfix on `GenRecipe.MakeRecipeProducts` to raise stack counts | Covers butchery and smelting products too; filter by recipe |
| Ingredient cost | Patch where bill ingredient counts are worked out | Hardest effect; must agree with Ingredient Staging's and Better Workbench Management's count checks |
| Product HP | Postfix on `GenRecipe.PostProcessProduct` | Uses the same noted bench |
| Food poisoning | Patch the poison chance set on meals in `PostProcessProduct` | Check where 1.7 rolls it |
| Filth | Patch filth made during bill work | Butchery blood and stonecutting dust come from different places |
| Fuel and power | `CompRefuelable` consumption; `CompPowerTrader` power output set from the comp | Power can be set directly, no patch |
| Skill requirements | Patch the bill's skill check, with the bench in context | The recipe check has no bench argument, so it needs a wrapper |
| Gestation | Mech gestator cycle progress | Biotech only; load the patch conditionally |

- **Wear and charges** are applied when a bill finishes, scaled by the recipe's work amount, instead of every tick. Research benches apply wear in batches of research progress.
- **Breakdown:** attachments aren't buildings, so `CompBreakdownable` can't be used directly. The comp runs its own breakdown timer per powered attachment, using vanilla's breakdown rate, and posts the repair job and alert the same way.
- **Performance:** bonuses are cached on the comp and only rebuilt on change, so StatParts and patches read one number. Nothing ticks per item.
- **Other mods here:** Ingredient Staging can stage tools and charges with the same hauling code. the bridge's `ordo/why_not` tool could list a bench's fitted upgrades and broken attachments beside its bills.

## Open questions

- **Quality stacking:** should quality bonuses share one cap per bench, or stack freely? Proposed: a shared cap of +1 quality level per bench.
- **Empty-slot penalty:** should there be an optional setting for a small penalty when a slot is empty? Proposed: off by default.
- **Materials:** should an item's material change only its durability (simple), or its bonus too (more depth, much more balancing)? Proposed: durability only.
- **Vanilla tool cabinet:** keep it as a separate facility, trim its bonus, or turn it into the storage spares come from? Proposed: keep it with a trimmed bonus.
- **Research gating:** should T2 and T3 upgrades need research beyond what's needed for the bench itself?
- **Bonus numbers:** all values are starting points to tune once the first benches are playable.
- **Anomaly benches:** add the bioferrite shaper and serum lab in a later patch?
