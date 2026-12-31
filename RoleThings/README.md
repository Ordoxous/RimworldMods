# RoleThings

Shows "Role Things" in game, package ID `Ordo.RoleThings`. It shows who would be good at an ideoligion role before they're given it.

- **The Roles tab**, after Assign on the bottom bar, has every role on the left, with who holds it and, with a colonist selected, how they would do. The colonists for the chosen role are on the right, best first: level and passion in the skills it uses, the work they do now that it would stop, the role they hold already, and why someone can't take it. Assign, or Remove for whoever holds the role, opens the role change ritual's window, as the game's menu does. With nobody selected the tab opens on the role shown last.
- **From the Social tab:** "Assign role..." opens the same list as a window for that colonist, in place of the game's menu.
- **From the ritual:** "Choose new role..." in the role change ritual's window opens the same window. A role for the same colonist goes back into the ritual's window with the game's confirmation; another colonist reopens it for them at the same place, because one chosen beforehand is locked in.
- **Names:** a role is always shown by the ideoligion's name for it, with its kind beside it ("Fixer (moral guide)"). With more than one ideoligion, the list has a heading for each.
- **Levels on portraits** in the role change ritual's window: each colonist's level for the chosen role, framed in gold on the best one, and explained in the tooltip.

Each can be switched off in the settings.

## Dependencies

- **Hard:** Harmony, Ideology.
- **Optional:** Vanilla Skills Expanded, for what its passions are worth and their icons. Its types are touched only in `src/Passions.cs`.

## How it works

| Part | Where |
|---|---|
| Which skills a role uses | `src/RoleNeeds.cs` |
| Rating and ordering colonists, kept for half a second | `src/RoleRanking.cs` |
| The list of roles and ranked colonists | `src/RolesPanel.cs` |
| The tab, its button and the window that show it | `src/Windows.cs`, `mod/Defs/MainButtons.xml` |
| Opening the role change ritual | `src/RoleChange.cs` |
| The coloured level | `src/LevelBadge.cs` |
| The Social tab's and the ritual's buttons, the portraits and their tooltips | `src/Patches.cs` |

- **Skills come from the role's def**, so other mods' roles need nothing. The first of these that names a skill is used: `RoleRequirement_MinSkillAny`, the required work tags, the stats its effects change, the stats its rituals' quality counts, and Social for a leader. A role with none is ranked only by the work it stops.
- **The score** is in skill levels: the best relevant skill, +1 for a minor passion or +2 for a major one, less the work the role would stop (a tenth of their level in each type they have switched on, half a level for a type without a skill, 6 at most). Someone incapable of the role's work gets -20, since the game allows it with a warning. Colonists who can't take the role are listed last. The number shown is the plain skill level, not the score.
- **The tab is hidden** when no ideoligion has a role, when switched off in the settings, and until VFE Tribals' culture research (`VFET_Culture`, looked up by name) is done, since that mod hides the Social tab's button until then. The game keeps one window per tab, so each opening makes a new panel.
- **The Social tab button's prefix runs last and respects `__runOriginal`**, because VFE Tribals hides the button before its culture research.
- **`DrawPawnPortraitInternal` is patched on `PawnRoleSelectionWidgetBase<RitualRole>`**, whose code is shared with the psychic rituals' widget, so the postfix checks the widget's type.
- **The level is top left on the portrait**, because the game's icons fill it from the bottom right up to the top right corner. MultiFloors marks a colonist on another level top left too, so for a colonist on another map than the ritual it goes below that.
- **The ritual's button** is swapped by a transpiler on `Dialog_BeginRitual.DrawRoleSelection`, which logs a warning if it doesn't find exactly one text button.

## Testing

**Profiles:** `rolethings`, `rolethings-vse` (Vanilla Skills Expanded) and `rolethings-multifloors`, each also `-headless`. Their save was made with Saddlebound's mods. In the existing profiles its Giddy-Up and Saddlebound entries were removed by hand, because the missing tutorial concepts make the game's learning helper throw every frame when drawn. A newly created `rolethings` folder needs the same.

**Suites** (`tools/BridgeTools/Scenarios/RoleThingsScenarios.cs`): `setup`, `needs`, `rank`, `window` and `tab`. `window_draws` needs a window and saves pictures of the tab, both windows and the Social tab.

**Results, 2026-12-31:** 14 of 14 pass.

Not tested: roles from other mods in play (every role def loaded in the test profile is read without errors, but those profiles only have Ideology's), VFE Tribals, a real click on the ritual's button (its scenario makes the choice from code), and the ideoligion headings (the test save has one ideoligion).
