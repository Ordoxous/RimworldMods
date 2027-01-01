using System;
using System.Collections.Generic;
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
///
/// The patches serve <see cref="AutoSurgeryXenotype"/>'s condition too, which is in the menus with the same setting.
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
        // Every lookup names its parameters: with only the name, an overload the mod adds later makes the lookup throw, and
        // then every condition check does, through this class's failed constructor (as its 2026-12-26 update did)
        const string lost = "surgery policies have no pain range condition";
        harmony.TryPatch(
            AccessTools.Method(typeof(AutoSurgeryWorker), nameof(AutoSurgeryWorker.CheckSingleConditionMet), [typeof(Pawn), typeof(SurgeryCondition)]),
            "AutoSurgeryPolicy.AutoSurgeryWorker.CheckSingleConditionMet", lost,
            prefix: new HarmonyMethod(typeof(AutoSurgeryPain), nameof(Prefix_CheckSingleConditionMet))
        );
        harmony.TryPatch(
            AccessTools.Method(typeof(ConditionDescriber), nameof(ConditionDescriber.Describe), [typeof(SurgeryCondition)]),
            "AutoSurgeryPolicy.ConditionDescriber.Describe", lost,
            prefix: new HarmonyMethod(typeof(AutoSurgeryPain), nameof(Prefix_Describe))
        );
        harmony.TryPatch(
            AccessTools.Method(typeof(ConditionDescriber), nameof(ConditionDescriber.DescribeWithValue), [typeof(Pawn), typeof(SurgeryCondition)]),
            "AutoSurgeryPolicy.ConditionDescriber.DescribeWithValue", lost,
            postfix: new HarmonyMethod(typeof(AutoSurgeryPain), nameof(Postfix_DescribeWithValue))
        );
        harmony.TryPatch(
            AccessTools.Method(typeof(Dialog_ManageSurgeryPolicies), "DrawConditionRow", [typeof(Rect), typeof(SurgeryCondition)]),
            "AutoSurgeryPolicy.Dialog_ManageSurgeryPolicies.DrawConditionRow", lost,
            prefix: new HarmonyMethod(typeof(AutoSurgeryPain), nameof(Prefix_DrawConditionRow))
        );
        // The menu behind both the rule's "Add condition" button and an OR group's, and what makes the condition picked
        harmony.TryPatch(
            AccessTools.Method(typeof(Dialog_ManageSurgeryPolicies), "OpenConditionTypeSelector", [typeof(Action<ConditionType>)]),
            "AutoSurgeryPolicy.Dialog_ManageSurgeryPolicies.OpenConditionTypeSelector", "the pain range condition can't be added",
            transpiler: new HarmonyMethod(typeof(AutoSurgeryPain), nameof(Transpiler_ConditionMenu))
        );
        harmony.TryPatch(
            AccessTools.Method(typeof(Dialog_ManageSurgeryPolicies), "NewCondition", [typeof(ConditionType)]),
            "AutoSurgeryPolicy.Dialog_ManageSurgeryPolicies.NewCondition", "a new pain range starts at 0-100%",
            postfix: new HarmonyMethod(typeof(AutoSurgeryPain), nameof(Postfix_NewCondition))
        );
    }

    public static bool IsPainRange(SurgeryCondition cond) => (int)cond.type == PainRangeValue;

    public static void Postfix_NewCondition(SurgeryCondition __result)
    {
        if (IsPainRange(__result))
        {
            __result.minBloodLoss = DefaultMin;
            __result.maxBloodLoss = 1f;
        }
        else if (AutoSurgeryXenotype.IsXenotype(__result))
        {
            __result.hediffPartLabel = AutoSurgeryXenotype.KeyOf(RimWorld.XenotypeDefOf.Baseliner);
        }
    }

    public static float Pain(Pawn pawn) => pawn.health?.hediffSet?.PainTotal ?? 0f;

    public static bool Prefix_CheckSingleConditionMet(Pawn pawn, SurgeryCondition cond, ref bool __result)
    {
        if (AutoSurgeryXenotype.IsXenotype(cond))
        {
            __result = AutoSurgeryXenotype.Met(pawn, cond);
            return false;
        }

        if (!IsPainRange(cond))
            return true;

        var pain = Pain(pawn);
        __result = pain >= cond.minBloodLoss && pain <= cond.maxBloodLoss;
        return false;
    }

    private static string Range(SurgeryCondition cond) => $"{cond.minBloodLoss * 100f:F0}-{cond.maxBloodLoss * 100f:F0}%";

    public static bool Prefix_Describe(SurgeryCondition cond, ref string __result)
    {
        if (AutoSurgeryXenotype.IsXenotype(cond))
        {
            __result = AutoSurgeryXenotype.Describe(cond);
            return false;
        }

        if (!IsPainRange(cond))
            return true;

        __result = $"{"Ordo_Tweaks_AutoSurgeryPain_Prefix".Translate()} {Range(cond)}";
        return false;
    }

    public static void Postfix_DescribeWithValue(Pawn pawn, SurgeryCondition cond, ref string __result)
    {
        if (IsPainRange(cond))
            __result += "  " + "ASP_CurrentValue".Translate((Pain(pawn) * 100f).ToString("F0") + "%");
        else if (AutoSurgeryXenotype.IsXenotype(cond))
            __result += "  " + "ASP_CurrentValue".Translate(AutoSurgeryXenotype.Current(pawn));
    }

    // Laid out like the mod's own mood and blood loss rows
    public static bool Prefix_DrawConditionRow(Rect rect, SurgeryCondition cond)
    {
        if (AutoSurgeryXenotype.IsXenotype(cond))
        {
            AutoSurgeryXenotype.DrawRow(rect, cond);
            return false;
        }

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

    // "new FloatMenu(options)" goes through WithPainOption, with the menu's onPick
    public static IEnumerable<CodeInstruction> Transpiler_ConditionMenu(IEnumerable<CodeInstruction> instructions)
    {
        var ctor = AccessTools.Constructor(typeof(FloatMenu), [typeof(List<FloatMenuOption>)]);
        var helper = AccessTools.Method(typeof(AutoSurgeryPain), nameof(WithPainOption));
        var found = false;
        foreach (var instruction in instructions)
        {
            if (instruction.Is(System.Reflection.Emit.OpCodes.Newobj, ctor))
            {
                yield return new CodeInstruction(System.Reflection.Emit.OpCodes.Ldarg_1);
                yield return new CodeInstruction(System.Reflection.Emit.OpCodes.Call, helper);
                found = true;
            }

            yield return instruction;
        }

        if (!found)
            Log.Warning("[Tweaks] Auto Surgery Policy's condition menu has no new FloatMenu(options), so the pain range condition can't be added from it.");
    }

    // Adds "Pain Range" after "Blood Loss Range", and "Xenotype" after that. No lambdas, so it can be hot reloaded
    public static List<FloatMenuOption> WithPainOption(List<FloatMenuOption> options, Action<ConditionType> onPick)
    {
        if (!TweaksSettings.AutoSurgeryPainRange)
            return options;

        var bloodLossLabel = "ASP_BloodLossRange".Translate().ToString();
        for (var i = 0; i < options.Count; i++)
        {
            if (options[i].Label != bloodLossLabel)
                continue;

            options.Insert(i + 1, new FloatMenuOption("Ordo_Tweaks_AutoSurgeryPain_Range".Translate(), new AutoSurgeryConditionPick(onPick, PainRangeValue).Pick));
            if (ModsConfig.BiotechActive)
                options.Insert(i + 2, new FloatMenuOption("Xenotype".Translate(), new AutoSurgeryConditionPick(onPick, AutoSurgeryXenotype.XenotypeValue).Pick));
            break;
        }

        return options;
    }
}
