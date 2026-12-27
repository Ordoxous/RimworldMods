# WallCabinets

Wall-mounted versions of Vanilla Furniture Expanded - Production's six workbench cabinets (drug, fabrication, kitchen sink, machining, smithing, tailor), matching Vanilla Gravship Expanded's wall tool cabinet (`VGE_WallToolCabinet`). XML and textures only; the DLL the build makes is empty.

Needs Odyssey, Vanilla Expanded Framework, VFE Production and Vanilla Gravship Expanded - Chapter 1.

## Design

- `Defs/WallCabinets.xml`: `Ordo_WallCabinetBase` holds everything the six share, copied from how VGE builds its cabinet: a wall attachment in the floor cell in front of the wall, drawn 0.9 cells over onto it.
- Links come from VEF's `FacilityExtension`. `copyLinksFrom` gives a wall cabinet every workbench its floor cabinet has once defs are loaded, modded benches included. `equivalentToFacility` makes the two share one limit per workbench (2, or 1 for the sink).
- Stats follow what VGE did to the vanilla tool cabinet: 70 hit points, 2000 work, about 75% of the materials, half the mass, 2 more construction skill, and the Compact workspaces research on top of the floor cabinet's own. The bonus is the floor cabinet's 10%.
- `Patches/Compatibility.xml`:
  - Dubs Bad Hygiene: the sink is a plumbed `Building_basin`, as VFE Production makes its floor one. Pawns use it from its own cell, since the cell beyond is often a workbench.
  - Progression: Production: the fabrication and machining cabinets need the research it gives the floor ones.
  - Better Architect Menu: moved to the category it puts VGE's wall tool cabinet in.
- Textures are drawn by `tools/make_textures.py` (needs Pillow), from scratch: no art from VFE or VGE is in the mod. The outlines sit where VGE's do in its 128x128 textures, so the same draw offsets work.

## Testing

Scenarios are in `tools/BridgeTools/Scenarios/WallCabinetsScenarios.cs`: `setup` (links, limits, bonus and textures against the floor cabinets), `place` (only on walls, one to a wall face, comes down with the wall), `link` (the same bonus as the floor cabinet, one shared limit whichever is built first), `compat` (the three mods above; a colonist washes at the sink with piped water).

| Profile | Adds |
|---|---|
| `wallcabinets`, `wallcabinets-headless` | the required mods only |
| `wallcabinets-extras`, `wallcabinets-extras-headless` | Dubs Bad Hygiene, Progression: Production, Better Architect Menu |

Results: 2026-12-27, 7 of 7 pass. Checked on screen on all four sides of a wall beside VGE's cabinet.

- In Bad Hygiene, a fixture replaces the pipe in its own cell as it spawns, but a pipe spawned onto a fixture logs an error. Tests must lay pipes first; the game's own placement rules already refuse the second.

## Open questions

- Dark Ages: Medieval Tools' 2x1 tool stands and VFE's filing cabinet could get wall versions the same way.
