# RimWorld 1.7 and Waylith gotchas

Behaviour found while building and testing mods here. Each one cost time once.

## Waylith (the 1.7 engine)

- The game runs on Waylith (Vulkan/GLFW on .NET 10, `.NET 10.0.15-waylithclr`), not Unity or Mono. Unity flags (`-batchmode`, `-nographics`) do nothing, and Mono-based tools (Reloader, Doorstop) don't apply. Its own flags include `-Headless`; strings next to it in `RimWorld.dll` suggest `NoFileLog`, `NoCrashDialog` and `ReadPixelsStaging`.
- Without a window, a synchronous long event never runs, because it waits for its loading screen to be drawn. Anything that queues one headless (hot reloading defs, for example) needs `alreadyDisplayed` set by hand; `ordo/long_events markDisplayed` does that.
- `rimworld/click_cell` presses at the cell but releases at the real cursor, so it never selects; `rimworld/drag_cell` doesn't either. Use `ordo/select`, which takes any thing's id from `ordo/things_at`.

- In dev mode, `StaticConstructorOnStartupUtility.ReportProbablyMissingAttributes` reads the type of every static field of every loaded type. A field typed with an optional mod's type logs a `TypeLoadException` ("Could not load type ... from assembly ...") when that mod is missing, even behind `ModsConfig.IsActive` and `NoInlining`. C# 11+ adds such fields itself: `new HarmonyMethod(Prefix)` caches `Prefix` as a `Func<TheirType, bool>` in a hidden static field. Pass the method by name instead (found in Tweaks on 2026-11-21).
- A type that can't load without an optional mod makes the game drop every type in that DLL (`ReflectionTypeLoadException getting types in assembly`, then `Could not find a type named ...` for all the mod's defs). Besides base classes and interfaces, a `yield` method returning `IEnumerable<OptionalModType>` does it, since its hidden class implements that interface: return a list.

- **IMGUI is Waylith's own (`UnityStubs.dll`).** `GUI.Button` has no hot control: it remembers the rect the mouse went down on (private `GUI._buttonDownRect`, `_buttonDownActive`) and clicks when the mouse comes up on that same rect, so `GUIUtility.hotControl = 0` doesn't cancel a press. Mouse events read as `EventType.ignore` while the physical mouse is outside the current clip and nothing is hot, and `rawType` is set apart from `type`. So a test that swaps `Event.current` for made-up events must set both and hold a dummy hot control. Waylith raises `MouseDrag` from `Input` whenever the mouse moves with a button held, and buttons don't consume it. Read it in `RimWorldWaylith.Imgui.ImguiDispatch` (decompiled store) and `UnityEngine.GUI.ButtonImpl` (decompile `UnityStubs.dll`). Found with Tweaks' `TradeDrag` (2026-12-19).
- **Harmony infixes work** (Harmony library 3.0.0-rc.11): an inner prefix or postfix on a call inside a method, with `[HarmonyOuter]` arguments and `ref __result`. `Harmony.GetPatchInfo` lists them under `InnerPrefixes` and `InnerPostfixes`, which `ordo/patches` doesn't show. A transpiler that removes the call an infix targets makes Harmony throw "The inner target has no matching operation after transpilers" and roll back every patch on that method, so patch the callee instead.

## Defs and XML

- Give every ability comp entry a `Class`. A bare `<li>` with only `compClass` loads as the base properties type, and `CompAbilityEffect.Props` then throws an invalid cast. Use `Class="CompProperties_AbilityEffect"` when there are no custom properties.
- `TrainableDef.enablesAbility` is `[Obsolete]` and nothing reads it. Gate an ability on training with `CompProperties_AbilityRequiresTrainable`, and add the trainable to `race.specialTrainables`.
- Abilities added to `PawnKindDef.abilities` in code are lost on a def hot reload; see [reload-and-debug.md](reload-and-debug.md).

## Pawns and AI

- **Player-owned roamers aren't hostile to anything.** `Pawn.ThreatDisabledBecauseNonAggressiveRoamer` makes a player-owned animal with `race.roamMtbDays` non-hostile until it has recently fought, so `Thing.HostileTo(Thing)` is false. In any effect a player's animal can trigger, use `HostilityUtility.IsEnemyOf`, which also checks against the caster's faction. Vanilla's `CompAbilityEffect_OnlyTargetHostiles` has the same problem.
- Enemy-faction animals flee instead of fighting. Test animal AI against manhunters.
- `JobGiver_Manhunter` only checks abilities when it picks a job, and melee jobs last 420-900 ticks, so an animal that starts out of an ability's range may rarely use it.
- The AI casts the first castable ability in its list, so an earlier long-range ability can starve a later one.
- Body size shrinks with youth. Anything that compares sizes (knockback, for example) gives random results with randomly aged pawns, so spawn adults in tests.
- Summary health can stay at 100% after a hit that removes a minor part such as a tail. Count injuries and missing parts too.

## Ideology

- **The ideoligion screen lists precepts by exact class.** `IdeoUIUtility.DoPrecepts` draws each section with a filter such as `p.preceptClass == typeof(Precept_Animal)`, so a precept of a custom class shows nowhere. Add a section with a postfix that calls the private `DoPreceptsInt` through the publicizer (Saddlebound does; the call works at runtime on Waylith).
- **Don't subclass `Precept_Animal` for anything other than venerated animals.** Vanilla treats every `Precept_Animal` as one (`Ideo.IsVeneratedAnimal`). Extend `Precept_ThingDef` instead.
- Precepts with `defaultSelectionWeight` 0 (the default) are never picked by the per-issue pass of `IdeoFoundation.RandomizePrecepts`, and `countsTowardsPreceptLimit` false keeps them out of the impact pass. Add them yourself in a postfix, as vanilla adds venerated animals.
- `rimworld/click_ui_target` on an "Add ..." button in the ideoligion editor (vanilla's "Add animal..." too) doesn't open its menu, so test a precept worker's choices in a scenario instead.

## Abilities

- `Ability.StartCooldown(0)` leaves `CanCast` false until the next tick.
- A location jump is refused when the caster is inside rock.
- Explosions spread over several ticks, and spray projectiles land one after another, so effects often aren't visible on the tick of the cast.
- Overrides of protected game methods (`Projectile.Impact`, `PawnFlyer.RespawnPawn`) must be `public override`, because the publicizer makes the base public.

## Visuals

- Motes aren't listed with the map's other things. To test that a mote appears, keep a reference to it in the mod.
- The base game's motes and rings grow several cells wide, which fills the screen over a crowd. Make smaller copies for effects that show on many pawns.
- A thing drawn in the same cell as a pawn can be hidden underneath it. Land thrown objects one cell back towards the thrower.

- **Pure black draws nothing in UI boxes.** On Waylith, a solid box of colour (0, 0, 0) is invisible at any alpha, through `Widgets.DrawBoxSolid` or `WhiteTex` tinted by `GUI.color`. Use near-black, such as (0.05, 0.05, 0.06).
- **Finding vanilla textures.** They are packed, so they can't be listed on disk. `ordo/list_textures` lists a folder by texture name, and `ordo/textures_exist` checks exact paths. The game's own paths are also UTF-16 string literals in `Assembly-CSharp.dll`, readable with a short perl extraction.
- **Buildings that hold things tick in the normal list.** `TickManager.TickListFor` puts every `IThingHolder` in `tickListNormal`, whatever its `tickerType`, and `Thing.DoTick` gives one with `tickerType` Rare its `TickRare` only on `IsHashIntervalTick(250)` (Long: 2000). So it does get one rare tick in 250; the hash check isn't a bug. When such a building never ticks, look for a mod that keeps it out of the tick lists (Performance Esmolas does, for outfit stands and bookcases; Tweaks' `EsmolasTickingContainers`).
