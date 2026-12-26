using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using HarmonyLib;
using Ordo.DisallowedZone;
using RimWorld;
using Verse;
using Verse.AI;
using ZoneComp = Ordo.DisallowedZone.DisallowedZone;
using ZonePatches = Ordo.DisallowedZone.Patches;

namespace Ordo.BridgeTools.Scenarios;

// The zone is a map component, not a thing on the stage, so every scenario clears it in a finally.
public static class DisallowedZoneScenarios
{
    // Suites: "setup" for defs and patches, "area" for what pawns may use, "ai" for pawns acting on it, "path" for routes
    public static readonly List<Scenario> All = new()
    {
        new("setup_patches_and_designators", "setup", PatchesAndDesignators),
        new("area_unrestricted_pawns", "area", UnrestrictedPawns),
        new("area_restricted_pawns_follow_changes", "area", RestrictedPawnsFollowChanges),
        new("area_toggle_needs_cells", "area", ToggleNeedsCells),
        new("area_covered_whole_area_stays_restricted", "area", CoveredWholeArea),
        new("state_visibility_icon_only_while_on", "state player", VisibilityIconOnlyWhileOn),
        new("state_off_zone_drawn_grey", "state player", OffZoneDrawnGrey),
        new("state_cleared_zone_resumes_when_painted", "state", ClearedZoneResumes),
        new("state_off_alert_with_hostiles", "state player", OffAlertWithHostiles),
        new("ai_pawns_leave_zone", "ai", PawnsLeaveZone),
        new("ai_job_in_zone_interrupted", "ai", JobInZoneInterrupted),
        new("ai_hauling_skips_zone", "ai", HaulingSkipsZone),
        new("path_routes_around_zone", "path", RoutesAroundZone),
        new("path_grid_changes_between_jobs", "path area", PathGridChangesBetweenJobs),
        new("mechs_respect_zone", "mechs area", MechsRespectZone, requiresMod: Biotech),
        new("mechs_leave_zone", "mechs ai", MechsLeaveZone, requiresMod: Biotech),
        new("mechs_hauling_skips_zone", "mechs ai", MechHaulingSkipsZone, requiresMod: Biotech),
        new("mechs_downed_in_zone_not_fetched", "mechs ai", DownedMechInZoneNotFetched, requiresMod: Biotech + "," + Tweaks),
        new("mechs_downed_in_zone_near_insects", "mechs ai", DownedMechNearInsects, requiresMod: Biotech + "," + Tweaks)
    };

    private const string Biotech = "ludeon.rimworld.biotech";
    private const string Tweaks = "ordo.tweaks";

    private static ZoneComp ZoneOf(
        ScenarioContext context
    ) => ZoneComp.For(context.Map);

    // Paints a rectangle of the zone, relative to the site
    private static void Paint(
        ScenarioContext context,
        int x1,
        int z1,
        int x2,
        int z2
    )
    {
        var zone = ZoneOf(context);
        for (var x = x1; x <= x2; x++)
            for (var z = z1; z <= z2; z++)
                zone.Set(context.Cell(x, z), true);
    }

    private static void Reset(
        ScenarioContext context
    )
    {
        var zone = ZoneOf(context);
        zone.SetActive(false);
        foreach (var cell in context.Map.AllCells)
            zone.Set(cell, false);
    }

    private static Task PatchesAndDesignators(
        ScenarioContext context
    )
    {
        context.Check("the map has a DisallowedZone component", ZoneOf(context) != null);

        var getter = AccessTools.PropertyGetter(typeof(Pawn_PlayerSettings), nameof(Pawn_PlayerSettings.EffectiveAreaRestrictionInPawnCurrentMap));
        var owners = Harmony.GetPatchInfo(getter)?.Postfixes.Select(patch => patch.owner).ToList() ?? new List<string>();
        context.Check($"the effective area getter has the mod's postfix; owners: [{string.Join(", ", owners)}]", owners.Contains("Ordo.DisallowedZone"));

        var dataForArea = AccessTools.Method(typeof(AreaSource), nameof(AreaSource.DataForArea));
        context.Check("AreaSource.DataForArea has the mod's prefix",
            Harmony.GetPatchInfo(dataForArea)?.Prefixes.Any(patch => patch.owner == "Ordo.DisallowedZone") == true);

        var zoneTab = DefDatabase<DesignationCategoryDef>.GetNamed("Zone");
        var classes = zoneTab.specialDesignatorClasses ?? new List<System.Type>();
        context.Check("the Zone tab has the expand, clear and toggle designators",
            classes.Contains(typeof(Designator_DisallowedZoneExpand))
            && classes.Contains(typeof(Designator_DisallowedZoneClear))
            && classes.Contains(typeof(Designator_DisallowedZoneToggle)));
        context.Check("the toggle key binding loaded", KeyBindings.Ordo_ToggleDisallowedZone != null);
        context.Check("the toggle icon loaded", Textures.Toggle != null && Textures.Toggle != BaseContent.BadTex);
        return Task.CompletedTask;
    }

    private static Task UnrestrictedPawns(
        ScenarioContext context
    )
    {
        try
        {
            var colonist = context.Worker(-14, -14, WorkTypeDefOf.Hauling);
            var animal = context.Spawn("Husky", -13, -14, PawnMode.Tamed);
            Paint(context, -6, -16, -1, 16);
            var inside = context.Cell(-4, -11);
            var outside = context.Cell(4, -11);

            context.Check("while off, the zone doesn't restrict anyone", inside.InAllowedArea(colonist) && inside.InAllowedArea(animal));
            context.Check("while off, the colonist's effective area is still unrestricted",
                colonist.playerSettings.EffectiveAreaRestrictionInPawnCurrentMap == null);

            ZoneOf(context).SetActive(true);
            context.Check("while on, an unrestricted colonist may not use the zone", !inside.InAllowedArea(colonist) && inside.IsForbidden(colonist));
            context.Check("while on, an unrestricted colonist may use cells outside it", outside.InAllowedArea(colonist));
            context.Check("while on, a tamed animal may not use the zone", inside.IsForbidden(animal));

            colonist.drafter.Drafted = true;
            context.Check("a drafted colonist ignores the zone", !inside.IsForbidden(colonist));
            colonist.drafter.Drafted = false;

            ZoneOf(context).SetActive(false);
            context.Check("switched off, the colonist may use the zone again", inside.InAllowedArea(colonist) && !inside.IsForbidden(colonist));
        }
        finally
        {
            Reset(context);
        }
        return Task.CompletedTask;
    }

    private static Task RestrictedPawnsFollowChanges(
        ScenarioContext context
    )
    {
        Area_Allowed area = null;
        try
        {
            context.Check("made an allowed area", context.Map.areaManager.TryMakeNewAllowed(out area));
            for (var x = -16; x <= 4; x++)
                for (var z = -16; z <= 16; z++)
                    area[context.Cell(x, z)] = true;
            var colonist = context.Worker(-14, -14, WorkTypeDefOf.Hauling);
            colonist.playerSettings.AreaRestrictionInPawnCurrentMap = area;
            Paint(context, -6, -16, -1, 16);
            ZoneOf(context).SetActive(true);

            var effective = colonist.playerSettings.EffectiveAreaRestrictionInPawnCurrentMap as EffectiveArea;
            context.Check("the colonist's effective area is the mod's", effective != null && effective.BaseArea == area);
            context.Check("the effective area keeps the area's label", effective?.Label == area.Label);
            context.Check("in the area and outside the zone is allowed", context.Cell(-11, -11).InAllowedArea(colonist));
            context.Check("in the area and in the zone is not", !context.Cell(-4, -11).InAllowedArea(colonist));
            context.Check("outside the area is still not allowed", !context.Cell(9, -11).InAllowedArea(colonist));

            area[context.Cell(9, -11)] = true;
            context.Check("painting the pawn's area while on takes effect", context.Cell(9, -11).InAllowedArea(colonist));
            ZoneOf(context).Set(context.Cell(-11, -11), true);
            context.Check("growing the zone while on takes effect", !context.Cell(-11, -11).InAllowedArea(colonist));
            ZoneOf(context).Set(context.Cell(-4, -11), false);
            context.Check("shrinking the zone while on takes effect", context.Cell(-4, -11).InAllowedArea(colonist));

            area.Invert();
            context.Check("inverting the pawn's area while on takes effect",
                context.Cell(12, -11).InAllowedArea(colonist) && !context.Cell(-14, -10).InAllowedArea(colonist));

            area.Delete();
            area = null;
            var afterDelete = colonist.playerSettings.EffectiveAreaRestrictionInPawnCurrentMap as EffectiveArea;
            context.Check("with the area deleted, the colonist is unrestricted minus the zone",
                afterDelete != null && afterDelete.BaseArea == null && !context.Cell(-3, -11).InAllowedArea(colonist) && context.Cell(12, -11).InAllowedArea(colonist));
        }
        finally
        {
            area?.Delete();
            Reset(context);
        }
        return Task.CompletedTask;
    }

    private static Task ToggleNeedsCells(
        ScenarioContext context
    )
    {
        try
        {
            var zone = ZoneOf(context);
            zone.SetActive(true);
            context.Check("an empty zone can't be switched on", !zone.Active);

            Paint(context, -6, -6, -6, -6);
            zone.SetActive(true);
            context.Check("a painted zone can be switched on", zone.Active && ZoneComp.ActiveZones.Contains(zone));

            zone.Set(context.Cell(-6, -6), false);
            context.Check("clearing the last cell switches it off", !zone.Active && !ZoneComp.ActiveZones.Contains(zone));
        }
        finally
        {
            Reset(context);
        }
        return Task.CompletedTask;
    }

    // Vanilla's seek-allowed-area job giver walks them out, as it would for a pawn outside its area
    private static async Task PawnsLeaveZone(
        ScenarioContext context
    )
    {
        try
        {
            var colonist = context.Worker(-4, 0, WorkTypeDefOf.Hauling);
            var animal = context.Spawn("Husky", -3, 0, PawnMode.Tamed);
            Paint(context, -8, -4, 1, 4);
            var zone = ZoneOf(context);
            zone.SetActive(true);

            await context.Until("the colonist and the animal walk out of the zone",
                () => !zone[colonist.Position] && !zone[animal.Position], 1500);
            if (zone[colonist.Position] || zone[animal.Position])
                context.Fail($"still inside: {Stage.Describe(colonist)}; {Stage.Describe(animal)}");
        }
        finally
        {
            Reset(context);
        }
    }

    // As vanilla ends a job when a pawn's area changes, switching the zone on ends jobs that target it
    private static async Task JobInZoneInterrupted(
        ScenarioContext context
    )
    {
        try
        {
            var colonist = context.Worker(-14, -14, WorkTypeDefOf.Hauling);
            Paint(context, 4, -16, 9, 16);
            var target = context.Cell(6, -14);
            var job = JobMaker.MakeJob(JobDefOf.Goto, target);
            colonist.jobs.StartJob(job, JobCondition.InterruptForced);
            await context.Step(2);
            context.Check("the colonist set off for the cell", colonist.CurJob == job);

            ZoneOf(context).SetActive(true);
            context.Check($"switching the zone on ended the job: {Stage.Describe(colonist)}", colonist.CurJob != job);
        }
        finally
        {
            Reset(context);
        }
    }

    private static async Task HaulingSkipsZone(
        ScenarioContext context
    )
    {
        Zone_Stockpile stockpile = null;
        try
        {
            stockpile = new Zone_Stockpile(StorageSettingsPreset.DefaultStockpile, context.Map.zoneManager);
            context.Map.zoneManager.RegisterZone(stockpile);
            for (var x = -16; x <= -13; x++)
                for (var z = -16; z <= -13; z++)
                    stockpile.AddCell(context.Cell(x, z));

            var colonist = context.Worker(-11, -11, WorkTypeDefOf.Hauling);
            var inZone = context.Place(ThingDefOf.Steel, 4, 4, stackCount: 10);
            var outside = context.Place(ThingDefOf.Steel, -6, 4, stackCount: 10);
            Paint(context, 1, 1, 7, 7);
            ZoneOf(context).SetActive(true);

            await context.Until("the colonist hauls the steel outside the zone", () => stockpile.ContainsCell(outside.PositionHeld) && outside.Spawned, 3000);
            await context.Step(600);
            context.Check($"the steel in the zone wasn't touched: {Stage.Describe(colonist)}", inZone.Spawned && inZone.Position == context.Cell(4, 4));

            ZoneOf(context).SetActive(false);
            await context.Until("switched off, the steel in the zone gets hauled", () => !inZone.Spawned || stockpile.ContainsCell(inZone.PositionHeld), 3000);
        }
        finally
        {
            Reset(context);
            stockpile?.Delete(false);
        }
    }

    // Vanilla charges extra for path cells outside a pawn's area, so routes go around the zone when there's a way. The path
    // finder reuses its cost grids until it gathers a change to the map's path data, at most once a tick, so each check comes a
    // tick after the change; a zone edit the path finder isn't told about would leave the old grid in use.
    private static async Task RoutesAroundZone(
        ScenarioContext context
    )
    {
        try
        {
            var colonist = context.Worker(-11, -11, WorkTypeDefOf.Hauling);
            // A wall of zone across the whole site
            Paint(context, -1, -16, 1, 16);
            var zone = ZoneOf(context);
            var destination = context.Cell(12, -11);

            int ZoneCellsOnPath()
            {
                using var path = context.Map.pathFinder.FindPathNow(colonist.Position, destination, colonist);
                if (!path.Found)
                {
                    context.Fail("no path found");
                    return -1;
                }
                return path.NodesReversed.Count(cell => zone[cell]);
            }

            var off = ZoneCellsOnPath();
            context.Check($"switched off, the route goes straight through the zone ({off} zone cells)", off > 0);

            zone.SetActive(true);
            await context.Step(1);
            var closed = ZoneCellsOnPath();
            context.Check($"switched on with no way around, the route still crosses the zone ({closed} zone cells)", closed > 0);

            // Clear a gap at the top: the route now goes around through it
            for (var z = 11; z <= 16; z++)
                for (var x = -1; x <= 1; x++)
                    zone.Set(context.Cell(x, z), false);
            await context.Step(1);
            var gap = ZoneCellsOnPath();
            context.Check($"with a gap cleared, the route goes around the zone ({gap} zone cells)", gap == 0);
        }
        finally
        {
            Reset(context);
        }
    }

    // The path finder's jobs read an effective area's grid on other threads until its next tick. So a change to the zone or
    // the area waits for it to gather its data, and deleting the area leaves the grid's memory in place
    private static async Task PathGridChangesBetweenJobs(
        ScenarioContext context
    )
    {
        Area_Allowed area = null;
        try
        {
            context.Check("made an allowed area", context.Map.areaManager.TryMakeNewAllowed(out area));
            for (var x = -16; x <= 4; x++)
                for (var z = -16; z <= 16; z++)
                    area[context.Cell(x, z)] = true;
            var colonist = context.Worker(-14, -14, WorkTypeDefOf.Hauling);
            colonist.playerSettings.AreaRestrictionInPawnCurrentMap = area;
            Paint(context, -6, -16, -1, 11);
            var zone = ZoneOf(context);
            zone.SetActive(true);
            var effective = colonist.playerSettings.EffectiveAreaRestrictionInPawnCurrentMap as EffectiveArea;
            context.Check("the colonist's effective area is the mod's", effective != null);
            if (effective == null)
                return;

            // A tick on, a path makes the path finder gather its data, once it has completed its jobs
            async Task Gather()
            {
                await context.Step(1);
                using var path = context.Map.pathFinder.FindPathNow(colonist.Position, context.Cell(-11, 14), colonist);
                context.Check("a path is found", path.Found);
            }

            bool InPathGrid(
                IntVec3 cell
            ) => effective.Bits.IsSet(context.Map.cellIndices.CellToIndex(cell));

            var painted = context.Cell(-11, -11);
            var outside = context.Cell(12, -11);
            await Gather();
            context.Check("the path finder's grid starts as the area minus the zone",
                InPathGrid(painted) && !InPathGrid(outside) && !InPathGrid(context.Cell(-4, -11)));

            zone.Set(painted, true);
            context.Check("a painted cell is closed to pawns at once", !painted.InAllowedArea(colonist));
            context.Check("but the grid running jobs may read isn't touched", InPathGrid(painted));
            await Gather();
            context.Check("the path finder has it once it gathers its data", !InPathGrid(painted));

            area.Invert();
            context.Check("an inverted area is in effect at once", outside.InAllowedArea(colonist));
            context.Check("and the grid waits for that too", !InPathGrid(outside));
            await Gather();
            context.Check("then follows", InPathGrid(outside));

            area.Delete();
            area = null;
            context.Check("deleting the area keeps the grid's memory for jobs still reading it", effective.Bits.IsCreated);
            await Gather();
        }
        finally
        {
            area?.Delete();
            Reset(context);
        }
    }

    // An overseen mech, with no allowed area of its own, gets the colony's area minus the zone like a colonist
    private static Task MechsRespectZone(
        ScenarioContext context
    )
    {
        try
        {
            var mechanitor = context.Mechanitor(-14, 14);
            var mech = context.ControlledMech("Mech_Lifter", mechanitor, -14, -14);
            Paint(context, -6, -16, -1, 16);
            var inside = context.Cell(-4, -11);
            ZoneOf(context).SetActive(true);

            var area = mech.playerSettings?.EffectiveAreaRestrictionInPawnCurrentMap;
            context.Check($"the mech's effective area is the mod's: {area?.GetType().Name ?? "none"}; respects areas {mech.playerSettings?.RespectsAllowedArea}",
                area is EffectiveArea);
            context.Check("the mech cares about forbidden cells", ForbidUtility.CaresAboutForbidden(mech, cellTarget: true));
            context.Check("the zone is forbidden to the mech", inside.IsForbidden(mech));
            context.Check("the path finder sees the mech's area", PathUtility.GetAllowedArea(mech) is EffectiveArea);
        }
        finally
        {
            Reset(context);
        }
        return Task.CompletedTask;
    }

    private static async Task MechsLeaveZone(
        ScenarioContext context
    )
    {
        try
        {
            var mechanitor = context.Mechanitor(-14, 14);
            var mech = context.ControlledMech("Mech_Lifter", mechanitor, -4, 0);
            Paint(context, -8, -4, 1, 4);
            var zone = ZoneOf(context);
            zone.SetActive(true);

            await context.Until("the mech walks out of the zone", () => !zone[mech.Position], 1500);
            if (zone[mech.Position])
                context.Fail($"still inside: {Stage.Describe(mech)}");
        }
        finally
        {
            Reset(context);
        }
    }

    private static async Task MechHaulingSkipsZone(
        ScenarioContext context
    )
    {
        Zone_Stockpile stockpile = null;
        try
        {
            stockpile = new Zone_Stockpile(StorageSettingsPreset.DefaultStockpile, context.Map.zoneManager);
            context.Map.zoneManager.RegisterZone(stockpile);
            for (var x = -16; x <= -13; x++)
                for (var z = -16; z <= -13; z++)
                    stockpile.AddCell(context.Cell(x, z));

            var mechanitor = context.Mechanitor(-14, 14);
            var mech = context.ControlledMech("Mech_Lifter", mechanitor, -11, -11);
            var inZone = context.Place(ThingDefOf.Steel, 4, 4, stackCount: 10);
            var outside = context.Place(ThingDefOf.Steel, -6, 4, stackCount: 10);
            Paint(context, 1, 1, 7, 7);
            ZoneOf(context).SetActive(true);

            await context.Until("the mech hauls the steel outside the zone", () => stockpile.ContainsCell(outside.PositionHeld) && outside.Spawned, 3000);
            await context.Step(600);
            context.Check($"the steel in the zone wasn't touched: {Stage.Describe(mech)}", inZone.Spawned && inZone.Position == context.Cell(4, 4));
        }
        finally
        {
            Reset(context);
            stockpile?.Delete(false);
        }
    }

    // Tweaks' downed-mech hauling and vanilla's haul-to-charger both start by walking to the mech, so neither may take one
    // lying in the zone
    private static async Task DownedMechInZoneNotFetched(
        ScenarioContext context
    )
    {
        Zone shutdownZone = null;
        try
        {
            var mech = TweaksScenarios.DownedMech(context, 0, 0);
            shutdownZone = TweaksScenarios.ShutdownZone(context, CellRect.CenteredOn(context.Cell(10, 0), 1).Cells);
            var hauler = context.Worker(-8, 0, WorkTypeDefOf.Hauling);
            Paint(context, -2, -3, 2, 3);
            ZoneOf(context).SetActive(true);

            context.Check("the mech is forbidden to the hauler", mech.IsForbidden(hauler));
            foreach (var def in DefDatabase<WorkGiverDef>.AllDefs)
            {
                if (def.Worker is not WorkGiver_Scanner scanner
                    || !(def.defName.Contains("Mech") && (def.defName.Contains("Haul") || def.defName.Contains("Carry"))))
                    continue;
                var job = scanner.HasJobOnThing(hauler, mech) ? scanner.JobOnThing(hauler, mech) : null;
                context.Check($"{def.defName} gives no job on the mech: {job?.def.defName ?? "none"}", job == null);
            }

            var start = mech.Position;
            await context.Step(1200);
            context.Check($"the mech wasn't moved: at {mech.PositionHeld}, hauler {Stage.Describe(hauler)}", mech.Spawned && mech.Position == start);
        }
        finally
        {
            Reset(context);
            shutdownZone?.Delete();
        }
    }

    // As in a game where a hive's insects downed lifters: the mechs lie in the zone around the hive, low on energy, with the
    // insects about. Neither a colonist nor another lifter may go in after them.
    private static async Task DownedMechNearInsects(
        ScenarioContext context
    )
    {
        Zone shutdownZone = null;
        var spawned = new List<Thing>();
        try
        {
            var mech = TweaksScenarios.DownedMech(context, 2, 8);
            mech.needs.energy.CurLevelPercentage = 0.1f;
            var lifter = context.ControlledMech("Mech_Lifter", mech.GetOverseer(), -10, -10);
            shutdownZone = TweaksScenarios.ShutdownZone(context, CellRect.CenteredOn(context.Cell(-12, 0), 1).Cells);
            var hauler = context.Worker(-8, 0, WorkTypeDefOf.Hauling);
            Paint(context, -3, 2, 16, 16);
            ZoneOf(context).SetActive(true);

            var hive = (Hive)ThingMaker.MakeThing(ThingDefOf.Hive);
            hive.SetFaction(Faction.OfInsects);
            GenSpawn.Spawn(hive, context.Cell(12, 12), context.Map);
            spawned.Add(hive);
            hive.GetComp<CompSpawnerPawn>()?.SpawnPawnsUntilPoints(150f);
            foreach (var pawn in hive.GetComp<CompSpawnerPawn>()?.spawnedPawns ?? new List<Pawn>())
                spawned.Add(pawn);
            context.Check($"the hive has insects: {spawned.Count - 1}", spawned.Count > 1);

            var jobs = new Dictionary<string, int>();
            for (var i = 0; i < 120; i++)
            {
                await context.Step(10);
                foreach (var pawn in new[] { hauler, lifter })
                {
                    if (pawn.CurJob is not { } job || pawn.Dead)
                        continue;
                    if (job.targetA.Thing == mech || job.targetB.Thing == mech || pawn.carryTracker?.CarriedThing == mech)
                    {
                        var key = $"{pawn.LabelShort}:{job.def.defName}:{job.workGiverDef?.defName ?? "no giver"}";
                        jobs[key] = jobs.TryGetValue(key, out var n) ? n + 1 : 1;
                    }
                }
            }
            context.Check($"no one took a job on the mech: [{string.Join(", ", jobs.Select(pair => $"{pair.Key} x{pair.Value}"))}]; mech at {mech.PositionHeld}",
                jobs.Count == 0);
        }
        finally
        {
            Reset(context);
            shutdownZone?.Delete();
            foreach (var thing in spawned)
                if (!thing.Destroyed)
                    thing.Destroy();
        }
    }

    // Vanilla treats an allowed area with no cells as no restriction, so a zone over all of a pawn's area must not leave its
    // effective area empty
    private static Task CoveredWholeArea(
        ScenarioContext context
    )
    {
        Area_Allowed area = null;
        try
        {
            context.Check("made an allowed area", context.Map.areaManager.TryMakeNewAllowed(out area));
            for (var x = 2; x <= 6; x++)
                for (var z = 2; z <= 6; z++)
                    area[context.Cell(x, z)] = true;
            var colonist = context.Worker(4, 4, WorkTypeDefOf.Hauling);
            colonist.playerSettings.AreaRestrictionInPawnCurrentMap = area;
            Paint(context, 0, 0, 8, 8);
            ZoneOf(context).SetActive(true);

            var inside = context.Cell(4, 4);
            context.Check($"a zone cell is forbidden to a pawn whose whole area is in the zone: in allowed area {inside.InAllowedArea(colonist)}",
                inside.IsForbidden(colonist));
            context.Check("a cell outside the zone is allowed, so the pawn can walk out", !context.Cell(-10, -10).IsForbidden(colonist));

            // An area with no cells is no restriction in vanilla; the zone must still apply
            foreach (var cell in area.ActiveCells.ToList())
                area[cell] = false;
            context.Check($"with the pawn's area emptied, the zone is still forbidden: in allowed area {inside.InAllowedArea(colonist)}",
                inside.IsForbidden(colonist) && !context.Cell(-10, -10).IsForbidden(colonist));
            context.Check("the path finder sees a restriction", PathUtility.GetAllowedArea(colonist) is EffectiveArea { TrueCount: > 0 });
        }
        finally
        {
            area?.Delete();
            Reset(context);
        }
        return Task.CompletedTask;
    }

    // The bottom-right icon only shows or hides the overlay, so it's shown only while the zone is on, with its own icon
    private static Task VisibilityIconOnlyWhileOn(
        ScenarioContext context
    )
    {
        try
        {
            var zone = ZoneOf(context);
            Paint(context, -6, -6, -2, -2);
            context.Check("a painted zone that's off has no icon", !ZonePatches.ShowsVisibilityIcon(zone));
            zone.SetActive(true);
            context.Check("switched on, it has the icon", ZonePatches.ShowsVisibilityIcon(zone));
            context.Check("the icon isn't the on/off button's", Textures.Visibility != Textures.Toggle && Textures.Visibility != BaseContent.BadTex);
            var tip = ZonePatches.VisibilityTip(zone);
            context.Check($"the tooltip says the zone is on and the overlay shown: '{tip}'", tip.Contains("is on") && tip.Contains("shown"));
            zone.Visible = false;
            context.Check("hidden, the tooltip says so", ZonePatches.VisibilityTip(zone).Contains("hidden"));
        }
        finally
        {
            ZoneOf(context).Visible = true;
            Reset(context);
        }
        return Task.CompletedTask;
    }

    // While a zone tool is selected the zone is drawn either way, so an off zone is grey and the tools say it's off
    private static Task OffZoneDrawnGrey(
        ScenarioContext context
    )
    {
        try
        {
            var zone = ZoneOf(context);
            Paint(context, -6, -6, -2, -2);
            var expand = new Designator_DisallowedZoneExpand();
            var clear = new Designator_DisallowedZoneClear();
            context.Check($"off, the overlay is grey: {zone.Color}", zone.Color == ZoneComp.OffColor);
            context.Check($"off, the tools say so: '{expand.Label}', '{clear.Label}'", expand.Label.Contains("(zone off)") && clear.Label.Contains("(zone off)"));
            zone.SetActive(true);
            context.Check($"on, the overlay is red: {zone.Color}", zone.Color == ZoneComp.ZoneColor);
            context.Check($"on, the tools' labels are plain: '{expand.Label}'", !expand.Label.Contains("(zone off)"));
        }
        finally
        {
            Reset(context);
        }
        return Task.CompletedTask;
    }

    // Clearing the last cell switches the zone off; painting it again switches it back on, unless the player switched it off
    private static Task ClearedZoneResumes(
        ScenarioContext context
    )
    {
        try
        {
            var zone = ZoneOf(context);
            var colonist = context.Worker(-14, -14, WorkTypeDefOf.Hauling);
            Paint(context, -6, -6, -5, -5);
            zone.SetActive(true);
            foreach (var cell in CellRect.FromLimits(context.Cell(-6, -6), context.Cell(-5, -5)).Cells)
                zone.Set(cell, false);
            context.Check("clearing the last cell switched it off, to resume", !zone.Active && zone.ResumesWhenPainted);
            zone.Set(context.Cell(4, 4), true);
            context.Check("painting a cell switched it back on", zone.Active && !zone.ResumesWhenPainted);
            context.Check("and the new cell is forbidden", context.Cell(4, 4).IsForbidden(colonist));

            zone.SetActive(false);
            zone.Set(context.Cell(4, 4), false);
            zone.Set(context.Cell(5, 5), true);
            context.Check("switched off by the player, painting leaves it off", !zone.Active && !zone.ResumesWhenPainted);

            zone.SetActive(true);
            zone.Set(context.Cell(5, 5), false);
            zone.SetActive(false);
            zone.Set(context.Cell(6, 6), true);
            context.Check("cleared out, then switched off by the player, painting leaves it off", !zone.Active);
        }
        finally
        {
            Reset(context);
        }
        return Task.CompletedTask;
    }

    // A painted zone that's off gets an alert while hostiles are about
    private static async Task OffAlertWithHostiles(
        ScenarioContext context
    )
    {
        try
        {
            var zone = ZoneOf(context);
            var maps = new List<Map>();
            Paint(context, -6, -6, -2, -2);
            context.Check("no hostiles, no alert", !Alert_DisallowedZoneOffWithHostiles.MapsWithZoneOff(maps).Contains(context.Map));

            var enemy = context.Spawn("Megascarab", 12, 12, PawnMode.Manhunter);
            await context.Step(1);
            context.Check($"a hostile on the map with the zone off raises it: {Stage.Describe(enemy)}",
                Alert_DisallowedZoneOffWithHostiles.MapsWithZoneOff(maps).Contains(context.Map));
            context.Check("the alert's text names the map", new Alert_DisallowedZoneOffWithHostiles().GetExplanation().ToString().Contains("Maps:"));

            zone.SetActive(true);
            context.Check("switched on, no alert", !Alert_DisallowedZoneOffWithHostiles.MapsWithZoneOff(maps).Contains(context.Map));
        }
        finally
        {
            Reset(context);
        }
    }
}
