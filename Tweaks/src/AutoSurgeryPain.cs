using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using AutoSurgeryPolicy;
using HarmonyLib;
using UnityEngine;
using Verse;

namespace Ordo.Tweaks;

/// <summary>
/// Adds a "Pain Range" condition to Auto Surgery Policy, so a rule such as "administer a painkiller" can wait for a pawn
/// in pain. Pain isn't a hediff, so no Req Hediff can stand in for it: it's <see cref="HediffSet.PainTotal"/>, the
/// figure on the health tab, summed from every hediff's pain offset and scaled by pain factors (a painkiller's high
/// lowers it, so the rule stops ordering once the drug works).
///
/// The condition is a <see cref="ConditionType"/> value the mod doesn't define, <see cref="PainRangeValue"/>, and keeps
/// its range in the blood loss fields, which the mod already saves and clones. The setting only adds it to the two "add
/// condition" menus: conditions already made keep working with it off, since the mod alone treats an unknown type as
/// always met. That's also what happens if Tweaks is removed.
/// </summary>
[StaticConstructorOnStartup]
public static class AutoSurgeryPain
{
    private const int PainRangeValue = 1000;

    // Vanilla's "medium pain" threshold (PainCategory.MediumPain), so a new condition isn't met by a scratch
    private const float DefaultMin = 0.15f;

    static AutoSurgeryPain()
    {
        if (AutoSurgeryImmunity.Active)
            Patch(new Harmony(typeof(AutoSurgeryPain).Namespace));
    }

    // Kept out of the static constructor so Auto Surgery Policy's types are only resolved when it's active
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Patch(Harmony harmony)
    {
        const string lost = "surgery policies have no pain range condition";
        harmony.TryPatch(
            AccessTools.Method(typeof(AutoSurgeryWorker), nameof(AutoSurgeryWorker.CheckSingleConditionMet)),
            "AutoSurgeryPolicy.AutoSurgeryWorker.CheckSingleConditionMet", lost,
            prefix: new HarmonyMethod(typeof(AutoSurgeryPain), nameof(Prefix_CheckSingleConditionMet))
        );
        harmony.TryPatch(
            AccessTools.Method(typeof(ConditionDescriber), nameof(ConditionDescriber.Describe)),
            "AutoSurgeryPolicy.ConditionDescriber.Describe", lost,
            prefix: new HarmonyMethod(typeof(AutoSurgeryPain), nameof(Prefix_Describe))
        );
        harmony.TryPatch(
            AccessTools.Method(typeof(ConditionDescriber), nameof(ConditionDescriber.DescribeWithValue)),
            "AutoSurgeryPolicy.ConditionDescriber.DescribeWithValue", lost,
            postfix: new HarmonyMethod(typeof(AutoSurgeryPain), nameof(Postfix_DescribeWithValue))
        );
        harmony.TryPatch(
            AccessTools.Method(typeof(Dialog_ManageSurgeryPolicies), "DrawConditionRow"),
            "AutoSurgeryPolicy.Dialog_ManageSurgeryPolicies.DrawConditionRow", lost,
            prefix: new HarmonyMethod(typeof(AutoSurgeryPain), nameof(Prefix_DrawConditionRow))
        );
        // The rule's "Add condition" menu and an OR group's
        foreach (var name in new[] { "DrawRuleContent", "OpenConditionTypeSelector" })
            harmony.TryPatch(
                AccessTools.Method(typeof(Dialog_ManageSurgeryPolicies), name),
                "AutoSurgeryPolicy.Dialog_ManageSurgeryPolicies." + name, "the pain range condition can't be added from one menu",
                transpiler: new HarmonyMethod(typeof(AutoSurgeryPain), nameof(Transpiler_ConditionMenus))
            );
    }

    public static bool IsPainRange(SurgeryCondition cond) => (int)cond.type == PainRangeValue;

    public static SurgeryCondition NewCondition() =>
        new() { type = (ConditionType)PainRangeValue, minBloodLoss = DefaultMin, maxBloodLoss = 1f };

    public static float Pain(Pawn pawn) => pawn.health?.hediffSet?.PainTotal ?? 0f;

    public static bool Prefix_CheckSingleConditionMet(Pawn pawn, SurgeryCondition cond, ref bool __result)
    {
        if (!IsPainRange(cond))
            return true;

        var pain = Pain(pawn);
        __result = pain >= cond.minBloodLoss && pain <= cond.maxBloodLoss;
        return false;
    }

    private static string Range(SurgeryCondition cond) => $"{cond.minBloodLoss * 100f:F0}-{cond.maxBloodLoss * 100f:F0}%";

    public static bool Prefix_Describe(SurgeryCondition cond, ref string __result)
    {
        if (!IsPainRange(cond))
            return true;

        __result = $"{"Ordo_Tweaks_AutoSurgeryPain_Prefix".Translate()} {Range(cond)}";
        return false;
    }

    public static void Postfix_DescribeWithValue(Pawn pawn, SurgeryCondition cond, ref string __result)
    {
        if (IsPainRange(cond))
            __result += "  " + "ASP_CurrentValue".Translate((Pain(pawn) * 100f).ToString("F0") + "%");
    }

    // Laid out like the mod's own mood and blood loss rows
    public static bool Prefix_DrawConditionRow(Rect rect, SurgeryCondition cond)
    {
        if (!IsPainRange(cond))
            return true;

        var x = rect.x;
        var y = rect.y + 2f;
        Widgets.Label(new Rect(x, y, 110f, 24f), "Ordo_Tweaks_AutoSurgeryPain_Prefix".Translate());
        x += 110f;
        var range = new FloatRange(cond.minBloodLoss, cond.maxBloodLoss);
        Widgets.FloatRange(new Rect(x, y + 4f, 150f, 16f), 999125 + cond.GetHashCode(), ref range);
        cond.minBloodLoss = range.min;
        cond.maxBloodLoss = range.max;
        x += 160f;
        Widgets.Label(new Rect(x, y, 80f, 24f), Range(cond));
        TooltipHandler.TipRegion(new Rect(rect.x, rect.y, x + 80f - rect.x, rect.height), "Ordo_Tweaks_AutoSurgeryPain_Tip".Translate());
        return false;
    }

    // Each "new FloatMenu(options)" goes through WithPainOption, which only changes a list holding the mod's blood loss
    // option
    public static IEnumerable<CodeInstruction> Transpiler_ConditionMenus(IEnumerable<CodeInstruction> instructions)
    {
        var ctor = AccessTools.Constructor(typeof(FloatMenu), [typeof(List<FloatMenuOption>)]);
        var helper = AccessTools.Method(typeof(AutoSurgeryPain), nameof(WithPainOption));
        var found = false;
        foreach (var instruction in instructions)
        {
            if (instruction.Is(System.Reflection.Emit.OpCodes.Newobj, ctor))
            {
                yield return new CodeInstruction(System.Reflection.Emit.OpCodes.Call, helper);
                found = true;
            }

            yield return instruction;
        }

        if (!found)
            Log.Warning("[Tweaks] Auto Surgery Policy's condition menu has no new FloatMenu(options), so the pain range condition can't be added from it.");
    }

    // Adds "Pain Range" after "Blood Loss Range". The blood loss option's action is a closure over the rule (for the
    // rule's menu: a new AND group) or over the OR group; the new option adds to the same place
    public static List<FloatMenuOption> WithPainOption(List<FloatMenuOption> options)
    {
        if (!TweaksSettings.AutoSurgeryPainRange)
            return options;

        var bloodLossLabel = "ASP_BloodLossRange".Translate().ToString();
        var index = options.FindIndex(option => option.Label == bloodLossLabel);
        if (index < 0)
            return options;

        Action add = FindCaptured(options[index].action?.Target, 0) switch
        {
            SurgeryConditionGroup group => () => group.conditions.Add(NewCondition()),
            SurgeryRule rule => () =>
            {
                var group = new SurgeryConditionGroup { isOrGroup = false };
                group.conditions.Add(NewCondition());
                rule.conditionGroups.Add(group);
            },
            _ => null,
        };
        if (add != null)
            options.Insert(index + 1, new FloatMenuOption("Ordo_Tweaks_AutoSurgeryPain_Range".Translate(), add));
        return options;
    }

    // The closure's group or rule, looking one level into enclosing closures (compiler-generated classes)
    private static object FindCaptured(object target, int depth)
    {
        if (target == null || depth > 2)
            return null;

        var fields = target.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        var direct = fields.Select(field => field.GetValue(target)).FirstOrDefault(value => value is SurgeryConditionGroup or SurgeryRule);
        if (direct != null)
            return direct;

        return fields
            .Where(field => field.FieldType.IsDefined(typeof(CompilerGeneratedAttribute), false))
            .Select(field => FindCaptured(field.GetValue(target), depth + 1))
            .FirstOrDefault(value => value != null);
    }
}
