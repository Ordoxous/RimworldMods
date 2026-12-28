using System.Threading.Tasks;
using RimWorld;
using Verse;
using Verse.AI;

namespace Ordo.BridgeTools.Scenarios;

// SharedInteractionSpots: two stonecutter's tables facing each other over one cell may be placed only with the setting on. Then
// two mech rechargers, whose jobs reserve only the recharger, share a spot: while one mech charges, a second isn't offered the
// other recharger, can have it once the first is done, and takes it from the first when the player orders it to.
public static partial class TweaksScenarios
{
    private static async Task SharedSpotsPlacement(
        ScenarioContext context,
        bool on
    )
    {
        var def = Thing(context, "TableStonecutter");
        if (def == null)
            return;

        var first = context.Build(def, 0, 0);
        var center = context.Cell(0, -2);
        context.Check("the two tables would share a spot",
            ThingUtility.InteractionCellWhenAt(def, center, Rot4.South, context.Map) == first.InteractionCell);
        await WithSetting("SharedInteractionSpots", on ? "true" : "false", () =>
        {
            var report = GenConstruct.CanPlaceBlueprintAt(def, center, Rot4.South, context.Map);
            context.Check($"sharing the spot is {(on ? "allowed" : "refused")} (accepted: {report.Accepted}, {report.Reason})", report.Accepted == on);
            var blocking = GenConstruct.CanPlaceBlueprintAt(def, context.Cell(0, -1), Rot4.South, context.Map);
            context.Check("a table on top of the spot is still refused", !blocking.Accepted);
            return Task.CompletedTask;
        });
    }

    private static async Task SharedSpotsOneAtATime(
        ScenarioContext context,
        bool on
    )
    {
        var mechanitor = context.Mechanitor(-8, 0);
        var user = context.ControlledMech("Mech_Lifter", mechanitor, -4, 1);
        var other = context.ControlledMech("Mech_Lifter", mechanitor, 5, 1);
        var south = await FreeCharger(context, user, 0, 0);
        // Spawned after the battery, so it connects by itself too
        var north = (Building_MechCharger)context.Build(south.def, 0, 2, Rot4.South);
        await context.Until("the north recharger is powered", () => north.CanPawnChargeCurrently(other), 300, 30);
        context.Check($"the rechargers share a spot: {south.InteractionCell}, {north.InteractionCell}", south.InteractionCell == north.InteractionCell);
        user.needs.energy.CurLevel = 5f;
        other.needs.energy.CurLevel = 5f;
        // Only the test's own orders move the second mech
        other.jobs.StartJob(JobMaker.MakeJob(JobDefOf.Wait, 60000), JobCondition.InterruptForced);

        await WithSetting("SharedInteractionSpots", on ? "true" : "false", async () =>
        {
            context.Check("the second mech can have the north recharger while both are free", other.CanReserve(north));
            user.jobs.StartJob(JobMaker.MakeJob(JobDefOf.MechCharge, south), JobCondition.InterruptForced);
            await context.Until("the first mech charges at the south recharger", () => south.CurrentlyChargingMech == user, 1000);

            context.Check($"with it in use, the other recharger is {(on ? "taken" : "free")}", other.CanReserve(north) != on);
            var offered = JobGiver_GetEnergy_Charger.GetClosestCharger(other, other, forced: false);
            context.Check($"the second mech is offered {(on ? "none" : "the other")} (got: {offered})", offered == (on ? null : north));
            context.Check("the first mech keeps its own recharger", user.CanReserve(south));

            var order = JobMaker.MakeJob(JobDefOf.MechCharge, north);
            order.playerForced = true;
            other.jobs.StartJob(order, JobCondition.InterruptForced);
            await context.Until("the second mech charges at the north recharger when ordered to", () => north.CurrentlyChargingMech == other, 1000);
            context.Check($"the first mech {(on ? "stopped" : "goes on")} charging (at the south one: {south.CurrentlyChargingMech})",
                south.CurrentlyChargingMech == (on ? null : user));

            other.jobs.StartJob(JobMaker.MakeJob(JobDefOf.Wait, 60000), JobCondition.InterruptForced);
            user.jobs.StartJob(JobMaker.MakeJob(JobDefOf.Wait, 60000), JobCondition.InterruptForced);
            context.Check("with nobody using either, both are free again", other.CanReserve(north) && other.CanReserve(south));
        });
    }
}
