using System.Linq;
using System.Threading.Tasks;
using AutoSurgeryPolicy;
using RimWorld;
using Verse;

namespace Ordo.BridgeTools.Scenarios;

// AutoSurgeryImmunity: Auto Surgery Policy's "Req Hediff" stops counting a hediff the pawn is fully immune to. A colonist
// with a wound infection on a leg, and a one-rule policy that administers penoxycyline (Core's stand-in for a modded
// antibiotic; the patch doesn't look at the recipe) with "Req Hediff: wound infection". The mod's own ProcessPawn, which
// its hourly check runs for each pawn, decides whether to order it. Its types stay inside method bodies, so BridgeTools
// still loads without it.
public static partial class TweaksScenarios
{
    private const string AutoSurgeryId = "tlupatac.AutoSurgeryPolicy";

    private const string AutoSurgeryKey = "AutoSurgeryImmuneHediffs";

    // A policy whose only rule orders a recipe under this condition
    private static (SurgeryPolicy, SurgeryRule) AutoSurgeryRule(int id, string label, RecipeDef recipe, SurgeryCondition condition)
    {
        var group = new SurgeryConditionGroup();
        group.conditions.Add(condition);
        var policy = new SurgeryPolicy(id, "Ordo test: " + label);
        var rule = new SurgeryRule { label = label, recipe = recipe, minHealth = 0f, intervalValue = 1f, intervalUnit = IntervalUnit.Hours };
        rule.conditionGroups.Add(group);
        policy.rules.Add(rule);
        return (policy, rule);
    }

    // Whether the rule orders its recipe for this pawn now. A fresh rule each time, so the interval never holds it back: its key
    // is the rule's new uniqueID
    private static bool AutoSurgeryOrders(Pawn pawn, SurgeryPolicy policy, SurgeryRule rule, AutoSurgeryManager manager)
    {
        rule.uniqueID = System.Guid.NewGuid().ToString();
        pawn.BillStack.Clear();
        var keys = manager.lastExecutedTicks.Keys.ToHashSet();
        AutoSurgeryWorker.ProcessPawn(pawn, policy, manager, Find.TickManager.TicksGame);
        var ordered = pawn.BillStack.Bills.Any(bill => bill.recipe == rule.recipe);
        pawn.BillStack.Clear();
        foreach (var key in manager.lastExecutedTicks.Keys.Where(key => !keys.Contains(key)).ToList())
            manager.lastExecutedTicks.Remove(key);
        return ordered;
    }

    // Orders with the infection not yet immune, not at full immunity, and with the setting off orders at full immunity too
    private static Task AutoSurgeryImmunityScenario(
        ScenarioContext context,
        bool on,
        string key = AutoSurgeryKey
    ) =>
        WithSetting(key, on ? "true" : "false", () =>
        {
            var recipe = DefDatabase<RecipeDef>.GetNamedSilentFail("Administer_Penoxycyline");
            var manager = Current.Game.GetComponent<AutoSurgeryManager>();
            if (recipe == null || manager == null)
            {
                context.Fail($"Administer_Penoxycyline ({recipe != null}) or the AutoSurgeryManager ({manager != null}) is missing");
                return Task.CompletedTask;
            }

            var pawn = context.Colonist(0, 0);
            pawn.drafter.Drafted = false;
            var leg = pawn.RaceProps.body.AllParts.First(part => part.def == BodyPartDefOf.Leg);
            var infection = pawn.health.AddHediff(HediffDefOf.WoundInfection, leg);
            infection.Severity = 0.3f;
            pawn.health.immunity.TryAddImmunityRecord(HediffDefOf.WoundInfection, null);
            var record = pawn.health.immunity.GetImmunityRecord(HediffDefOf.WoundInfection);

            var condition = new SurgeryCondition { type = ConditionType.RequiredHediff, hediffDef = HediffDefOf.WoundInfection };
            var (policy, rule) = AutoSurgeryRule(-4242, "Antibiotics", recipe, condition);

            bool Orders() => AutoSurgeryOrders(pawn, policy, rule, manager);

            try
            {
                context.Check($"the pawn has an immunity record for the infection ({record != null})", record != null);
                if (record == null)
                    return Task.CompletedTask;

                record.immunity = 0.5f;
                context.Check("at 50% immunity, Req Hediff is met", AutoSurgeryWorker.CheckSingleConditionMet(pawn, condition));
                context.Check("at 50% immunity, the rule orders antibiotics", Orders());

                record.immunity = 1f;
                context.Check($"the infection reads fully immune ({infection.TryGetComp<HediffComp_Immunizable>()?.FullyImmune})",
                    infection.TryGetComp<HediffComp_Immunizable>()?.FullyImmune == true);
                context.Check($"at full immunity, Req Hediff is {(on ? "not met" : "still met (setting off)")}",
                    AutoSurgeryWorker.CheckSingleConditionMet(pawn, condition) != on);
                context.Check($"at full immunity, the rule {(on ? "orders nothing" : "still orders antibiotics (setting off)")}", Orders() != on);

                // A severity range still filters as the mod has it, and other hediffs are untouched
                condition.useSeverityRange = true;
                condition.minSeverity = 0.5f;
                record.immunity = 0.5f;
                context.Check("a severity range the infection is outside of still isn't met", !AutoSurgeryWorker.CheckSingleConditionMet(pawn, condition));
                condition.useSeverityRange = false;
                var forbid = new SurgeryCondition { type = ConditionType.ForbiddenHediff, hediffDef = HediffDefOf.WoundInfection };
                record.immunity = 1f;
                context.Check("Forbid Hediff still sees an immune infection", !AutoSurgeryWorker.CheckSingleConditionMet(pawn, forbid));
            }
            finally
            {
                pawn.BillStack.Clear();
            }

            return Task.CompletedTask;
        });
}
