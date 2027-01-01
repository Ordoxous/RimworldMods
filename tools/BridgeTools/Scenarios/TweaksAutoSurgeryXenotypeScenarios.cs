using System.Linq;
using System.Threading.Tasks;
using AutoSurgeryPolicy;
using HarmonyLib;
using Ordo.Tweaks;
using RimWorld;
using Verse;

namespace Ordo.BridgeTools.Scenarios;

// AutoSurgeryXenotype: a "Xenotype" condition for Auto Surgery Policy (ConditionType 1001, the xenotype in hediffPartLabel),
// added from the mod's own menu, on a rule run through its ProcessPawn.
public static partial class TweaksScenarios
{
    private static Task AutoSurgeryXenotypeScenario(ScenarioContext context)
    {
        var recipe = DefDatabase<RecipeDef>.GetNamed("Administer_Penoxycyline");
        var manager = Current.Game.GetComponent<AutoSurgeryManager>();
        var pawn = context.Colonist(0, 0);
        pawn.drafter.Drafted = false;
        var (policy, rule) = AutoSurgeryRule(-4244, "Xenotype", recipe, new SurgeryCondition { type = ConditionType.Gender, pawnGender = pawn.gender });
        var group = new SurgeryConditionGroup { isOrGroup = true };
        AccessTools.Method(typeof(Dialog_ManageSurgeryPolicies), "OpenConditionTypeSelector", [typeof(SurgeryConditionGroup)])
            .Invoke(new Dialog_ManageSurgeryPolicies(policy), [group]);
        var menu = Find.WindowStack.Windows.OfType<FloatMenu>().LastOrDefault();
        var option = menu?.options.FirstOrDefault(entry => entry.Label == "Xenotype".Translate());
        Find.WindowStack.TryRemove(menu, false);
        option?.action();
        var condition = group.conditions.SingleOrDefault();
        context.Check("the menu adds a xenotype condition", condition != null && AutoSurgeryXenotype.IsXenotype(condition));
        if (condition == null)
        {
            return Task.CompletedTask;
        }

        rule.conditionGroups.Add(group);
        bool Orders() => AutoSurgeryOrders(pawn, policy, rule, manager);
        bool Met(SurgeryCondition of) => AutoSurgeryWorker.CheckSingleConditionMet(pawn, of);

        var label = ConditionDescriber.DescribeWithValue(pawn, condition);
        context.Check($"it starts at baseliner: {label}", label.StartsWith("Xenotype: Baseliner"));
        context.Check("a baseliner is ordered for", Met(condition) && Orders());

        var gene = pawn.genes.AddGene(DefDatabase<GeneDef>.AllDefsListForReading.First(def => def.biostatArc == 0 && def.prerequisite == null), xenogene: true);
        context.Check("one with a xenogene isn't", !Met(condition) && !Orders());
        pawn.genes.RemoveGene(gene);
        pawn.genes.hybrid = true;
        context.Check("a hybrid isn't", !Met(condition));
        pawn.genes.hybrid = false;

        pawn.genes.xenotypeName = "Ordotest";
        context.Check("a custom xenotype isn't, though Baseliner underneath", !Met(condition) && !Orders());
        var choices = AutoSurgeryXenotype.Options(condition);
        var custom = choices.FirstOrDefault(entry => entry.Label == "Ordotest");
        context.Check($"its choices have the custom one: {string.Join(", ", choices.Select(entry => entry.Label))}", choices[0].Label == "Baseliner" && custom != null);
        custom?.action();
        context.Check("chosen, it's met", Met(condition) && Met(condition.Clone()));

        pawn.genes.SetXenotypeDirect(XenotypeDefOf.Sanguophage);
        context.Check("not by another xenotype", !Met(condition));
        condition.hediffPartLabel = AutoSurgeryXenotype.KeyOf(XenotypeDefOf.Sanguophage);
        context.Check("which has its own", Met(condition));

        // No mod in the profile has a xenotype with a label that's taken
        var twin = new XenotypeDef { defName = "OrdoTestTwin", label = XenotypeDefOf.Baseliner.label, modContentPack = LoadedModManager.RunningMods.First(mod => !mod.IsOfficialMod) };
        DefDatabase<XenotypeDef>.Add(twin);
        try
        {
            pawn.genes.SetXenotypeDirect(twin);
            var labels = AutoSurgeryXenotype.Options(condition).Select(entry => entry.Label).ToList();
            context.Check($"a namesake has its mod's name: {string.Join(", ", labels)}", labels.Contains($"Baseliner ({twin.modContentPack.Name})") && labels.Count(entry => entry == "Baseliner") == 1);
        }
        finally
        {
            pawn.genes.SetXenotypeDirect(XenotypeDefOf.Baseliner);
            DefDatabase<XenotypeDef>.Remove(twin);
        }

        condition.hediffPartLabel = null;
        context.Check("with none chosen it's never met", !Met(condition));
        pawn.BillStack.Clear();
        return Task.CompletedTask;
    }

    // The row in the policy window, its menu and the search behind "show all"
    private static async Task AutoSurgeryXenotypeDraws(ScenarioContext context)
    {
        context.Colonist(0, 0);
        var condition = new SurgeryCondition { type = (ConditionType)AutoSurgeryXenotype.XenotypeValue, hediffPartLabel = AutoSurgeryXenotype.KeyOf(XenotypeDefOf.Baseliner) };
        var (policy, _) = AutoSurgeryRule(-4245, "Xenotype", DefDatabase<RecipeDef>.GetNamed("Administer_Penoxycyline"), condition);
        var manager = Current.Game.GetComponent<AutoSurgeryManager>();
        manager.policies.Add(policy);
        var dialog = new Dialog_ManageSurgeryPolicies(policy);
        Window search = null;
        Find.WindowStack.Add(dialog);
        try
        {
            await context.Frames(10);
            await context.Screenshot("autosurgery_xenotype_row");
            context.Check("the policy window is still open after drawing", Find.WindowStack.IsOpen(dialog));
            AutoSurgeryXenotype.Options(condition).Last().action();
            search = Find.WindowStack.Windows.OfType<Dialog_DefSearchSelection<XenotypeDef>>().LastOrDefault();
            await context.Frames(10);
            await context.Screenshot("autosurgery_xenotype_search");
            context.Check("so is the search", search != null && Find.WindowStack.IsOpen(search));
        }
        finally
        {
            Find.WindowStack.TryRemove(search, false);
            Find.WindowStack.TryRemove(dialog, false);
            manager.policies.Remove(policy);
        }
    }
}
