using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AutoSurgeryPolicy;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Ordo.BridgeTools.Scenarios;

// AutoSurgeryPain: a "Pain Range" condition for Auto Surgery Policy, a ConditionType value the mod doesn't define (1000)
// that keeps its range in the blood loss fields. A colonist with a one-rule policy (administer penoxycyline, a stand-in
// for a painkiller; the condition doesn't look at the recipe) and "Pain Range: 15-100%", run through the mod's own
// ProcessPawn. Then the OR group's "add condition" menu, opened through the dialog's own method, to check the option is
// listed (or not, with the setting off) and adds the condition to that group.
public static partial class TweaksScenarios
{
    private const string AutoSurgeryPainKey = "AutoSurgeryPainRange";

    private const int PainRangeType = 1000;

    private static Task AutoSurgeryPainScenario(
        ScenarioContext context,
        bool on
    ) =>
        WithSetting(AutoSurgeryPainKey, on ? "true" : "false", () =>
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

            var condition = new SurgeryCondition { type = (ConditionType)PainRangeType, minBloodLoss = 0.15f, maxBloodLoss = 1f };
            var group = new SurgeryConditionGroup();
            group.conditions.Add(condition);
            var policy = new SurgeryPolicy(-4243, "Ordo test: painkillers");
            var rule = new SurgeryRule { label = "Painkiller", recipe = recipe, minHealth = 0f, intervalValue = 1f, intervalUnit = IntervalUnit.Hours };
            rule.conditionGroups.Add(group);
            policy.rules.Add(rule);

            bool Orders()
            {
                rule.uniqueID = System.Guid.NewGuid().ToString();
                pawn.BillStack.Clear();
                var keys = manager.lastExecutedTicks.Keys.ToHashSet();
                AutoSurgeryWorker.ProcessPawn(pawn, policy, manager, Find.TickManager.TicksGame);
                var ordered = pawn.BillStack.Bills.Any(bill => bill.recipe == recipe);
                pawn.BillStack.Clear();
                foreach (var key in manager.lastExecutedTicks.Keys.Where(key => !keys.Contains(key)).ToList())
                    manager.lastExecutedTicks.Remove(key);
                return ordered;
            }

            float Pain() => pawn.health.hediffSet.PainTotal;

            var dialog = new Dialog_ManageSurgeryPolicies(policy);
            try
            {
                // Conditions already made work with the setting off too, so these checks are the same either way
                context.Check($"without injuries the pawn has no pain ({Pain():F2})", Pain() < 0.15f);
                context.Check("without pain, Pain Range 15-100% isn't met", !AutoSurgeryWorker.CheckSingleConditionMet(pawn, condition));
                context.Check("without pain, the rule orders nothing", !Orders());

                var parts = pawn.RaceProps.body.AllParts
                    .Where(part => part.def == BodyPartDefOf.Leg || part.def == BodyPartDefOf.Arm || part.def == BodyPartDefOf.Shoulder)
                    .ToList();
                foreach (var part in parts)
                {
                    if (Pain() >= 0.3f)
                        break;
                    var cut = (Hediff_Injury)HediffMaker.MakeHediff(HediffDefOf.Cut, pawn, part);
                    cut.Severity = 8f;
                    pawn.health.AddHediff(cut, part);
                }

                context.Check($"cuts give the pawn at least 30% pain ({Pain():F2})", Pain() >= 0.3f);
                context.Check("in pain, Pain Range 15-100% is met", AutoSurgeryWorker.CheckSingleConditionMet(pawn, condition));
                context.Check("in pain, the rule orders", Orders());

                var described = ConditionDescriber.DescribeWithValue(pawn, condition);
                context.Check($"the condition reads as a pain range with its current value ({described})",
                    described.StartsWith("Pain %: 15-100%") && described.Contains(((int)(Pain() * 100f)).ToString()));

                var high = DefDatabase<HediffDef>.GetNamedSilentFail("GoJuiceHigh");
                if (high != null)
                {
                    pawn.health.AddHediff(high);
                    context.Check($"go-juice brings the pain under 15% ({Pain():F2})", Pain() < 0.15f);
                    context.Check("with go-juice working, the rule orders nothing", !Orders());
                }

                condition.minBloodLoss = 0f;
                condition.maxBloodLoss = 0.05f;
                context.Check($"a 0-5% range is met at {Pain():F2} pain only if that's in it",
                    AutoSurgeryWorker.CheckSingleConditionMet(pawn, condition) == Pain() <= 0.05f);

                // The OR group's menu, through the dialog's own (transpiled) method
                var orGroup = new SurgeryConditionGroup { isOrGroup = true };
                rule.conditionGroups.Add(orGroup);
                AccessTools.Method(typeof(Dialog_ManageSurgeryPolicies), "OpenConditionTypeSelector", [typeof(SurgeryConditionGroup)]).Invoke(dialog, [orGroup]);
                var menu = Find.WindowStack.Windows.OfType<FloatMenu>().LastOrDefault();
                var options = menu == null ? null : Traverse.Create(menu).Field("options").GetValue<List<FloatMenuOption>>();
                if (menu != null)
                    Find.WindowStack.TryRemove(menu, false);
                context.Check($"the OR group's menu opened ({options?.Count ?? 0} options)", options is { Count: > 0 });
                if (options == null)
                    return Task.CompletedTask;

                var labels = options.Select(option => option.Label).ToList();
                var bloodLoss = labels.IndexOf("ASP_BloodLossRange".Translate());
                var pain = labels.IndexOf("Pain Range");
                if (!on)
                {
                    context.Check("with the setting off, the menu has no Pain Range", pain < 0);
                    return Task.CompletedTask;
                }

                context.Check($"Pain Range comes right after Blood Loss Range ({bloodLoss}, {pain})", bloodLoss >= 0 && pain == bloodLoss + 1);
                if (pain < 0)
                    return Task.CompletedTask;
                options[pain].action();
                var added = orGroup.conditions.SingleOrDefault();
                context.Check($"choosing it adds a pain range to that group ({added?.type})",
                    added != null && (int)added.type == PainRangeType && added.minBloodLoss == 0.15f && added.maxBloodLoss == 1f);
            }
            finally
            {
                pawn.BillStack.Clear();
                foreach (var hediff in pawn.health.hediffSet.hediffs.Where(h => h is Hediff_Injury || h.def.defName == "GoJuiceHigh").ToList())
                    pawn.health.RemoveHediff(hediff);
            }

            return Task.CompletedTask;
        });
}
