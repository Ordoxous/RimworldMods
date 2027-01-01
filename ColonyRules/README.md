# ColonyRules

Shows "Colony Rules" in game, package ID `Ordo.ColonyRules`. The colony's standing orders in one mod: what may be stored, worn, taken, loaded and made. It is four earlier mods, one part each, with a page of its own here:

| Part | Was | Code | What it does |
|---|---|---|---|
| [Filters](docs/Filters.md) | Allowed Things (`Ordo.AllowedThings`) | `src/Filters` | The panel for every item filter, presets that storages follow, and the storage overview |
| [Policies](docs/Policies.md) | Policy Things (`Ordo.PolicyThings`) | `src/Policies` | Loading policies, apparel policy exceptions, drug groups and default policies |
| [Bills](docs/Bills.md) | Bill Things (`Ordo.BillThings`) | `src/Bills` | Crafting policies and, with Nice Bill Tab, the clearer bills tab and default bills |
| [Outfits](docs/Outfits.md) | Outfit Planner (`Ordo.OutfitPlanner`) | `src/Outfits` | The outfit planner |

The pages were the four mods' READMEs. Test results and history in them from before 2027-01-01 are about those mods.

## Dependencies

- **Hard:** Harmony.
- **Optional:** Nice Bill Tab. Bill Things needed it; here only the bills tab and default bills do, and crafting policies work without it. Each part's other optional mods are on its page.

## Parts

`src/ColonyRulesMod.cs` holds what the parts share:

- **One settings entry** with tabs: Parts, Filters, Policies and Bills. The other three `Mod` classes stay, as each loads its own settings file, but have no `SettingsCategory`, so the game lists one entry. The game saves only the mod whose window was open, so `ColonyRulesMod.WriteSettings` writes the parts' files too.
- **A switch for each part,** read once at startup (`Parts`), so a change needs a restart. A part that is off adds no patches and hides its main button. **It keeps saving its data,** so switching a part off and on loses nothing. The patches that save data (`SavePatches`, `OwnToggles`, `Following`) or carry it to a copy (of a policy, a bill or a storage's settings) therefore always apply.
- **The old settings** are copied at the first start (`shared/Settings`): each part's `Mod_<OldFolder>_<Class>.xml` becomes `Mod_ColonyRules_<Class>.xml`. The old files stay as they are.
- **One Harmony ID,** `Ordo.ColonyRules`.

**The old namespaces and defNames are kept** (`Ordo.AllowedThings`, `Ordo.PolicyThings`, `Ordo.DrugPolicyUi`, `Ordo.BillThings`, `Ordo.BillPolicies`, `Ordo.OutfitPlanner`), and so are the translation keys. Saves and settings files name classes by them, so renaming one loses what players saved. New code shared by the parts goes in `Ordo.ColonyRules`.

**Types that name an optional mod's types** must still load without it, or the game drops every type in the DLL, whatever part it's in. Nice Bill Tab's are the ones to watch, as `src/Bills/Tab` was written when it was required: no static field or cached lambda of its types, and no `yield` method returning them. See "rimworld-gotchas" in the `rimworld-mod-dev` skill. `allowedthings-headless` is the profile without any optional mod, so it catches this.

The four old mods and their own predecessors are marked incompatible in `About.xml`.

`SplitWeaponPolicies` is a policy feature too, but stays in Tweaks: it and Tweaks' tool code call each other, and saves name its `Ordo.Tweaks` classes.

## Testing

`pwsh -NoProfile -File tools/test_matrix.ps1 -Mod ColonyRules -Windowed` runs everything. Scenarios are in `tools/BridgeTools/Scenarios/ColonyRules*.cs`: a file or more for each part, and `ColonyRulesScenarios.cs` for what they share (no load errors, one settings entry, the switches, the old settings). The profiles keep the names they had for the old mods.

To test the switches, put `Mod_ColonyRules_ColonyRulesMod.xml` with `<ModSettings Class="Ordo.ColonyRules.ColonyRulesSettings">` and `<filters>False</filters>` and so on in the `allowedthings` profile's Config, and run the `setup_*`, `*saved*` and `*copied*` scenarios and `save_policy` with `-FirstProfile allowedthings-headless`. Delete it after. With Bills off, `bills_copied_and_new` and `save_library` fail as they should: new bills get no default policy, and new games no library policies.

**Results, 2027-01-01:** all 154 scenarios pass, 83 of them without any optional mod. With all four parts off, the saving and copying ones pass.

## History

- **2027-01-01:** made from the four mods.
