# Workbench Upgrades

Workbenches get slots for tools, attachments and modifications, and each fitted upgrade gives that one bench a bonus. Upgrades are physical things colonists make, haul, install and wear out. Pawns never equip them.

- **Package ID:** `Ordo.WorkbenchUpgrades`
- **Needs:** Harmony (Biotech optional)

## Status

**Skipped (2026-12-13):** on hold and unloaded from the solution in Rider. The rest of this README is where it stood.

Steps 1 (core), 2 (the Upgrades tab), 3 (fitting jobs), 4 (durability), 5 (product effects), 6 (breakdown and repair), 7 (modifications), 8 (the catalogue), 9 (the remaining effects) and 10 (compatibility) of the build order are done. The full list of upgrades is in [UPGRADES.md](UPGRADES.md); this README holds the rules they follow.

- **Step 10:** compatibility. With Ingredient Staging, a bench's inner container stays staging's with tools and attachments fitted, and a staged batch is the count an ingredient cost upgrade lowers it to; Ingredient Staging's own 22 scenarios pass beside this mod. In the user's whole mod list, other mods' postfixes on `GenRecipe.MakeRecipeProducts` (15 of them) can turn the products into a list, which ran butchery and made its blood before this mod's wrapper; the wrapper now runs first (`Priority.First`), so it wraps vanilla's own enumeration. A bridge tool, `ordo/workbench_upgrades_benches`, lists every bench def loaded, by mod, with whether it has slots.
- **Step 9:** the last four effects and the five upgrades that needed them (`BillEffects.cs`). `SkillRequirementOffset`: a prefix on `WorkGiver_DoBill.StartOrResumeBillJob` notes the bench (with a finalizer to forget it), and a postfix on `RecipeDef.FirstSkillRequirementPawnDoesntSatisfy` checks the requirements again with the bench's levels taken off; elsewhere (the bills tab, surgery) nothing changes. `IngredientCost`: a postfix on `RecipeWorker.GetIngredientCount`, which is given the bill, for made products, optionally only apparel; the crafter gathers the lowered count and Ingredient Staging, which counts through the same method, stages it. `GestationSpeed`: a postfix on `Bill_Mech.WorkSpeedMultiplier`, by which gestation advances each tick. Any effect can carry `requiredRoomStat` and `requiredRoomValue`, and then only works while the bench's room, roofed, has that much of the stat; the cleanroom enclosure needs cleanliness 0.5. The assistant intelligence link now also takes 2 levels off skill requirements. With these, all 65 upgrades are in.
- **Step 8:** 60 of the 65 upgrades in UPGRADES.md, in `mod/Defs/Catalogue_<family>.xml` (24 tools, 26 attachments, 10 modifications); UPGRADES.md lists the five that wait on step 9 and where the built ones differ. Items are made at the crafting spot (neolithic), the smithies (medieval, Smithing), the machining table (industrial, Machining, Crafting 5) or the fabrication bench (spacer, Fabrication, Crafting 8). Biotech benches in a `benches` list carry `MayRequire`. Textures are vanilla placeholders (mace, knife, club, schematic, unfinished component) until there's art. A `ToolRack` effect adds tool slots from a fitted attachment and slows tool wear; slots beyond the count give back what they held. The stat part also covers `MaxHitPoints` and `Flammability` (for the reinforced frame), with a cached set of slotted defs so it costs other things one lookup, and a bench's cached max HP and flammability are cleared when its upgrades change, since max HP is an immutable stat. The test upgrades of earlier steps are now catalogue entries with the same defNames and numbers.
- **Step 7:** modifications (`Modifications.cs`). `WorkGiver_BuildModifications` (Construction) delivers a modification's `costList` into the bench a stack at a time (`JobDriver_DeliverModificationMaterial`; the slot records what was delivered, as a frame does), builds it once all is there (`JobDriver_BuildModification`, its `workToInstall` at the pawn's construction speed), and takes off one that's no longer wanted (`JobDriver_RemoveModification`), refunding half its cost. Materials delivered toward a modification the player stops wanting come back within 250 ticks, from the tracker, since a slot wanting and holding nothing is satisfied and no work giver looks at it. Deconstructing a bench refunds half of each modification and all undelivered materials. The tab shows a slot's materials delivered so far. Three effects: `FuelFactor` (a prefix on `CompRefuelable.ConsumeFuel`, through which all fuel use goes), `PowerFactor` (a prefix on the `CompPowerTrader.PowerOutput` setter for negative values, and the bench's power vars set up again whenever its upgrades change) and `SuppressFilth` (the yield wrapper holds off `FilthMaker.TryMakeFilth` while each product is enumerated, which is when `Corpse.ButcherProducts` makes its blood). Three modifications to test them: extra burner (fueled stove: +20% speed, ×1.3 fuel), refractory lining (smithies and smelter: ×0.7 fuel and power), drainage channel (butcher table: no blood). A modification's costList is written `<Steel>50</Steel>`, and a malformed one is a config error.
- **Step 6:** `UpgradeBreakdown`: every 250 ticks the tracker checks each powered bench's Breakdown attachments against vanilla's breakdown rate (`CompBreakdownable.BreakdownMTBTicks`, 13,680,000 ticks), which attachments can't use directly as they aren't buildings. A broken attachment (`CompUpgradeItem.broken`) gives no bonus, shows in the tab and in `Alert_UpgradeBrokenDown`, and posts a message. `WorkGiver_RepairAttachments` (Construction) sends a constructor with a component to repair it, as vanilla's `JobDriver_FixBrokenDownBuilding` does: 1,000 ticks, the component used, and success by `FixBrokenDownBuildingSuccessChance` (a failure is tried again). A power hammer (electric smithy attachment, +30% speed, Breakdown) was added to test it.
- **Step 5:** three effects and their patches (`ProductEffects.cs`). `QualityBonus` (an amount of a quality level, optionally for melee weapons, guns, apparel or art only): a prefix on `GenRecipe.PostProcessProduct` notes the product, a postfix on `QualityUtility.GenerateQualityCreatedByPawn` finds the bench from the crafter's bill and adds whole levels plus the fraction as a chance, and a finalizer forgets the product. A bench's quality bonus is capped at one level, and upgrades never make a product Legendary (that stays inspiration's). `YieldFactor` (a fraction, for every recipe or only made products, butchery, smelting or stone blocks): a postfix wraps `GenRecipe.MakeRecipeProducts` and scales each product's stack with random rounding, skipping things with quality and minified things, and splitting stacks over the limit. `FoodPoisonReduction`: a postfix on `CompFoodPoisonable.Notify_RecipeProduced` makes a poisoned meal safe with the bench's reduction as the chance; reductions combine as chances. The hammer set now gives +0.15 quality, the anvil +0.3 and the crucible +10% smelting yield, and a range hood (stove attachment, 30% less food poisoning) was added.
- **Step 4:** `UpgradeWear.Notify_WorkDone` wears a bench's Wear upgrades by `wearPerWork` × work / 1000 × the quality's wear multiplier (Awful ×1.5 to Legendary ×0.5) × the bench's tool wear factor (for the tool rack, later), carrying fractions in `CompUpgradeItem.wearDebt`, and uses a charge per bill from each Charges upgrade. A postfix on `Bill_Production.Notify_IterationCompleted` calls it with the recipe's work amount for each finished bill; a postfix on `ResearchManager.ResearchPerformed` passes research work to the bench, which applies it in batches of 250 and uses a charge per 2,500. A tool worn to 0 HP or a consumable out of charges is destroyed with a message, leaving its slot empty but still wanting one, so haulers fit a spare. The hammer set wears 0.08 HP per 1,000 work (about 1.5 to 3 years of steady use). A crucible (smelter tool, 20 charges at Normal) was added to test charges; its yield comes in step 5.
- **Step 3:** `UpgradeTracker` (a map component) lists each map's slotted benches. Two work givers serve benches with unsatisfied slots: haulers (`Ordo_FitTools`, Hauling, just above general hauling) for tools and constructors (`Ordo_FitAttachments`, Construction) for attachments. `UpgradeFitting` picks the job: take out what a slot no longer wants, or bring the best item that would satisfy a slot (highest quality multiplier × condition, among items the pawn can reserve and reach and the colony hasn't forbidden). A slot keeps what it holds until something better is found, so a worn tool goes on working until there's a spare. `JobDriver_FitUpgrade` carries the item to the bench, works (90 ticks for a tool; an attachment's install work at the pawn's construction speed), and fits it into the slot that wants it, leaving the swapped-out item beside the bench for haulers; `JobDriver_RemoveUpgrade` takes out an unwanted item. Each job reserves the bench's cell on its own reservation layer (`Ordo_UpgradeWork`): one upgrade job per bench at a time, without blocking crafters. `Alert_UpgradeUnavailable` lists benches wanting a named upgrade that's nowhere colonists can fetch it from.
- **Step 2:** each bench has a list of `UpgradeSlot`s, one per slot its tier gives it. A slot holds its fitted item or built modification and what the player wants there: a named upgrade, "best available" (tools only) or nothing, with a minimum quality and, for tools, a minimum condition (default 25%). A slot is satisfied when it holds what's wanted at or above those minimums; the fitting jobs in step 3 will act on the slots that aren't. Fitting into a slot that wanted nothing makes it want what it got, so dev fitting and old saves stay satisfied. No two slots on a bench can want or hold the same upgrade. The **Upgrades** tab (`ITab_Upgrades`, added by patch beside each bench's own tabs) shows the bench's total bonuses, then a row per slot: icon, name with quality, condition, charges, the bonus it gives now, and a yellow line when it's waiting on a colonist; and buttons for the wanted upgrade, minimum quality and minimum condition. A dev gizmo, "Fit wanted upgrades", does what the jobs will.
- **Step 1:** `WorkbenchUpgradeDef` and the `StatOffset` effect; `CompUpgradeSlots` on all 23 vanilla benches by patch, with slot counts by tier, fit rules, the effect cache and saving; `UpgradeContainer`; `CompUpgradeItem`; quality × condition scaling; `StatPart_Upgrades` on work and research speed; fitted items in colony wealth; dev gizmos to fit any upgrade at any quality and to remove them; three test upgrades (hammer set, anvil, chalkboard) with recipes and borrowed vanilla textures.
- **Fitted items when the bench goes:** deconstructed or cancelled, they drop; destroyed, each has an even chance to drop damaged; vanished, they go with it; minified and reinstalled, they stay fitted.

## Testing

- **Profiles:** `workbenchupgrades` and `workbenchupgrades-headless` (Harmony, Core, RimBridgeServer and this mod), and `workbenchupgrades-biotech` and `-biotech-headless` (plus Biotech, for the gestators, subcore encoder and the mechanitor upgrades), `workbenchupgrades-staging` and `-staging-headless` (plus Ingredient Staging), and `workbenchupgrades-modlist-headless` (the user's whole mod list plus this mod; its texture, shader and bundle caches are junctions to `ingredientstaging-modlist`'s, so it starts in about 5 minutes; never windowed).
- **Suites** in `tools/BridgeTools/Scenarios/WorkbenchUpgradesScenarios.cs`: `setup` (benches, tiers, stat parts, the wealth patch), `fit` (slot rules), `bonus` (speed by quality and condition, research), `container` (position held, not the bench's interactable container, saved, deconstruct, minify), `wealth`, `slots` (slot counts, the tab on each bench beside its bills tab, wanted and satisfied, one upgrade per bench, minimum quality and condition, the dev fill swapping items, saving), `jobs` (a hauler fits the best wanted tool, a constructor and not a hauler fits an attachment, a worn tool swapped only once there's a spare, an unwanted item taken out, forbidden items ignored, the alert), `wear` (by work and quality, from finished bills through the patch, research in batches, worn out then refitted, charges used up), `product` (the patches, quality raised about 0.9 levels over 400 real crafts by a Legendary hammer set and anvil and never Legendary, smelting yield about ×1.2 from a Legendary crucible, poisoned meals made safe about 30% of the time), `breakdown` (only powered attachments on powered benches, no bonus while broken and the alert, a constructor repairs with a component), `mod` (a constructor delivers 50 of 80 steel and builds, removal refunds half, a changed wish returns deliveries with no colonist, deconstruction refunds, fuel ×1.3 and ×0.7, power ×0.7 and back, no blood at a drained table), `catalogue` (at least 60 upgrades, each fitting a bench, with an effect and, for items, a recipe; the tool rack's third slot; the reinforced frame's HP and flammability), `bill` (the skill offset at a linked bench and not at a plain one, tribalwear's cloth cut 10%, the cleanroom bonus outdoors and in a walled, roofed room of sterile tiles, gestation ×1.18 and ×1.61 with Biotech), `compat` (with Ingredient Staging: staging keeps the inner container, a staged batch is the lowered count).
- **Log noise:** a run can log a few "Tried to discard <name> whose state is -1" warnings with no mod frame; the count changes from run to run. Most likely `Stage.Worker` discarding the generated colonists who can't do the work type, not this mod; not proven.
- **To watch:** `product_food_poisoning_reduced` once made 232 of 1,000 poisoned meals safe against an expected 300, 4.7 standard deviations low, then passed on every run since. It now reports a plain 30% draw from the same loop beside its count, to tell a skewed random stream from a bug if it happens again.
- **Looking at the tab:** `ordo/stage_workbenchupgrades` builds a smithy with a worn Good hammer set below its minimum condition, a slot wanting the best tool and an Excellent anvil, a research bench with a chalkboard and a bare crafting spot, then opens the smithy's (or `select`'s) Upgrades tab for a screenshot.
- **Results, 2026-12-01:** 49 of 49 pass on `workbenchupgrades-staging-headless` with Ingredient Staging's 22 (gestation skipped). In `workbenchupgrades-modlist-headless` all 50 scenarios' checks pass, but 4 job scenarios fail on errors another mod logs while ticks run (`NudityMattersMore_opinions`' map component: `MissingFieldException` for `InteractionLogs`), not on anything of this mod's. Also 47 of 47 pass on `workbenchupgrades-headless` (gestation skipped without Biotech) and 48 of 48 on `workbenchupgrades-biotech-headless`, no errors in the log; the tab checked by screenshot after step 2. The save checks read the saved XML; nothing loads a save back yet.

## Goals

- Give every vanilla workbench a reason to invest in it beyond building a second one.
- Make quality matter for production gear, not just weapons and apparel.
- Create a steady, low-key demand for crafting replacements through durability.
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
| Wear | Most tools | HP lost per unit of work done at the bench. Higher quality wears slower. | Destroyed | None: haulers fit a replacement from storage |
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

- **Worn tools:** below the slot's minimum condition, haulers swap in a better spare if one exists. Worn tools can't be repaired; they're replaced. A worn tool taken out goes back to storage, where it can be fitted to a bench with a lower minimum condition, sold or smelted.
- **Broken attachments:** an alert appears and a colonist repairs it with a component, like any broken-down building.
- **Used-up charges:** haulers restock from storage. If none are left, an alert names the bench and the missing item.
- **Destroyed tools:** an alert names the bench and the empty slot.

**When a bench is moved, replaced or destroyed**

- Moving (reinstalling) a bench keeps everything fitted.
- Deconstructing drops tools and attachments as items and refunds part of each modification.
- If the bench is destroyed, each fitted tool and attachment has a 50% chance to drop, damaged.

## Code design

Hooks marked "checked" were read in RimWorld 1.7's `Assembly-CSharp` on 2026-12-01. The rest still need a look in the decompiler before they're built.

### Types

| Type | What it is |
|---|---|
| `WorkbenchUpgradeDef : Def` | One per upgrade: kind, item, benches it fits, durability, effects (fields below) |
| `UpgradeEffect` | Abstract; each effect is a subclass picked by `Class=` in XML and overrides only the hooks it uses |
| `CompProperties_UpgradeSlots`, `CompUpgradeSlots` | On every bench that takes upgrades. The props hold the bench's tier and optional slot-count overrides; the comp holds what's fitted |
| `UpgradeContainer` | Holds the fitted tool and attachment items for one bench (see "Why the container isn't a comp") |
| `CompProperties_UpgradeItem`, `CompUpgradeItem` | On every tool and attachment item: its upgrade def, charges left, and whether it's broken down |
| `UpgradeTracker : MapComponent` | Lists each map's benches with slots, runs breakdown checks, and gives work givers their candidates |
| `StatPart_Upgrades` | Added by XML patch to `WorkTableWorkSpeedFactor` and `ResearchSpeedFactor` |
| `UpgradeRegistry` | Built at startup: item ThingDef → upgrade def, and bench ThingDef → upgrades that fit it |
| `ITab_Upgrades` | The bench's Upgrades tab |
| Work givers and job drivers | Fitting, installing, building, uninstalling and repairing (table below) |
| `Alert_UpgradeBroken`, `Alert_UpgradeMissing` | A broken attachment; a slot whose wanted upgrade is gone and has no replacement in storage |

Patches add the comp and the tab to each vanilla bench, with its tier in the comp props, so another mod's bench needs only the same patch:

```xml
<Operation Class="PatchOperationAdd">
  <xpath>Defs/ThingDef[defName="FueledSmithy"]/comps</xpath>
  <value>
    <li Class="Ordo.WorkbenchUpgrades.CompProperties_UpgradeSlots">
      <tier>1</tier>
    </li>
  </value>
</Operation>
```

This replaces the separate `BenchTier` extension planned earlier: one entry per bench says both that it takes upgrades and which tier it is.

**`WorkbenchUpgradeDef` fields**

| Field | Type | Notes |
|---|---|---|
| `kind` | enum | Tool, Attachment, Modification |
| `thing` | ThingDef | The item for tools and attachments; empty for modifications |
| `benches` | list of ThingDef | Exact benches it fits |
| `tiers` | IntRange | Generic upgrades only; used when `benches` is empty |
| `durability` | flags | Wear, Breakdown, Charges, or none (Breakdown and Charges can combine) |
| `wearPerWork` | float | HP lost per 1,000 work, before quality |
| `baseCharges` | int | Charges at Normal quality |
| `exclusionGroup` | string | Optional |
| `costList`, `workToInstall` | list, float | Install or build cost |
| `effects` | list of `UpgradeEffect` | |

**`UpgradeEffect` hooks.** Each takes the effect's scale (quality × condition, or 1 for a modification) and returns its share; the comp adds them up.

| Hook | Effects that use it |
|---|---|
| `StatOffset(StatDef)` | Work speed, research speed |
| `QualityLevels(RecipeDef, ThingDef product)` | Hammer set, anvil, quench tank, dress form, lathe, CNC mill |
| `YieldFactor(RecipeDef, Thing product)` | Bone saw, crucible, block moulds, distillation column |
| `FoodPoisonFactor` | Cookware, range hood, sterile prep surface |
| `FuelFactor`, `PowerFactor` | Bellows, extra burner, refractory lining, induction gear |
| `SuppressFilth` | Hoods, drainage channel |
| `ExtraToolSlots`, `ToolWearFactor` | Tool rack |
| `IngredientCostFactor(RecipeDef)` | Cutting table extension, precision jig |
| `GestationFactor` | Mechanitor upgrades |
| `RoomRequirement` | Cleanroom enclosure |

### Fitted state and saving

`CompUpgradeSlots` holds:

- an `UpgradeContainer` with the fitted tool and attachment items
- the built modifications, as a list of defs
- one setting per slot: the wanted upgrade (or "best available"), the minimum quality, and the minimum condition
- the cached active effects: each fitted upgrade's effects with their current scale

All of these are saved in the comp's `PostExposeData`. The cache isn't saved; it's rebuilt on load and whenever something is fitted, removed, worn, broken, repaired or runs out of charges. Wear only happens in code this mod runs, so the cache never goes stale.

**Why the container isn't a comp.** `ThingOwnerUtility.TryGetInnerInteractableThingOwner` (checked) returns the first `IThingHolder` comp's contents. That's how vanilla's bill jobs and Ingredient Staging find ingredients a bench holds. If the upgrades container were a holder comp and came first, the bench would expose its tools as its inner container and staging would break.

So `UpgradeContainer` is an `IThingHolder` that isn't in the bench's comp list. It still derives from `ThingComp` with `parent` set to the bench, because `ThingOwnerUtility.GetRootPosition` (checked) only finds a position through a holder that's a `Thing` or a `ThingComp`. Without that, `PositionHeld` of a fitted tool would be invalid. Its `ParentHolder` is the bench's `ParentHolder`, so `MapHeld` works.

The map's holder tree doesn't reach the container, so haulers and item searches never see fitted items. Colony wealth doesn't see them either, so a postfix on `WealthWatcher.CalculateWealthItems` (checked) adds the market value of every fitted item on the map's upgrade benches, skipping benches in fog, as vanilla does. Vanilla gathers its items with `ThingOwnerUtility.GetAllThingsRecursively(map, …)`, which can't reach the container. Modifications aren't items, so they aren't counted.

### Bonuses

An upgrade's scale is its quality multiplier × its condition multiplier, or 0 while it's broken down or out of charges. Modifications always have a scale of 1.

| Effect | Hook | Notes |
|---|---|---|
| Work speed | StatPart on `WorkTableWorkSpeedFactor` | Checked. `Toils_Recipe.DoRecipeWork` multiplies work by the bench's `recipe.workTableSpeedStat`, which `RecipeDef.ResolveReferences` defaults to this stat. Applies only when the bill giver is a `Building_WorkTable`. |
| Research speed | StatPart on `ResearchSpeedFactor` | Checked. `JobDriver_Research` and `WorkGiver_Researcher` read it from the bench. |
| Quality | Postfix on `QualityUtility.GenerateQualityCreatedByPawn(Pawn, SkillDef, bool)` | Checked. `GenRecipe.PostProcessProduct` calls it without the bench, so the bench comes from `pawn.CurJob.bill.billStack.billGiver`. Construction calls it too, but with no bill, so buildings are unaffected. Whole levels are added with `QualityUtility.AddLevels`, and the fraction left over as a chance of one more, up to the bench's cap. |
| Yield | Postfix on `GenRecipe.MakeRecipeProducts` that wraps the returned enumerable | Checked. It receives the bill giver. It doesn't use the recipe's `workTableEfficiencyStat`: products use `Mathf.CeilToInt(count × efficiency)`, so +5% on a one-item product would double it. The wrapper scales `stackCount` with `GenMath.RoundRandom` and skips products with quality or a minified form. Butchery, smelting and stone blocks come through the same enumerable. |
| Food poisoning | Postfix on `CompFoodPoisonable.Notify_RecipeProduced(Pawn)` | Checked. It rolls the room's food poisoning chance, then the cook's. If the meal was poisoned, the postfix clears it with a chance of 1 − factor. The bench comes from the cook's bill. |
| Wear and charges (bills) | Postfix on `Bill_Production.Notify_IterationCompleted` | Checked. `Bill_ProductionWithUft` calls the base, and `Bill.Notify_IterationCompleted` itself is empty. Wear is scaled by the recipe's work amount. |
| Wear (research) | Postfix on `ResearchManager.ResearchPerformed(float, Pawn)` | The bench is the researcher's job target A. Wear is applied in batches of research done. |
| Fuel | `CompRefuelable` | Bills call `IBillGiverWithTickAction.UsedThisTick` every work tick (checked); how that reaches the fuel rate isn't. |
| Power | Set `CompPowerTrader.PowerOutput` from the comp when the cache is rebuilt | No patch. Not checked against `CompPowerTrader`'s own resets. |
| Filth | Where bill work makes filth | Not checked. Butchery blood and stonecutting dust come from different places. |
| Skill requirements | The bill's skill check | `Bill.PawnAllowedToStartAnew` (checked) only checks the bill's allowed skill range, and `RecipeDef.PawnSatisfiesSkillRequirements` is only called by the bills tab and surgery. Where `WorkGiver_DoBill` enforces `recipe.skillRequirements` isn't checked. |
| Ingredient cost | Where bill ingredient counts are worked out | Not checked. It must agree with Ingredient Staging and Better Workbench Management. |
| Gestation | Mech gestator cycles | Not checked. Biotech only. |

### Breakdown

Attachments aren't buildings, so they can't use `CompBreakdownable`. `UpgradeTracker` checks each powered bench's powered attachments every 250 ticks with vanilla's breakdown rate, and only while the bench has power. A broken attachment sets the flag on its `CompUpgradeItem`, which drops its scale to 0, and raises the alert. A colonist repairs it with one component, like a broken building.

### Jobs

| Work | Work type | Job |
|---|---|---|
| Fit a tool, or replace a used-up consumable | Hauling | Carry the item from storage to the bench, swap it into the slot, and carry the old one back to storage |
| Install an attachment | Construction | Carry the item to the bench, work for `workToInstall` ticks, and put it in the container |
| Build a modification | Construction | Collect the `costList` the way a bill collects ingredients, then work for `workToInstall` ticks |
| Uninstall an attachment or a modification | Construction | Work, then drop the attachment, or a part refund for a modification |
| Repair a broken attachment | Construction | As vanilla's broken-building repair, using one component |

The work givers scan `UpgradeTracker`'s benches whose wanted state differs from their fitted state, not every building on the map.

Fitting, restocking and replacing are the same job. A used-up consumable or a worn-out tool is destroyed, its slot is left empty, and a hauler fills it. A tool below the slot's minimum condition is swapped for a better spare. Tools are never repaired.

With MultiFloors, the jobs still look on the bench's level only, and MultiFloors' haulers don't fetch for them as they do for bills. So when a bench's level has no material for a modification, no item for a slot or no component for a repair, the best one on another level is marked with MultiFloors' "haul to level" designation for the bench's level (`src/MultiFloorsLevels.cs`), once, and the job says "Being brought from another level" until it arrives. Added 2026-12-24, not yet tested in game.

### Build order

1. **Core:** defs, the comp, the container, saving, StatParts for speed and research, a dev-mode gizmo that fits upgrades directly, and three defs to test with: hammer set, anvil and chalkboard.
2. **Upgrades tab:** slots, bonuses and per-slot settings.
3. **Fitting jobs:** fitting tools, installing and uninstalling attachments, and alerts.
4. **Durability:** wear, charges, the condition multiplier, destroyed tools.
5. **Product effects:** quality, yield and food poisoning patches.
6. **Breakdown and repair.**
7. **Modifications:** build and remove jobs, refunds, and the fuel, power and filth effects.
8. **The full catalogue:** every def and texture, then balancing.
9. **The rest:** gestation, skill requirements, ingredient cost.
10. **Compatibility:** Ingredient Staging, Better Workbench Management, and a run in the user's whole mod list.

Each step gets its scenarios in `WorkbenchUpgradesScenarios.cs` before moving on.

## Open questions

- **Quality stacking:** should quality bonuses share one cap per bench, or stack freely? Proposed: a shared cap of +1 quality level per bench.
- **Empty-slot penalty:** should there be an optional setting for a small penalty when a slot is empty? Proposed: off by default.
- **Materials:** should an item's material change only its durability (simple), or its bonus too (more depth, much more balancing)? Proposed: durability only.
- **Vanilla tool cabinet:** keep it as a separate facility, trim its bonus, or turn it into the storage spares come from? Proposed: keep it with a trimmed bonus.
- **Research gating:** should T2 and T3 upgrades need research beyond what's needed for the bench itself?
- **Bonus numbers:** all values are starting points to tune once the first benches are playable.
- **Anomaly benches:** add the bioferrite shaper and serum lab in a later patch?
