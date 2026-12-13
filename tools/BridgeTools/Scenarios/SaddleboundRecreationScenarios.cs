using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using GiddyUp;
using HarmonyLib;
using Ordo.Saddlebound;
using RimWorld;
using Verse;
using Verse.AI;

namespace Ordo.BridgeTools.Scenarios;

// The pleasure ride recreation. The giver is called directly rather than waiting on the game's joy roll, and its jobs
// are started as the think tree would start them.
public static partial class SaddleboundScenarios
{
    private static IssueDef RidingIssue => DefDatabase<IssueDef>.GetNamed("Ordo_Riding");

    private static JoyGiver_PleasureRide RideGiver => (JoyGiver_PleasureRide)SaddleboundDefOf.Ordo_PleasureRideGiver.Worker;

    // A neutral culture: no Riding precept and no preferred mounts. Disposing puts them back.
    private static IDisposable Neutral(
        Pawn colonist
    )
    {
        var riding = PreceptSwap.Clear(colonist.Ideo, RidingIssue);
        var preferred = PreceptSwap.Clear(colonist.Ideo, PreferredMountsIssue);
        return new Restore(() =>
        {
            preferred.Dispose();
            riding.Dispose();
        });
    }

    // Why the giver would refuse, for failure messages
    private static string WhyNoRide(
        Pawn pawn
    )
    {
        var reasons = new List<string>();
        var outside = new System.Text.StringBuilder();
        if (!JoyUtility.EnjoyableOutsideNow(pawn, outside))
        {
            reasons.Add($"not enjoyable outside now ({outside}; outdoor {pawn.Map.mapTemperature.OutdoorTemp:F0}C, "
                + $"comfortable {pawn.ComfortableTemperatureRange()}, weather {pawn.Map.weatherManager.curWeather.defName})");
        }

        if (PawnUtility.WillSoonHaveBasicNeed(pawn))
        {
            reasons.Add("will soon have a basic need");
        }

        if (JoyGiver_PleasureRide.ThreatOnMap(pawn.Map))
        {
            reasons.Add("a threat on the map");
        }

        if (!JoyGiver_PleasureRide.TryFindRoute(pawn, out _))
        {
            reasons.Add("no route");
        }

        if (pawn.Drafted)
        {
            reasons.Add("drafted");
        }

        if (!GiddyUpAdapter.CanEverRide(pawn))
        {
            reasons.Add("can't ever ride");
        }

        if (JoyGiver_PleasureRide.PreceptChanceFactor(pawn) <= 0f)
        {
            reasons.Add("the ideoligion dislikes riding");
        }

        if (JoyGiver_PleasureRide.BestMount(pawn) == null)
        {
            reasons.Add("no mount");
        }

        return reasons.Count == 0 ? "none found" : string.Join(", ", reasons);
    }

    private static GameConditionDef _mildDef;

    // Fair weather, and outdoor temperature in the middle of the pawn's comfortable range, so the test map's climate
    // doesn't decide whether a ride is enjoyable. A game condition offsets the temperature; disposing ends it and
    // puts the weather back.
    private static IDisposable FairWeather(
        Pawn pawn
    )
    {
        var map = pawn.Map;
        var weather = map.weatherManager;
        var oldWeather = weather.curWeather;
        var oldLastWeather = weather.lastWeather;
        weather.curWeather = WeatherDefOf.Clear;
        weather.lastWeather = WeatherDefOf.Clear;

        _mildDef ??= new GameConditionDef
        {
            defName = "Ordo_TestMildWeather",
            label = "mild weather (test)",
            conditionClass = typeof(GameCondition_TemperatureOffset),
        };
        var condition = (GameCondition_TemperatureOffset)GameConditionMaker.MakeCondition(_mildDef, GenDate.TicksPerDay);
        var range = pawn.ComfortableTemperatureRange();
        condition.tempOffset = (range.min + range.max) / 2f - map.mapTemperature.OutdoorTemp;
        map.gameConditionManager.RegisterCondition(condition);

        // The tile's outdoor temperature is cached, with condition offsets in it, for a while
        Find.World.tileTemperatures.ClearCaches();

        return new Restore(() =>
        {
            condition.End();
            Find.World.tileTemperatures.ClearCaches();
            weather.curWeather = oldWeather;
            weather.lastWeather = oldLastWeather;
        });
    }

    // The rider's needs topped up, so a passing need doesn't stop the ride, and recreation low so joy can rise
    private static void ReadyToRide(
        Pawn rider
    )
    {
        rider.needs.food.CurLevelPercentage = 1f;
        rider.needs.rest.CurLevelPercentage = 1f;
        rider.needs.joy.CurLevel = 0.2f;

        // Stage colonists spawn drafted
        rider.drafter.Drafted = false;
    }

    // Calls the giver and starts its job, with the ride it queues. Returns the first job, or null.
    private static Job GiveRide(
        Pawn rider
    )
    {
        rider.jobs.ClearQueuedJobs();
        var job = RideGiver.TryGiveJob(rider);
        if (job != null)
        {
            rider.jobs.StartJob(job, JobCondition.InterruptForced);
        }

        return job;
    }

    private static async Task PleasureRideMountsAndRides(
        ScenarioContext context
    )
    {
        var rider = context.Colonist(0, 0);
        var horse = Horse(context, 2, 0);
        using var _ = Neutral(rider);
        using var fair = FairWeather(rider);
        ReadyToRide(rider);

        var job = GiveRide(rider);
        if (job == null)
        {
            context.Fail($"the giver gave no job; reasons: {WhyNoRide(rider)}");
            return;
        }

        context.Check($"the first job is Giddy-Up's Mount, not {job.def.defName}", job.def == GiddyUpAdapter.MountJobDef);
        context.Check("on the horse", job.targetA.Pawn == horse);
        var queued = rider.jobs.jobQueue.FirstOrDefault()?.job;
        context.Check($"the ride is queued after it, not {queued?.def.defName ?? "nothing"}", queued?.def == SaddleboundDefOf.Ordo_PleasureRide);

        if (!await context.Until("the rider mounts and starts riding",
                () => GiddyUpAdapter.IsMounted(rider) && rider.CurJobDef == SaddleboundDefOf.Ordo_PleasureRide, 3000))
        {
            context.Fail($"the rider is on {rider.CurJobDef?.defName}, mounted: {GiddyUpAdapter.IsMounted(rider)}");
            return;
        }

        var joyBefore = rider.needs.joy.CurLevel;
        var start = rider.Position;
        await context.Step(600);
        context.Check($"still riding after 600 ticks: on {rider.CurJobDef?.defName}, mounted: {GiddyUpAdapter.IsMounted(rider)}",
            rider.CurJobDef == SaddleboundDefOf.Ordo_PleasureRide && GiddyUpAdapter.IsMounted(rider) && GiddyUpAdapter.MountOf(rider) == horse);
        context.Check($"recreation rose: {joyBefore:F3} -> {rider.needs.joy.CurLevel:F3}", rider.needs.joy.CurLevel > joyBefore);
        context.Check($"the rider moved from {start} (now {rider.Position})", rider.Position != start);
        context.Check($"the joy kind is riding, not {SaddleboundDefOf.Ordo_PleasureRide.joyKind?.defName}",
            SaddleboundDefOf.Ordo_PleasureRide.joyKind == (MountOwnershipAdapter.Active
                ? DefDatabase<JoyKindDef>.GetNamed(MountOwnershipAdapter.JoyKindDefName)
                : SaddleboundDefOf.Ordo_RidingJoy));
        context.Check("the tracker counts it as riding", RidingTracker.Instance.TicksSinceRide(rider) == 0);
        context.Check("Giddy-Up allows the job mounted", SaddleboundDefOf.Ordo_PleasureRide.HasModExtension<CanDoMounted>());
    }

    private static Task PleasureRideDislikedNever(
        ScenarioContext context
    )
    {
        var rider = context.Colonist(0, 0);
        Horse(context, 2, 0);
        using var _ = Neutral(rider);
        using var fair = FairWeather(rider);
        ReadyToRide(rider);

        context.Check($"neutral, the giver gives a ride; reasons if not: {WhyNoRide(rider)}", RideGiver.TryGiveJob(rider) != null);
        rider.jobs.ClearQueuedJobs();

        using var disliked = Use(rider, "Ordo_Riding_Disliked");
        context.Check("with Riding: Disliked, it never does", RideGiver.TryGiveJob(rider) == null);
        context.Check("and its chance is 0", RideGiver.GetChance(rider) == 0f);

        using (Use(rider, "Ordo_Riding_Essential"))
        {
            var neutralChance = SaddleboundDefOf.Ordo_PleasureRideGiver.baseChance;
            context.Check($"with Riding: Essential, its chance is doubled: {RideGiver.GetChance(rider)} vs {neutralChance}",
                Math.Abs(RideGiver.GetChance(rider) - 2f * neutralChance) < 0.001f);
        }

        rider.jobs.ClearQueuedJobs();
        return Task.CompletedTask;
    }

    private static Task PleasureRideSkipsUnfitMount(
        ScenarioContext context
    )
    {
        var rider = context.Colonist(0, 0);
        var hungry = Horse(context, 1, 0);
        var notAllowed = Horse(context, 0, 1);
        var tired = Horse(context, -1, 0);
        using var _ = Neutral(rider);
        ReadyToRide(rider);

        hungry.needs.food.CurLevelPercentage = 0.1f;
        tired.needs.rest.CurLevelPercentage = 0.1f;
        notAllowed.GetExtendedPawnData().automount = ExtendedPawnData.Automount.False;

        var picked = JoyGiver_PleasureRide.BestMount(rider);
        context.Check($"with only unfit horses nearby, none of them is picked (picked {picked?.LabelShort ?? "none"})",
            picked != hungry && picked != tired && picked != notAllowed);

        var fit = Horse(context, 6, 0);
        picked = JoyGiver_PleasureRide.BestMount(rider);
        context.Check($"a fit horse further away is picked (picked {picked?.LabelShort ?? "none"})", picked == fit);
        return Task.CompletedTask;
    }

    private static Task PleasureRidePrefersPreferred(
        ScenarioContext context
    )
    {
        var rider = context.Colonist(0, 0);
        var horse = Horse(context, 2, 0);
        var camel = context.Spawn(LesserKind, -2, 0, PawnMode.Trained);
        using var _ = Neutral(rider);

        using (Prefer(rider, LesserKind))
        {
            var picked = JoyGiver_PleasureRide.BestMount(rider);
            context.Check($"preferring dromedaries, the dromedary is picked (picked {picked?.LabelShort ?? "none"})", picked == camel);
        }

        using (Prefer(rider, MountKind))
        {
            var picked = JoyGiver_PleasureRide.BestMount(rider);
            context.Check($"preferring horses, the horse is picked (picked {picked?.LabelShort ?? "none"})", picked == horse);
        }

        return Task.CompletedTask;
    }

    private static async Task PleasureRideHostilesStop(
        ScenarioContext context
    )
    {
        var rider = context.Colonist(0, 0);
        Horse(context, 2, 0);
        using var _ = Neutral(rider);
        using var fair = FairWeather(rider);
        ReadyToRide(rider);

        if (GiveRide(rider) == null)
        {
            context.Fail($"the giver gave no job; reasons: {WhyNoRide(rider)}");
            return;
        }

        if (!await context.Until("the ride starts", () => rider.CurJobDef == SaddleboundDefOf.Ordo_PleasureRide, 3000))
        {
            return;
        }

        var enemy = context.Spawn("Megascarab", 14, 14, PawnMode.Manhunter);
        context.Check("the manhunter counts as a threat", JoyGiver_PleasureRide.ThreatOnMap(rider.Map));
        await context.Until("the ride ends", () => rider.CurJobDef != SaddleboundDefOf.Ordo_PleasureRide, 600, 50);
        context.Check("with a threat on the map, the giver gives nothing", RideGiver.TryGiveJob(rider) == null);
        enemy.Destroy();
        rider.jobs.ClearQueuedJobs();
    }

    // Mount Ownership's assigned mount wins over a nearer one, and a mount assigned to someone else is left alone
    private static Task PleasureRideMountOwnership(
        ScenarioContext context
    )
    {
        var rider = context.Colonist(0, 0);
        var other = context.Colonist(0, 4);
        var near = Horse(context, 1, 0);
        var assigned = Horse(context, 8, 0);
        using var _ = Neutral(rider);

        var component = AccessTools.Property(AccessTools.TypeByName("CompanionMounts.BondedMountUtility"), "Component")?.GetValue(null);
        var assign = component == null
            ? null
            : AccessTools.Method(component.GetType(), "AssignMount", [typeof(Pawn), typeof(Pawn)]);
        if (assign == null)
        {
            context.Fail("Mount Ownership's AssignMount wasn't found");
            return Task.CompletedTask;
        }

        context.Check("the adapter bound Mount Ownership", MountOwnershipAdapter.Bound);
        assign.Invoke(component, [assigned, rider]);
        context.Check("the adapter reads the assignment", MountOwnershipAdapter.AssignedRider(assigned) == rider);
        var picked = JoyGiver_PleasureRide.BestMount(rider);
        context.Check($"the assigned horse is picked over a nearer one (picked {picked?.LabelShort ?? "none"})", picked == assigned);

        assign.Invoke(component, [near, other]);
        picked = JoyGiver_PleasureRide.BestMount(other);
        context.Check($"the other colonist picks their own horse (picked {picked?.LabelShort ?? "none"})", picked == near);
        context.Check("the ride's joy kind is Mount Ownership's joyriding",
            SaddleboundDefOf.Ordo_PleasureRide.joyKind?.defName == MountOwnershipAdapter.JoyKindDefName);
        return Task.CompletedTask;
    }
}
