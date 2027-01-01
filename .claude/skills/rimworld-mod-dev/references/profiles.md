# GABS profiles that exist

What each profile loads and which suites it is for. How profiles work, and the rules for driving them, are in [live-testing.md](live-testing.md).

The table is generated from `tools/profiles/profiles.json`. To add or change a profile, edit that and run `pwsh -NoProfile -File tools/profiles/sync_profiles.ps1` (see [new-mod-setup.md](new-mod-setup.md)). "windowed" is the profile by that name, "headless" is `<name>-headless`, and both share the data folder `~/.gabs/rimworld/<name>`. To find which profiles meet a mod's scenarios, run `tools/test_matrix.ps1 -Mod <Mod> -Requirements`.

<!-- profiles:start, written by tools/profiles/sync_profiles.ps1 -->
| Profile | Variants | Mods | What it loads and is for |
|---|---|---|---|
| `sillyanimalthings` | both | 5 | Harmony, Core, Odyssey, RimBridgeServer and SillyAnimalThings. |
| `sillyanimalthings-showcase` | windowed | 6 | As sillyanimalthings-biotech, set up for ordo/record_showcase: a 1080p window, no music, and it keeps running and playing sound without focus. |
| `sillyanimalthings-biotech` | both | 6 | As sillyanimalthings, plus Biotech, which Fire Burst and the Biotech animals need. |
| `sillyanimalthings-profiling` | windowed | 7 | As sillyanimalthings-biotech, plus Dubs Performance Analyzer, for timing the mod during a scenario run. Windowed, because DPA logs an error when nothing is drawn. |
| `mechupgradesui` | both | 6 | Harmony, Core, Biotech, RimBridgeServer, Mechanoid Upgrades (Workshop) and MechUpgradesUi. |
| `mechupgradesui-showcase` | windowed | 6 | As mechupgradesui, set up for ordo/record_showcase: a 1080p window, no music, and it keeps running and playing sound without focus. |
| `tabgroups` | both | 5 | Harmony, Core, Biotech, RimBridgeServer and TabThings (Tab Things), for its tab groups. Biotech for the Mechs button, whose worker overrides Visible. |
| `policythings` | both | 6 | Harmony, Core, Biotech, Odyssey, RimBridgeServer and ColonyRules (Colony Rules), for its policies. Odyssey for the passenger shuttle. Core has few drugs, so the drug scenarios make their own groups; Biotech only because the copied save has it. |
| `policythings-mods` | both | 9 | As policythings, plus the mods that change the apparel policy window: Auto Arm, Better Policies and Defaults. |
| `policythings-multifloors` | headless | 8 | As policythings-headless, plus Prepatcher and MultiFloors (Workshop), for loading a shuttle from other levels. |
| `improvetab` | both | 5 | Harmony, Core, RimBridgeServer, Simple Improve and TabThings (Tab Things), for its Improve page. |
| `outfitplanner` | both | 8 | Harmony, Core, Biotech, RimBridgeServer, Dubs Mint Menus, TD Find Lib, Everybody Gets One and ColonyRules (Colony Rules), for its outfits. |
| `outfitplanner-dlc` | both | 10 | As outfitplanner, plus Royalty and Ideology, for the requirement and ideoligion checks. |
| `outfitplanner-billmods` | both | 11 | As outfitplanner, plus Better Workbench Management, Nice Bill Tab and Nice Bill Tab - Expansion. |
| `naturetab` | both | 4 | Harmony, Core, RimBridgeServer and TabThings (Tab Things), without its Improve page. |
| `naturetab-royalty` | headless | 5 | As naturetab, plus Royalty, for the anima tree. |
| `naturetab-profiling` | windowed | 5 | As naturetab, plus Dubs Performance Analyzer, for timing the Nature tab. Windowed, because DPA logs an error when nothing is drawn. |
| `naturetab-animaltab` | both | 6 | As naturetab, plus Ideology and Animal Tab (Fluffy.AnimalTab), whose window the Animals page hosts. Animal Tab logs an error without Ideology. |
| `naturetab-numbers` | both | 8 | As naturetab-animaltab, plus Numbers (Mehni.Numbers), whose Wildlife (and optionally Animals) window the pages host. Royalty for the anima tree. |
| `player-modlist` | headless | the player's | The user's active mod list as it was at the last sync, with a copy of their settings and a test Prefs.xml, for loading copies of their saves. Takes minutes to start; never run it windowed. |
| `animalgrazing` | both | 4 | Harmony, Core, RimBridgeServer and AnimalGrazing. |
| `animalgrazing-odyssey` | both | 5 | As animalgrazing, plus Odyssey, for the off-gravship alert. |
| `animalgrazing-mounts` | both | 8 | As animalgrazing, plus Ideology, Giddy-Up 2 - Continued, Mount Ownership (Workshop) and Saddlebound, for posts and ridden animals. |
| `allowedthings` | both | 4 | Harmony, Core, RimBridgeServer and ColonyRules (Colony Rules), without any of its optional mods. |
| `allowedthings-autoarm` | both | 5 | As allowedthings, plus Auto Arm (Workshop), for the autoarm suite. |
| `allowedthings-tweaks` | both | 12 | As tweaks-tools (with Auto Arm), plus ColonyRules, for weapon policies split by Tweaks. |
| `allowedthings-mods` | both | 17 | As allowedthings, plus the Workshop mods that use its panel: Defaults, Adaptive Storage and its Global Settings, Better Workbench Management, Dubs Mint Menus, VFE Factory, Vanilla Ranching Expanded, Perishable Spoil Time Filter, MultiFloors and Auto Arm. |
| `disallowedzone` | both | 4 | Harmony, Core, RimBridgeServer and DisallowedZone. |
| `biofuelfertilizer` | both | 7 | Harmony, Core, Biotech, RimBridgeServer, Vanilla Expanded Framework, Vanilla Recycling Expanded and BioFuelFertilizer. |
| `colonistbarjobs` | both | 4 | Harmony, Core, RimBridgeServer and ColonistBarJobs (Colonist Bar Job Icons). |
| `colonistbarjobs-biotech` | both | 5 | As colonistbarjobs, plus Biotech, for job icons on mechs in the mechanitor's control groups. |
| `colonistbarjobs-moodbar` | both | 5 | As colonistbarjobs, plus CM Color Coded Mood Bar (Workshop), for the icon's compatibility with it. |
| `rolethings` | both | 5 | Harmony, Core, Ideology, RimBridgeServer and RoleThings (Role Things). |
| `rolethings-multifloors` | both | 7 | As rolethings, plus Prepatcher and MultiFloors (Workshop), for portraits of colonists on other levels. |
| `rolethings-vse` | both | 7 | As rolethings, plus Vanilla Skills Expanded and Vanilla Expanded Framework (Workshop), for its passions. |
| `saddlebound` | both | 6 | Harmony, Core, Ideology, RimBridgeServer, Giddy-Up 2 - Continued (Workshop) and Saddlebound. |
| `blueprintmaterials` | both | 4 | Harmony, Core, RimBridgeServer and BlueprintMaterials. |
| `blueprintmaterials-showcase` | windowed | 4 | As blueprintmaterials, set up for ordo/record_showcase: a 1080p window, no music, and it keeps running and playing sound without focus. |
| `legendaryisunique` | both | 5 | Harmony, Core, Odyssey, RimBridgeServer and LegendaryIsUnique. |
| `legendaryisunique-vse` | both | 7 | As legendaryisunique, plus Vanilla Expanded Framework and Vanilla Skills Expanded (Workshop), for the mod's VSE quality path. |
| `tweaks` | both | 7 | Harmony, Core, Biotech, XML Extensions, WVC - Work Modes, RimBridgeServer and Tweaks: Tweaks' hard dependencies only, for its vanilla tweaks. |
| `tweaks-nojobauthors` | both | 13 | As tweaks, plus Odyssey, Better Workbench Management, No Job Authors, TD Find Lib, Everybody Gets One and Nice Bill Tab (Workshop), for the bwm_count suite with unfinished items that anyone can finish, and the one_per_adult suite. |
| `tweaks-disallowedzone` | both | 8 | As tweaks, plus DisallowedZone, for mechs and mech hauling against the zone. |
| `tweaks-tools` | both | 11 | As tweaks, plus Simple Sidearms, Auto Arm, Setosa's Power Tools and Dark Ages: Medieval Tools (Workshop), for the tools-for-work tweaks. |
| `tweaks-autosurgery` | both | 8 | As tweaks, plus Auto Surgery Policy (Workshop), for the autosurgery suite. |
| `tweaks-xenogerms` | both | 10 | As tweaks-autosurgery, plus Vanilla Expanded Framework and ReSplice: Core (Workshop), for the xenogerms suite. |
| `tweaks-numbers` | both | 8 | As tweaks, plus Numbers (Workshop), for the Numbers injuries column. |
| `tweaks-spoiltime` | both | 8 | As tweaks, plus Perishable Spoil Time Filter (Workshop), for the spoiltime suite. |
| `tweaks-dragselect` | both | 8 | As tweaks, plus Drag Select (Workshop), for the trade suite with the player's drag mod. |
| `tweaks-worktab` | both | 8 | As tweaks, plus Work Tab (Fluffy, Workshop), for the linkedwork suite. |
| `tweaks-defaults` | both | 10 | As tweaks, plus Ideology (slaves in the medicine defaults), Work Tab and 1trickPwnyta's Defaults (Workshop), for the defaults suite. |
| `tweaks-esmolas` | both | 8 | As tweaks, plus Performance Esmolas (Workshop), for the esmolas suite. |
| `tweaks-territories` | both | 9 | As tweaks, plus Map Mode Framework and Faction Territories and Vassalage (Workshop), for the territories suite. |
| `tweaks-threatletters` | headless | 15 | As tweaks, plus Royalty, Odyssey, Vanilla Expanded Framework, Map Mode Framework, Faction Territories and Vassalage, Worksites Expanded, VFE Empire and VFE Deserters (Workshop), for the threat_letters suite. |
| `tweaks-preparelanding` | both | 9 | As tweaks, plus Odyssey and Prepare Landing (Workshop), for its highlighted tiles while choosing a gravship's destination. |
| `tweaks-vacroofs` | headless | 11 | As tweaks, plus Odyssey, Vanilla Expanded Framework, Complementary Odyssey and Vanilla Gravship Expanded (Workshop), for the vacroofs suite. |
| `tweaks-giddyup` | both | 8 | As tweaks, plus Giddy-Up 2 - Continued (Workshop), on a 160x160 map, for the giddyup suite (riders taking their mounts back, which needs room for 50+ cell trips). |
| `tweaks-mods` | both | 34 | As tweaks, plus Odyssey and every mod a tweak targets (Workshop): Mechanoid Upgrades, Complex Jobs, Simple Improve, BiotechPatch, VSE, Medieval Tailor, VFE Power and Production, Vanilla Temperature, Mecha Weapon Changer, ReSplice, Dubs Bad Hygiene, Fantasy Biotech, World Map in Motion and their dependencies. Also the mods of tweaks-mechgear, tweaks-tools and tweaks-worktab, so one windowed game draws all of Tweaks' UI. |
| `tweaks-misc` | headless | 13 | As tweaks, plus Ideology and mods with a tweak or two each: Miniaturization and two [sbz] mini buildings (duplicate categories) and Nudity Matters More with RimJobWorld (biosculpter). |
| `tweaks-multifloors` | both | 17 | As tweaks, plus Prepatcher and MultiFloors (Workshop), for the shutdown-zone tweaks across levels, and Ctrl F, for its search across levels. |
| `tweaks-multifloors-tools` | headless | 16 | As tweaks-tools, plus MultiFloors, Work Tab and I Clearly Have Enough (Workshop), for fetching tools, work priorities and build costs across levels. |
| `tweaks-multifloors-readouts` | headless | 17 | As tweaks-multifloors-headless, plus Toggleable Readouts (Workshop), for the fork's compat with its resource list. |
| `tweaks-multifloors-profiling` | windowed | 11 | As tweaks-multifloors, plus Dubs Performance Analyzer, for timing MultiFloors' levels (its Analyzer.xml tabs, and ordo/run_scenarios with profile: true). Windowed, because DPA logs an error when nothing is drawn. |
| `tweaks-multifloors-reads` | headless | 22 | As tweaks-multifloors-headless, plus Vanilla Expanded Framework, Vanilla Books Expanded, Nice Bill Tab, Architect Icons, Better Architect Menu and Simple Improve (Workshop), for the fork's swaps of what they read from one level. |
| `tweaks-multifloors-machines` | headless | 14 | As tweaks-multifloors-headless, plus Odyssey, Vanilla Expanded Framework, VFE Security, Vanilla Ranching Expanded, Vanilla Gravship Expanded and ReSplice: Core (Workshop), for the fork's supplies for their machines. |
| `tweaks-multifloors-modmachines` | headless | 18 | As tweaks-multifloors-headless, plus Vanilla Expanded Framework, VFE Medieval 2 and Pirates, VRE Android and Sanguophage, Alpha Genes, Apex Mechanoids, Mechanoid Upgrades, Dubs Bad Hygiene and Dubs Paint Shop (Workshop), for the fork's supplies for their machines. |
| `tweaks-multifloors-odyssey` | both | 20 | As tweaks-multifloors, plus Ideology and Odyssey, for rituals and gravship launches across levels. |
| `tweaks-multifloors-bpc` | headless | 21 | As tweaks-multifloors-odyssey-headless, plus Better Pawn Control (Workshop), for the fork's compat with its policies and emergency button. |
| `blueprintmaterials-multifloors` | both | 6 | As blueprintmaterials, plus Prepatcher and MultiFloors (Workshop), for materials stocked on other levels. |
| `mechupgradesui-multifloors` | both | 8 | As mechupgradesui, plus Prepatcher and MultiFloors (Workshop), for auto upgraders on other levels. |
| `saddlebound-mountownership` | both | 7 | As saddlebound, plus Mount Ownership (Workshop), for the pleasure ride's handling of assigned mounts. |
| `sillyanimalthings-modlist` | both | 35 | As sillyanimalthings-biotech, plus all four DLCs and every mod in the main modlist that adds animals (Alpha Animals, VAE and its add-ons, Megafauna, Biomes!, ReGrowth, Dark Ages Beasts, VFE Insectoids 2, ...) and their dependencies (Workshop). |
| `billthings` | both | 6 | Harmony, Core, Odyssey, RimBridgeServer, Nice Bill Tab and ColonyRules (Colony Rules), for its bills: Nice Bill Tab's own layout. Odyssey only because the copied save has it. |
| `billthings-billmods` | both | 12 | As billthings, plus Better Workbench Management, Nice Bill Tab - Expansion, TD Find Lib and Everybody Gets One: the player's bill mods together, with the side-by-side layout, the person counter and per-person modes. Also No Job Authors, and 1trickPwnyta's Defaults for the default bills. |
| `billthings-nojobauthors` | both | 7 | As billthings, plus No Job Authors: unfinished items that anyone can finish. |
| `billthings-multifloors` | both | 8 | As billthings, plus Prepatcher and MultiFloors (Workshop), for ingredients on other levels. |
| `tweaks-multifloors-bedrolls` | headless | 17 | As tweaks-multifloors-headless, plus Use Bedrolls (Workshop), for the forks compat with its home beds. |
| `tweaks-multifloors-compat` | headless | 30 | As tweaks-multifloors-odyssey-headless, plus Royalty, VEF, VFE Empire, Alpha Memes, Vanilla Traits Expanded, Sensible Bed Ownership, Use Bedrolls, Biotech for Gravship and Neural Supercharger Ownership (Workshop), for the forks compat with them. |
| `tweaks-mechgear` | headless | 12 | As tweaks, plus the mods that decide what happens to a mech's weapon on death and resurrection (Workshop): Mecha Weapon Changer, Non Uno Pinata, Mechanoid Upgrades, BiotechPatch and Forgetful Mech Resurrection. |
| `tweaks-puah` | headless | 10 | As tweaks, plus Pick Up And Haul and Apex Mechanoids with Vanilla Expanded Framework (Workshop), for the mech_leftovers suite. |
| `tweaks-storage` | headless | 11 | As tweaks, plus Adaptive Storage and [sbz] Neat Storage, Pick Up And Haul and Complex Jobs (Workshop), for the merge suite with crates, another mod's hauling and the merge work type. |
| `tweaks-multifloors-puah` | headless | 10 | As tweaks, plus Prepatcher, MultiFloors and Pick Up And Haul (Workshop), for the mech_leftovers suite on a level. |
| `tweaks-autocast` | headless | 11 | As tweaks, plus Royalty, Vanilla Expanded Framework, Vanilla Psycasts Expanded and Better Autocast (Workshop), for the autocast suite. |
| `tweaks-multifloors-autocast` | headless | 13 | As tweaks-autocast, plus Prepatcher and MultiFloors (Workshop), for the autocast suite with an enemy on another level. |
| `tweaks-extras` | headless | 32 | As tweaks, plus in one start the mods that a few of its scenarios need each and that work together: those of tweaks-spoiltime, -esmolas, -territories, -dragselect, -autosurgery, -misc, -autocast, -worktab, -puah and -nojobauthors, with Keep Converting, SpeakUp (and Interaction Bubbles), Royalty, Ideology and Odyssey. Those have them a few at a time, to find which mod a failure comes from. |
| `tweaks-multifloors-extras` | headless | 23 | As tweaks-multifloors-odyssey-headless, plus Better Pawn Control, Toggleable Readouts and Romance On The Rim (Workshop), for the fork's compat with them in one start. |
| `tweaks-multifloors-mods` | headless | 52 | As tweaks-multifloors, plus in one start every mod of tweaks-multifloors-extras, -machines, -modmachines, -reads, -tools, -puah and -autocast. Those have them a few at a time, to find which mod a failure comes from. |
| `multifloors-mods` | both | 15 | Prepatcher, MultiFloors, Giddy-Up 2 and Mechanoid Upgrades (Workshop) with Saddlebound, ColonistBarJobs, MechUpgradesUi, ColonyRules and BlueprintMaterials, for their scenarios on other levels. They share it only for those (sharedFor). |
| `wallcabinets` | both | 9 | Harmony, Core, Biotech, Odyssey, RimBridgeServer, Vanilla Expanded Framework, VFE Production, Vanilla Gravship Expanded and WallCabinets (Wall Cabinets). Biotech only because the copied save has it. |
| `wallcabinets-extras` | both | 13 | As wallcabinets, plus Dubs Bad Hygiene, Progression: Production and Better Architect Menu with its Architect Icons (Workshop), for the patches for them. |
<!-- profiles:end -->

Worth knowing:

- Better Workbench Management: with the unofficial 1.7 port also subscribed, the port is what loads.
- `tweaks-multifloors` has Float Sub-Menu, More Grouped Buildings and Material Sub-Menu in the player's order, so the bundled `MaterialSubMenu.dll` loads.
- Waylith provides Prepatcher's injected fields itself (`RimWorldWaylith.PrepatcherCompat.dll`), so mods that use them work without the Prepatcher mod.
- The windowed `tweaks-dragselect` runs `trade_drag_events` and `trade_dialog_draws`, which need drawing.
- `tweaks-mods` takes a minute to start, and `tweaks-multifloors-compat` about two.

## The user's whole mod list

`player-modlist-headless` loads the user's own active mods, taken from their game each time the profiles are synced, with a copy of their mod settings. It has no autostart save: put a copy of one of theirs in its `Saves` and use `rimworld/load_game_ready` with `ignoreModCompatibility`. A loaded save raises a blocking attention for its load errors: acknowledge it and carry on.

- With the caches there it starts in about five minutes. A fresh data folder builds its own texture cache (about 4 GB): the first start took 21 minutes, with no log output for long stretches but one core busy and memory climbing, and `games_connect` gave up after its 10 minutes twice.
- **Don't start it windowed:** on 2026-11-30 a windowed start was still loading after 13 minutes, and its window took focus three times from the game the user was playing. `tools/return_focus.ps1` only watches for 240 s, so a slow start outlives it. For a UI check against one mod, make a small profile with just that mod, which starts in about a minute.
- Scenarios that pass in a small profile can fail there on their own assumptions; see [writing-scenarios.md](writing-scenarios.md).
