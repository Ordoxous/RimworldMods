using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace Ordo.BridgeTools.Scenarios;

public static class WallCabinetsScenarios
{
    // Suites: "setup" for the defs, "place" for hanging them, "link" for the bonus, "compat" for other mods
    public static readonly List<Scenario> All = new()
    {
        new("setup_no_load_errors", "setup", context => LoadErrors.Check(context, "Ordo.WallCabinets")),
        new("setup_defs_match_floor_cabinets", "setup", DefsMatch),
        new("place_only_on_walls", "place", OnlyOnWalls),
        new("link_same_bonus_as_floor_cabinet", "link", SameBonus),
        new("link_shares_limit_with_floor_cabinet", "link", SharesLimit),
        new("compat_sink_is_plumbed", "compat", SinkIsPlumbed, requiresMod: "dubwise.dubsbadhygiene"),
        new("compat_better_architect_category", "compat", ArchitectCategory, requiresMod: "ferny.betterarchitect"),
        new("compat_progression_research", "compat", ProgressionResearch, requiresMod: "ferny.progressionproduction")
    };

    private static readonly (string Name, string Bench)[] Cabinets =
    {
        ("Drug", "DrugLab"),
        ("Fabrication", "FabricationBench"),
        ("KitchenSink", "ElectricStove"),
        ("Machining", "TableMachining"),
        ("Smithy", "ElectricSmithy"),
        ("Tailor", "ElectricTailoringBench")
    };

    private static ThingDef Def(
        string defName
    ) => DefDatabase<ThingDef>.GetNamed(defName);

    private static ThingDef WallDef(
        string name
    ) => Def($"Ordo_Wall{name}Cabinet");

    private static ThingDef FloorDef(
        string name
    ) => Def($"VFE_{name}Cabinet");

    private static List<Thing> LinksOf(
        Thing bench
    ) => bench.TryGetComp<CompAffectedByFacilities>().LinkedFacilitiesListForReading;

    private static float SpeedOf(
        Thing bench
    ) => bench.GetStatValue(StatDefOf.WorkTableWorkSpeedFactor, cacheStaleAfterTicks: 0);

    // A wall with the cabinet hung on its south side
    private static Building Hang(
        ScenarioContext context,
        ThingDef cabinet,
        int x,
        int z
    )
    {
        context.Build(ThingDefOf.Wall, x, z + 1);
        return context.Build(cabinet, x, z, Rot4.North);
    }

    private static Task DefsMatch(
        ScenarioContext context
    )
    {
        foreach (var (name, _) in Cabinets)
        {
            var (wall, floor) = (WallDef(name), FloorDef(name));
            var (wallComp, floorComp) = (wall.GetCompProperties<CompProperties_Facility>(), floor.GetCompProperties<CompProperties_Facility>());
            var missing = floorComp.linkableBuildings.Except(wallComp.linkableBuildings ?? new List<ThingDef>()).Select(def => def.defName).ToList();
            context.Check($"{wall.defName} serves every bench {floor.defName} does; missing {missing.ToCommaList()}", missing.Count == 0);
            context.Check($"{wall.defName} has {floor.defName}'s limit; {wallComp.maxSimultaneous}", wallComp.maxSimultaneous == floorComp.maxSimultaneous);
            var stat = StatDefOf.WorkTableWorkSpeedFactor;
            context.Check($"{wall.defName} has {floor.defName}'s bonus",
                Mathf.Approximately(wallComp.statOffsets.GetStatOffsetFromList(stat), floorComp.statOffsets.GetStatOffsetFromList(stat)));
            foreach (var rotation in Rot4.AllRotations)
            {
                context.Check($"{wall.defName} has a texture facing {rotation.ToStringHuman()}",
                    wall.graphic.MatAt(rotation).mainTexture is { } texture && texture != BaseContent.BadTex);
            }
            context.Check($"{wall.defName} has its menu icon", wall.uiIcon != null && wall.uiIcon != BaseContent.BadTex);
        }
        return Task.CompletedTask;
    }

    private static Task OnlyOnWalls(
        ScenarioContext context
    )
    {
        context.Build(ThingDefOf.Wall, 0, 1);
        foreach (var (name, _) in Cabinets)
        {
            var def = WallDef(name);
            AcceptanceReport At(
                int x,
                Rot4 rotation
            ) => GenConstruct.CanPlaceBlueprintAt(def, context.Cell(x, 0), rotation, context.Map);

            var onWall = At(0, Rot4.North);
            context.Check($"{def.defName} hangs on a wall: {onWall.Reason}", onWall.Accepted);
            context.Check($"{def.defName} can't face away from the wall", !At(0, Rot4.South).Accepted);
            context.Check($"{def.defName} can't stand free", !At(5, Rot4.North).Accepted);
        }

        var hung = context.Build(WallDef("Tailor"), 0, 0, Rot4.North);
        context.Check("pawns can stand in a hung cabinet's cell", hung.Position.Standable(context.Map));
        context.Check("two cabinets can't share one wall face",
            !GenConstruct.CanPlaceBlueprintAt(WallDef("Drug"), hung.Position, Rot4.North, context.Map).Accepted);
        (hung.Position + IntVec3.North).GetEdifice(context.Map).Destroy();
        context.Check("a cabinet comes down with its wall", !hung.Spawned);
        return Task.CompletedTask;
    }

    private static Task SameBonus(
        ScenarioContext context
    )
    {
        foreach (var (name, benchName) in Cabinets)
        {
            var bench = context.Build(Def(benchName), 0, 0);
            var bare = SpeedOf(bench);

            var floor = context.Build(FloorDef(name), 0, 3);
            var withFloor = SpeedOf(bench);
            floor.Destroy();

            var wall = Hang(context, WallDef(name), 0, 3);
            var withWall = SpeedOf(bench);
            context.Check($"{wall.def.defName} links to {benchName}", LinksOf(bench).Contains(wall));
            context.Check($"{wall.def.defName} speeds {benchName} up as the floor one does; {bare} bare, {withFloor} floor, {withWall} wall",
                withWall > bare && Mathf.Approximately(withWall, withFloor));

            (wall.Position + IntVec3.North).GetEdifice(context.Map).Destroy();
            if (wall.Spawned)
                wall.Destroy();
            bench.Destroy();
        }
        return Task.CompletedTask;
    }

    private static Task SharesLimit(
        ScenarioContext context
    )
    {
        foreach (var (name, benchName) in Cabinets)
        {
            var limit = WallDef(name).GetCompProperties<CompProperties_Facility>().maxSimultaneous;
            foreach (var floorFirst in new[] { true, false })
            {
                var bench = context.Build(Def(benchName), 0, 0);
                var built = new List<Thing>();
                void Floors()
                {
                    for (var i = 0; i < limit; i++)
                        built.Add(context.Build(FloorDef(name), -4 + 3 * i, 3));
                }
                void Walls()
                {
                    for (var i = 0; i < limit; i++)
                        built.Add(Hang(context, WallDef(name), -4 + 3 * i, -4));
                }

                if (floorFirst)
                {
                    Floors();
                    Walls();
                }
                else
                {
                    Walls();
                    Floors();
                }

                var links = LinksOf(bench).Count(built.Contains);
                context.Check($"{benchName} takes {limit} {name} cabinets in all, {(floorFirst ? "floor" : "wall")} ones built first; has {links}", links == limit);

                foreach (var cabinet in built.Where(thing => thing.Spawned))
                {
                    var support = (cabinet.Position + IntVec3.North).GetEdifice(context.Map);
                    cabinet.Destroy();
                    if (support?.def == ThingDefOf.Wall)
                        support.Destroy();
                }
                bench.Destroy();
            }
        }
        return Task.CompletedTask;
    }

    // Bad Hygiene's types aren't referenced here, so this compares with the floor sink, which VFE Production plumbs
    private static async Task SinkIsPlumbed(
        ScenarioContext context
    )
    {
        var (wall, floor) = (WallDef("KitchenSink"), FloorDef("KitchenSink"));
        context.Check($"the wall sink is the floor sink's class; {wall.thingClass}", wall.thingClass == floor.thingClass && wall.thingClass != typeof(Building));
        foreach (var comp in floor.comps.Where(comp => comp.GetType().Namespace == "DubsBadHygiene"))
            context.Check($"the wall sink has {comp.GetType().Name}", wall.comps.Any(own => own.GetType() == comp.GetType()));
        context.Check("the wall sink needs plumbing research", wall.researchPrerequisites.Any(project => project.defName == "Plumbing"));

        // A full tower, piped to where the sink goes. Bad Hygiene's fixtures replace the pipe in their own cell as they're built
        var tower = context.Build(Def("WaterTowerS"), 0, -7);
        for (var z = -5; z <= 0; z++)
            context.Build(Def("sewagePipeStuff"), 0, z);
        var sink = Hang(context, wall, 0, 0);
        context.Check($"pawns use it from its own cell; {sink.InteractionCell}", sink.InteractionCell == sink.Position);
        context.Check("the sink replaces the pipe in its cell", sink.Position.GetThingList(context.Map).All(thing => thing.def.defName != "sewagePipeStuff"));
        var storage = tower.AllComps.First(comp => comp.GetType().Name == "CompWaterStorage");
        var stored = storage.GetType().GetField("WaterStorage");
        stored.SetValue(storage, 100f);
        await context.Step(10);

        var pawn = context.Colonist(4, 0);
        pawn.drafter.Drafted = false;
        var hygiene = pawn.needs.AllNeeds.First(need => need.def.defName == "Hygiene");
        hygiene.CurLevel = 0.3f;
        pawn.jobs.StartJob(JobMaker.MakeJob(DefDatabase<JobDef>.GetNamed("washHands"), sink), JobCondition.InterruptForced);
        await context.Until("a colonist washes at the sink, standing in its cell", () => pawn.Position == sink.Position && hygiene.CurLevel > 0.35f, 1500);
        context.Check($"washing used the tower's water; {stored.GetValue(storage)} of 100 left", (float)stored.GetValue(storage) < 100f);
    }

    private static Task ArchitectCategory(
        ScenarioContext context
    )
    {
        var category = Def("VGE_WallToolCabinet").designationCategory;
        foreach (var (name, _) in Cabinets)
            context.Check($"{name} is beside VGE's wall tool cabinet in {category?.defName}; {WallDef(name).designationCategory?.defName}", WallDef(name).designationCategory == category);
        return Task.CompletedTask;
    }

    private static Task ProgressionResearch(
        ScenarioContext context
    )
    {
        foreach (var (name, _) in Cabinets)
        {
            var missing = FloorDef(name).researchPrerequisites.Except(WallDef(name).researchPrerequisites).Select(project => project.defName).ToList();
            context.Check($"{name} needs the floor cabinet's research; missing {missing.ToCommaList()}", missing.Count == 0);
        }
        return Task.CompletedTask;
    }
}
