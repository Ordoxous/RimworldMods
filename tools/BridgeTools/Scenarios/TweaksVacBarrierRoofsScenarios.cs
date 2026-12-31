using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Ordo.BridgeTools.Scenarios;

// VacBarrierRoofs: a passenger shuttle ready to launch, and a landing area beside it, under each kind of roof in turn. Vanilla
// Gravship Expanded's vac barrier roof lets both through with the setting on, and blocks them with it off (Complementary
// Odyssey's roof check, the bug). Either way its own vac roof lets them through and an ordinary roof blocks them. That is
// without VacBarrierRoofsNeedProjector, whose def extension alone lets ships through; with it, the setting changes nothing.
public static partial class TweaksScenarios
{
    private const string VacBarrierRoofsMods = "Ludeon.RimWorld.Odyssey,MrHydralisk.ComplementaryOdyssey,vanillaexpanded.gravship";

    private static async Task VacBarrierRoofsScenario(
        ScenarioContext context,
        bool on
    )
    {
        var map = context.Map;
        var shuttleDef = Thing(context, "PassengerShuttle");
        var gravshipRoof = DefDatabase<RoofDef>.GetNamedSilentFail("VGE_VacBarrierRoof");
        var odysseyRoof = DefDatabase<RoofDef>.GetNamedSilentFail("CO_VacRoof");
        context.Check("both mods' roofs exist", gravshipRoof != null && odysseyRoof != null);
        if (shuttleDef == null || gravshipRoof == null || odysseyRoof == null)
            return;

        var shuttle = context.Build(shuttleDef, 3, 0);
        var launchable = shuttle.TryGetComp<CompLaunchable>();
        TransporterUtility.InitiateLoading(new[] { shuttle.TryGetComp<CompTransporter>() });
        var underRoof = AccessTools.PropertyGetter(typeof(CompLaunchable), "AnyInGroupIsUnderRoof");
        var landingArea = new ShipLandingArea(CellRect.CenteredOn(context.Cell(-4, 0), 1), map);
        // The area reads what ground it needs from its first beacon (a stand-in: the building is Royalty's)
        landingArea.beacons.Add(new CompShipLandingBeacon { props = new CompProperties_ShipLandingBeacon() });
        var cells = CellRect.FromLimits(context.Cell(-6, -3), context.Cell(6, 3));
        string roofReason = "CommandLaunchGroupFailUnderRoof".Translate();

        void CheckRoof(RoofDef roof, bool blocks)
        {
            foreach (var cell in cells)
            {
                map.roofGrid.SetRoof(cell, roof);
            }

            var name = roof?.label ?? "no roof";
            var verb = blocks ? "blocks" : "doesn't block";
            context.Check($"{name} {verb} the launch", (bool)underRoof.Invoke(launchable, null) == blocks);
            context.Check($"{name} {(blocks ? "is" : "isn't")} the launch button's reason", (launchable.CanLaunch().Reason == roofReason) == blocks);
            landingArea.RecalculateBlockingThing();
            context.Check($"{name} {verb} the landing area", landingArea.BlockedByRoof == blocks);
            context.Check($"{name} {(blocks ? "covers" : "doesn't cover")} a building that needs open sky", RoofUtility.IsAnyCellUnderRoof(shuttle) == blocks);
        }

        try
        {
            await WithSetting("VacBarrierRoofs", on ? "true" : "false", () =>
            {
                CheckRoof(null, blocks: false);
                CheckRoof(gravshipRoof, blocks: false);
                WithoutProjectorExtension(gravshipRoof, () => CheckRoof(gravshipRoof, blocks: !on));
                CheckRoof(odysseyRoof, blocks: false);
                CheckRoof(RoofDefOf.RoofConstructed, blocks: true);
                return Task.CompletedTask;
            });
        }
        finally
        {
            // Taking Complementary Odyssey's roof off drops a gravlite panel on each cell, for the scenario's cleanup
            foreach (var cell in cells)
            {
                map.roofGrid.SetRoof(cell, null);
            }
        }
    }

    // The roof as it is with VacBarrierRoofsNeedProjector off, which otherwise takes a restart
    private static void WithoutProjectorExtension(
        RoofDef roof,
        System.Action run
    )
    {
        var extensions = roof.modExtensions;
        roof.modExtensions = extensions.Where(extension => !IsProjectorExtension(extension)).ToList();
        try
        {
            run();
        }
        finally
        {
            roof.modExtensions = extensions;
        }
    }

    private static bool IsProjectorExtension(DefModExtension extension)
    {
        return extension.GetType().FullName == "ComplementaryOdyssey.ComplementaryOdysseyDefModExtension";
    }

    // VacBarrierRoofsNeedProjector: a walled room, 5 wide, with a projector at its south end facing the 5x5 cells it covers.
    // Under Gravship Expanded's roof those cells are open to vacuum and count as outdoors, except while the projector has power.
    private static async Task VacBarrierRoofsNeedProjector(ScenarioContext context)
    {
        var map = context.Map;
        var projectorDef = Thing(context, "CO_VacBarrierProjector");
        var roof = DefDatabase<RoofDef>.GetNamedSilentFail("VGE_VacBarrierRoof");
        context.Check("the roof exists", roof != null);
        if (projectorDef == null || roof == null)
            return;

        var room = CellRect.FromLimits(context.Cell(-2, 0), context.Cell(2, 5));
        var covered = CellRect.FromLimits(context.Cell(-2, 1), context.Cell(2, 5));
        foreach (var cell in room.ExpandedBy(1).EdgeCells)
        {
            context.Place(ThingDefOf.Wall, cell.x - context.Cell(0, 0).x, cell.z - context.Cell(0, 0).z, ThingDefOf.Steel);
        }

        var projector = context.Build(projectorDef, 0, 0, Rot4.North);
        var power = projector.TryGetComp<CompPowerTrader>();
        try
        {
            foreach (var cell in room)
            {
                map.roofGrid.SetRoof(cell, covered.Contains(cell) ? roof : RoofDefOf.RoofConstructed);
            }

            (int vacuum, int open) Exposed()
            {
                var district = covered.CenterCell.GetDistrict(map);
                return (district.ExposedVacuumCount(1000), district.OpenRoofCountStopAt(1000));
            }

            async Task CheckPower(bool on, string when)
            {
                Stage.Power(projector, on);
                var expected = on ? 0 : covered.Area;
                // The projector looks at its power every 250 ticks, and a new map counts every cell as powered for a while
                await context.Until($"{when}, {expected} cells are exposed", () => Exposed() == (expected, expected), 1000);
                context.Check($"{when}, {expected} cells are exposed: {Exposed()}", Exposed() == (expected, expected));
            }

            await CheckPower(false, "without power");
            await CheckPower(true, "with power");
            var perCell = power.Props.PowerConsumption;
            context.Check($"every covered cell adds to the power use: {power.PowerOutput}", power.PowerOutput == -perCell * (covered.Area + 1));
            await CheckPower(false, "with power lost");

            WithoutProjectorExtension(roof, () =>
            {
                map.roofGrid.SetRoof(covered.CenterCell, null);
                map.roofGrid.SetRoof(covered.CenterCell, roof);
                context.Check($"with the setting off, the roof needs no power: {Exposed()}", Exposed().vacuum == 0);
            });
        }
        finally
        {
            foreach (var cell in room)
            {
                map.roofGrid.SetRoof(cell, null);
            }
        }
    }

    // The constructed vac roof is in no build menu, nor offered by the projector, which offers the roof area instead
    private static Task VacBarrierRoofsBuildMenu(ScenarioContext context)
    {
        const string area = "Designator_AreaBuildVacBarrierRoof";
        var projectorDef = Thing(context, "CO_VacBarrierProjector");
        var framing = Thing(context, "CO_VacRoofFraming");
        if (projectorDef == null || framing == null)
            return Task.CompletedTask;

        bool Builds(Gizmo gizmo) => gizmo is Designator_Build build && build.PlacingDef == framing
                                    || gizmo is Designator_Dropdown dropdown && dropdown.Elements.Any(Builds);

        var menu = DefDatabase<DesignationCategoryDef>.AllDefs.SelectMany(category => category.AllResolvedDesignators).ToList();
        context.Check("no build menu has the constructed vac roof", !menu.Any(Builds));
        context.Check("the build menu has the vac barrier roof area", menu.Any(designator => designator.GetType().Name == area));
        context.Check("the build menu has the projector", menu.Any(designator => designator is Designator_Build build && build.PlacingDef == projectorDef));
        context.Check("blueprints of the constructed vac roof in saves still load", framing.blueprintDef != null && framing.frameDef != null);

        var projector = context.Build(projectorDef, 0, 0, Rot4.North);
        List<Gizmo> gizmos = projector.GetGizmos().ToList();
        context.Check("the projector doesn't offer the constructed vac roof", !gizmos.Any(Builds));
        context.Check("the projector offers the vac barrier roof area once", gizmos.Count(gizmo => gizmo.GetType().Name == area) == 1);
        return Task.CompletedTask;
    }
}
