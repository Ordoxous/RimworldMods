using System.Linq;
using System.Threading.Tasks;
using AutoSurgeryPolicy;
using RimWorld;
using Verse;

namespace Ordo.BridgeTools.Scenarios;

// HemogenExtractedMarker: a hemogen extraction leaves the "hemogen extracted" hediff for a day, so a surgery policy can leave
// its blood loss alone. The extraction is the recipe's own ApplyOnPawn, and the policy the one the marker was made for, run
// through Auto Surgery Policy's ProcessPawn.
public static partial class TweaksScenarios
{
    private static HediffDef HemogenMarker => DefDatabase<HediffDef>.GetNamedSilentFail("Ordo_HemogenExtracted");

    private static void SetBloodLoss(
        Pawn pawn,
        float severity
    )
    {
        var loss = pawn.health.hediffSet.GetFirstHediffOfDef(HediffDefOf.BloodLoss);
        if (loss != null)
            pawn.health.RemoveHediff(loss);
        if (severity <= 0f)
            return;
        loss = HediffMaker.MakeHediff(HediffDefOf.BloodLoss, pawn);
        loss.Severity = severity;
        pawn.health.AddHediff(loss);
    }

    private static void ExtractHemogen(
        ScenarioContext context,
        Pawn pawn
    ) =>
        RecipeDefOf.ExtractHemogenPack.Worker.ApplyOnPawn(pawn, null, context.Colonist(2, 0), [], null);

    private static void ClearHemogen(
        ScenarioContext context,
        Pawn pawn
    )
    {
        SetBloodLoss(pawn, 0f);
        if (HemogenMarker != null && pawn.health.hediffSet.GetFirstHediffOfDef(HemogenMarker) is { } marker)
            pawn.health.RemoveHediff(marker);
        foreach (var pack in context.Map.listerThings.ThingsOfDef(ThingDefOf.HemogenPack).ToList())
            pack.Destroy();
    }

    private static Task HemogenExtractionMarks(
        ScenarioContext context
    )
    {
        var pawn = context.Colonist(0, 0);
        context.Check("the hemogen extracted hediff exists", HemogenMarker != null);
        if (HemogenMarker == null)
            return Task.CompletedTask;

        Hediff Marker() => pawn.health.hediffSet.GetFirstHediffOfDef(HemogenMarker);
        try
        {
            SetBloodLoss(pawn, 0.5f);
            ExtractHemogen(context, pawn);
            context.Check("an extraction that finds too little blood leaves no marker", Marker() == null);

            SetBloodLoss(pawn, 0f);
            ExtractHemogen(context, pawn);
            var loss = pawn.health.hediffSet.GetFirstHediffOfDef(HediffDefOf.BloodLoss)?.Severity ?? 0f;
            context.Check($"an extraction leaves 45% blood loss ({loss:F2})", loss is > 0.44f and < 0.46f);
            context.Check("an extraction leaves the marker", Marker() != null);
            if (Marker() == null)
                return Task.CompletedTask;

            // Without a bleeding wound, blood loss falls 1/3000 every 60 ticks
            var timer = Marker().TryGetComp<HediffComp_Disappears>();
            var untilHarmless = (loss - 0.15f) * 3000f * 60f;
            context.Check($"the marker ({timer.ticksToDisappear} ticks) outlasts the blood loss that affects the pawn ({untilHarmless:F0})",
                timer.ticksToDisappear > untilHarmless);

            timer.ticksToDisappear = 100;
            SetBloodLoss(pawn, 0f);
            ExtractHemogen(context, pawn);
            context.Check("a second extraction starts the day again, on one marker",
                pawn.health.hediffSet.hediffs.Count(hediff => hediff.def == HemogenMarker) == 1
                && Marker().TryGetComp<HediffComp_Disappears>().ticksToDisappear > untilHarmless);

            Marker().TryGetComp<HediffComp_Disappears>().ticksToDisappear = 0;
            context.Check("the marker goes when its time is up", Marker().ShouldRemove);
        }
        finally
        {
            ClearHemogen(context, pawn);
        }

        return Task.CompletedTask;
    }

    // Item: a hemogen pack; blood loss 15-100%; and an OR group: no marker, or blood loss 50-100%
    private static Task AutoSurgeryHemogenMarker(
        ScenarioContext context
    )
    {
        var recipe = DefDatabase<RecipeDef>.GetNamedSilentFail("BloodTransfusion");
        var manager = Current.Game.GetComponent<AutoSurgeryManager>();
        if (recipe == null || manager == null || HemogenMarker == null)
        {
            context.Fail($"BloodTransfusion ({recipe != null}), the AutoSurgeryManager ({manager != null}) or the marker ({HemogenMarker != null}) is missing");
            return Task.CompletedTask;
        }

        var pawn = context.Colonist(0, 0);
        pawn.drafter.Drafted = false;
        var policy = new SurgeryPolicy(-4244, "Ordo test: transfusions");
        var rule = new SurgeryRule { label = "Transfuse", recipe = recipe, minHealth = 0f, intervalValue = 1f, intervalUnit = IntervalUnit.Hours };
        void Group(
            bool or,
            params SurgeryCondition[] conditions
        )
        {
            var group = new SurgeryConditionGroup { isOrGroup = or };
            group.conditions.AddRange(conditions);
            rule.conditionGroups.Add(group);
        }

        Group(false, new SurgeryCondition { type = ConditionType.Item, itemDef = ThingDefOf.HemogenPack });
        Group(false, new SurgeryCondition { type = ConditionType.BloodLossRange, minBloodLoss = 0.15f });
        Group(true,
            new SurgeryCondition { type = ConditionType.ForbiddenHediff, hediffDef = HemogenMarker },
            new SurgeryCondition { type = ConditionType.BloodLossRange, minBloodLoss = 0.5f });
        policy.rules.Add(rule);

        void Expect(
            string when,
            bool expected
        )
        {
            // A fresh rule each time, so the interval never holds it back
            rule.uniqueID = System.Guid.NewGuid().ToString();
            pawn.BillStack.Clear();
            var keys = manager.lastExecutedTicks.Keys.ToHashSet();
            AutoSurgeryWorker.ProcessPawn(pawn, policy, manager, Find.TickManager.TicksGame);
            var ordered = pawn.BillStack.Bills.Any(bill => bill.recipe == recipe);
            pawn.BillStack.Clear();
            foreach (var key in manager.lastExecutedTicks.Keys.Where(key => !keys.Contains(key)).ToList())
                manager.lastExecutedTicks.Remove(key);
            context.Check($"{when}: a transfusion was {(ordered ? "" : "not ")}ordered", ordered == expected);
        }

        try
        {
            context.Place(ThingDefOf.HemogenPack, 3, 0, stackCount: 5);
            SetBloodLoss(pawn, 0.1f);
            Expect("wounded to 10%", false);
            SetBloodLoss(pawn, 0.16f);
            Expect("wounded to 16%", true);
            SetBloodLoss(pawn, 0.45f);
            Expect("wounded to 45%", true);

            SetBloodLoss(pawn, 0f);
            ExtractHemogen(context, pawn);
            Expect("just farmed", false);
            SetBloodLoss(pawn, 0.2f);
            Expect("farmed, recovered to 20%", false);
            SetBloodLoss(pawn, 0.55f);
            Expect("farmed, then wounded to 55%", true);

            pawn.health.RemoveHediff(pawn.health.hediffSet.GetFirstHediffOfDef(HemogenMarker));
            SetBloodLoss(pawn, 0.2f);
            Expect("wounded to 20% once the marker is gone", true);
        }
        finally
        {
            pawn.BillStack.Clear();
            ClearHemogen(context, pawn);
        }

        return Task.CompletedTask;
    }
}
