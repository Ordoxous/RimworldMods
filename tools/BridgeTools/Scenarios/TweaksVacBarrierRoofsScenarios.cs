using System.Threading.Tasks;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Ordo.BridgeTools.Scenarios;

// VacBarrierRoofs: a passenger shuttle ready to launch, and a landing area beside it, under each kind of roof in turn. Vanilla
// Gravship Expanded's vac barrier roof lets both through with the setting on, and blocks them with it off (Complementary
// Odyssey's roof check, the bug). Either way its own vac roof lets them through and an ordinary roof blocks them.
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
                CheckRoof(gravshipRoof, blocks: !on);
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
}
